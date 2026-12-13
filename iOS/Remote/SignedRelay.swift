import Foundation
import CryptoKit

/// Optional local configuration. The app and the background sender use the same
/// client. A partial configuration must never redirect a paired channel to the default service.
struct SignedRelay {
    private struct Profile: Decodable {
        let endpoint: URL
        let script: String
        let key: String
    }

    let serviceURL: URL
    let script: URL
    let signingKeyURL: URL

    static func load(root: URL) throws -> SignedRelay? {
        let fm = FileManager.default
        let folder = root.appendingPathComponent("PrivateRelay")
        let file = root.appendingPathComponent("PhoneRelay/Relay.json")
        guard fm.fileExists(atPath: folder.path) || fm.fileExists(atPath: file.path) else { return nil }
        func secure(_ url: URL, _ type: FileAttributeType) -> Bool {
            guard let attrs = try? fm.attributesOfItem(atPath: url.path),
                  attrs[.type] as? FileAttributeType == type,
                  attrs[.ownerAccountID] as? UInt32 == getuid(),
                  let mode = attrs[.posixPermissions] as? Int, mode & 0o077 == 0 else { return false }
            return true
        }
        guard secure(folder, .typeDirectory), secure(file, .typeRegular),
              let settings = try? JSONDecoder().decode(Profile.self, from: Data(contentsOf:file)),
              settings.endpoint.scheme == "https", settings.endpoint.host?.isEmpty == false,
              settings.endpoint.user == nil, settings.endpoint.password == nil,
              settings.endpoint.query == nil, settings.endpoint.fragment == nil,
              settings.script.range(of: #"^[A-Za-z0-9_-]{1,64}\.js\z"#, options: .regularExpression) != nil,
              settings.key.range(of: #"^[A-Za-z0-9_-]{1,64}\.key\z"#, options: .regularExpression) != nil
        else { throw SyncError.profile }
        let key = folder.appendingPathComponent(settings.key)
        let script = folder.appendingPathComponent(settings.script)
        guard secure(key, .typeRegular), secure(script, .typeRegular),
              (try? key.resourceValues(forKeys: [.fileSizeKey]).fileSize) == 32 else { throw SyncError.profile }
        return SignedRelay(serviceURL: settings.endpoint, script: script, signingKeyURL: key)
    }

    var scriptName: String { script.deletingPathExtension().lastPathComponent }

    enum Operation: String {
        case prepare, publish, clear
    }

    @discardableResult
    func send(_ snapshot: Snapshot, to link: Link) async throws -> Delivery {
        let body = try snapshot.encrypted(using: link)
        guard body.utf8.count < 4000 else { throw SyncError.noReading }
        try await write(.publish, link, body)
        return Delivery(fingerprint: try snapshot.fingerprint(), sent: Date(), budget: nil)
    }

    func prepare(_ link: Link) async throws { try await write(.prepare, link) }
    func clear(_ link: Link) async throws { try await write(.clear, link) }

    func joined(_ link: Link, challenge: String) async throws -> Bool {
        try await read("join", link) == "join1." + challenge
    }

    private func read(_ endpoint: String, _ link: Link) async throws -> String? {
        var request = URLRequest(url: serviceURL.appendingPathComponent(endpoint), timeoutInterval: 9)
        request.setValue("Bearer " + link.readToken, forHTTPHeaderField: "Authorization")
        return try await perform(request)
    }

    func signedRequest(_ op: Operation, digest: String, payload: String, milliseconds: Int64,
                              key: Curve25519.Signing.PrivateKey) throws -> URLRequest {
        let body = Data((digest + "\n" + payload).utf8)
        let prefix = Data("quotarings-v1\n\(op.rawValue)\n\(milliseconds)\n".utf8)
        let signature = try key.signature(for: prefix + body).base64EncodedString()
        var request = URLRequest(url: serviceURL.appendingPathComponent(op.rawValue), timeoutInterval: 12)
        request.httpMethod = "POST"
        request.setValue("text/plain", forHTTPHeaderField: "Content-Type")
        request.setValue(String(milliseconds), forHTTPHeaderField: "X-Quota-Time")
        request.setValue(signature, forHTTPHeaderField: "X-Quota-Signature")
        request.httpBody = body
        return request
    }

    private func write(_ op: Operation, _ link: Link, _ payload: String = "") async throws {
        let request: URLRequest
        do {
            let file = try FileManager.default.attributesOfItem(atPath: signingKeyURL.path)
            guard file[.type] as? FileAttributeType == .typeRegular, file[.size] as? Int == 32,
                  file[.ownerAccountID] as? UInt32 == getuid(),
                  let mode = file[.posixPermissions] as? Int, mode & 0o077 == 0 else { throw SyncError.profile }
            let key = try Curve25519.Signing.PrivateKey(rawRepresentation: Data(contentsOf: signingKeyURL))
            let time = Int64(Date().timeIntervalSince1970 * 1000)
            request = try signedRequest(op, digest: link.readDigest, payload: payload, milliseconds: time, key: key)
        } catch { throw SyncError.profile }
        let result = try await perform(request)
        guard result?.trimmingCharacters(in: .newlines) == "ok" else { throw SyncError.server }
    }

    private func perform(_ input: URLRequest) async throws -> String? {
        var request = input
        request.setValue("no-store", forHTTPHeaderField: "Cache-Control")
        request.cachePolicy = .reloadIgnoringLocalCacheData
        let settings = URLSessionConfiguration.ephemeral
        settings.httpCookieStorage = nil
        settings.urlCredentialStorage = nil
        settings.urlCache = nil
        settings.timeoutIntervalForResource = request.timeoutInterval
        let session = URLSession(configuration: settings, delegate: RelayNoRedirect(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        do {
            let (bytes, response) = try await session.bytes(for: request)
            guard let http = response as? HTTPURLResponse else { throw SyncError.server }
            switch http.statusCode {
            case 200: break
            case 404 where request.httpMethod == "GET": return nil
            case 401, 403: throw SyncError.unauthorized
            case 409: throw SyncError.conflict
            case 429: throw SyncError.limited
            default: throw SyncError.server
            }
            var result = Data()
            for try await byte in bytes {
                guard result.count < 4096 else { throw SyncError.server }
                result.append(byte)
            }
            guard let text = String(data: result, encoding: .utf8), !text.isEmpty else { throw SyncError.server }
            return text
        } catch let error as SyncError { throw error }
        catch let error as URLError where error.code == .timedOut { throw SyncError.timeout }
        catch { throw SyncError.server }
    }
}

private extension Link {
    // Keep the original pairing key local. The writer authenticates separately,
    // and sends only the digest of this channel-specific read capability.
    var readToken: String {
        let label = Data(("QuotaRings/v1/read/" + channel).utf8)
        let mac = HMAC<SHA256>.authenticationCode(for: label, using: SymmetricKey(data: secret))
        return mac.map { String(format: "%02x", $0) }.joined()
    }

    var readDigest: String {
        SHA256.hash(data: Data(readToken.utf8)).map { String(format: "%02x", $0) }.joined()
    }
}
