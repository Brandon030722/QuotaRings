import Foundation
import Security
import CryptoKit

private final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

enum Client {
    static func session(local: Bool) -> URLSession {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.urlCache = nil
        config.urlCredentialStorage = nil
        config.timeoutIntervalForResource = local ? 7 : 12
        config.timeoutIntervalForRequest = local ? 5 : 10
        if local { config.connectionProxyDictionary = [:] }
        return URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil)
    }
    static let local = session(local: true)
    static let external = session(local: false)

    static func read(_ request: URLRequest, in session: URLSession) async throws -> Object {
        let (data, response) = try await session.data(for: request)
        guard let http = response as? HTTPURLResponse else { throw ReadError.invalid }
        guard http.statusCode == 200 else { throw ReadError.rejected(http.statusCode) }
        guard data.count <= 8_388_608, let object = json(data) else { throw ReadError.invalid }
        return object
    }
}

private struct Hub {
    let port: Int
    let token: String

    static func discover() throws -> Hub {
        let dir = userHome.appendingPathComponent(".gemini/antigravity/daemon")
        let files = (try? FileManager.default.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil)) ?? []
        for file in files where file.lastPathComponent.hasPrefix("hub_") && file.pathExtension == "json" {
            guard let attr = try? FileManager.default.attributesOfItem(atPath: file.path),
                  attr[.type] as? FileAttributeType == .typeRegular,
                  attr[.ownerAccountID] as? UInt32 == getuid(),
                  let bytes = try? Data(contentsOf: file), let obj = json(bytes),
                  let port = obj["httpPort"] as? Int, (1024...65535).contains(port),
                  let token = obj["csrfToken"] as? String, !token.isEmpty,
                  let pid = obj["pid"] as? Int32 else { continue }
            var path = [CChar](repeating: 0, count: 4096)
            guard proc_pidpath(pid, &path, UInt32(path.count)) > 0,
                  String(cString: path).hasSuffix("/Antigravity.app/Contents/Resources/bin/language_server") else { continue }
            return Hub(port: port, token: token)
        }
        throw ReadError.missing
    }

    func call(_ method: String, _ parameters: Object = [:]) async throws -> Object {
        let endpoint = "http://127.0.0.1:\(port)/exa.language_server_pb.LanguageServerService/\(method)"
        guard let url = URL(string: endpoint) else { throw ReadError.invalid }
        var request = URLRequest(url: url)
        request.httpMethod = "POST"
        request.httpBody = try JSONSerialization.data(withJSONObject: parameters)
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.setValue("1", forHTTPHeaderField: "Connect-Protocol-Version")
        request.setValue(token, forHTTPHeaderField: "X-Codeium-Csrf-Token")
        return try await Client.read(request, in: Client.local)
    }
}

actor Antigravity {
    private var modelLabels: [String: String] = [:]
    private var lastConfig = Date.distantPast
    private var lastSteps = ""
    private var recent: Activity?
    private var previousPort: Int?

    func load() async throws -> ([Reading], Activity?) {
        let hub = try Hub.discover()
        if previousPort != hub.port {
            previousPort = hub.port
            lastSteps = ""
            recent = nil
            modelLabels = [:]
        }
        let summary = try await hub.call("RetrieveUserQuotaSummary")
        guard let body = summary["response"] as? Object else { throw ReadError.invalid }
        if modelLabels.isEmpty || Date().timeIntervalSince(lastConfig) > 300 {
            if let config = try? await hub.call("GetCascadeModelConfigData"),
               let models = config["clientModelConfigs"] as? [Object] {
                var map: [String: String] = [:]
                for entry in models {
                    guard let label = modelName(entry["label"]) else { continue }
                    if let id = (entry["modelOrAlias"] as? Object)?["model"] as? String { map[id] = label }
                    if let id = entry["modelId"] as? String { map[id] = label }
                }
                modelLabels = map
                lastConfig = Date()
            }
        }
        let readings = try Decode.google(body, models: modelLabels)
        if let model = try? await activity(hub) { recent = model }
        return (readings, recent)
    }

    private func activity(_ hub: Hub) async throws -> Activity? {
        let response = try await hub.call("GetAllCascadeTrajectories")
        guard let summaries = response["trajectorySummaries"] as? [String: Object],
              let (id, value) = summaries.max(by: {
                  ($0.value["lastUserInputTime"] as? String ?? "") < ($1.value["lastUserInputTime"] as? String ?? "")
              }), let count = value["stepCount"] as? Int, count > 0 else { return nil }
        let marker = "\(id)/\(count)"
        if marker == lastSteps { return recent }
        // Only request the tail of the most recently used session. Retain just the model and timestamp.
        let tail = try await hub.call("GetCascadeTrajectorySteps", ["cascadeId": id, "stepOffset": max(0, count - 5)])
        for step in (tail["steps"] as? [Object] ?? []).reversed() {
            guard let meta = step["metadata"] as? Object,
                  let key = meta["generatorModel"] as? String ?? (meta["modelUsage"] as? Object)?["model"] as? String,
                  let model = modelLabels[key], let source = Decode.googleSource(model),
                  let time = date(meta["createdAt"] ?? value["lastModifiedTime"]) else { continue }
            lastSteps = marker
            return Activity(model: model, time: time, source: source)
        }
        return nil
    }
}

enum Vault {
    private static func query(_ source: Source) -> Object {
        [kSecClass as String: kSecClassGenericPassword,
         kSecAttrService as String: "local.quota-rings.balance",
         kSecAttrAccount as String: source.rawValue]
    }

    static func read(_ source: Source) -> String? {
        var request = query(source)
        request[kSecReturnData as String] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(request as CFDictionary, &result)
        if status == errSecSuccess, let data = result as? Data { return String(data: data, encoding: .utf8) }
        guard source == .deepseek || source == .openRouter else { return nil }
        let env = source == .deepseek ? "DEEPSEEK_API_KEY" : "OPENROUTER_API_KEY"
        return ProcessInfo.processInfo.environment[env]
    }

    static func set(_ key: String?, for source: Source) throws {
        let request = query(source)
        let status: OSStatus
        if let key {
            let change = [kSecValueData as String: Data(key.utf8)]
            let update = SecItemUpdate(request as CFDictionary, change as CFDictionary)
            if update == errSecItemNotFound {
                var item = request.merging(change) { _, new in new }
                item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
                status = SecItemAdd(item as CFDictionary, nil)
            } else {
                status = update
            }
        } else {
            status = SecItemDelete(request as CFDictionary)
            if status == errSecItemNotFound { return }
        }
        guard status == errSecSuccess else { throw ReadError.invalid }
    }
}

enum BalanceAPI {
    static func load(_ source: Source) async throws -> Reading {
        guard let key = Vault.read(source), !key.isEmpty else { throw ReadError.missing }
        let url: URL
        switch source {
        case .deepseek: url = URL(string: "https://api.deepseek.com/user/balance")!
        case .openRouter: url = URL(string: "https://openrouter.ai/api/v1/credits")!
        default: throw ReadError.invalid
        }
        var request = URLRequest(url: url)
        request.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization")
        let data = try await Client.read(request, in: Client.external)
        var reading = try Decode.money(data, source: source)
        reading.seriesID = SHA256.hash(data: Data((source.rawValue + "\n" + key).utf8))
            .prefix(16).map { String(format: "%02x", $0) }.joined()
        return reading
    }
}
