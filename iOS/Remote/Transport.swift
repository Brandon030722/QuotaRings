import Foundation
import CryptoKit

struct Link: Codable {
    let channel: String
    let secret: Data

    init() {
        channel = UUID().uuidString.lowercased().replacingOccurrences(of: "-", with: "")
        secret = SymmetricKey(size: .bits256).withUnsafeBytes { Data($0) }
    }

    var address: URL { URL(string: "https://ntfy.sh/qrg_" + channel)! }
    var joinAddress: URL { URL(string: "https://ntfy.sh/qrg_join_" + channel)! }
    var pairing: String {
        let key = secret.map { String(format: "%02x", $0) }.joined()
        return "scriptable:///run/QuotaRingsGo?link=" + channel + "." + key
    }
}

// Re-encoding this allowlist keeps new desktop history fields off the network.
struct Snapshot: Codable {
    struct Ring: Codable {
        let icon: String
        let level: Double?
        let time: Int?
        let reset: Int?
        let amount: Double?
        let unit: String?
    }
    let version: Int
    let rings: [Ring]
    var sent: Int?

    static func read(_ data: Data) throws -> Snapshot {
        let value = try JSONDecoder().decode(Snapshot.self, from: data)
        let icons = ["codex", "gemini", "partner", "claude", "gateway", "deepseek", "openRouter"]
        guard value.version == 1, value.rings.count == 4,
              value.rings.contains(where: { $0.time != nil && $0.level != nil }),
              value.rings.allSatisfy({ ring in
                  icons.contains(ring.icon) && [nil, "CNY", "USD"].contains(ring.unit) &&
                  (ring.level.map { (0...1).contains($0) } ?? true)
              }) else { throw SyncError.noReading }
        return value
    }

    func encrypted(using link: Link) throws -> String {
        var copy = self
        copy.sent = Int(Date().timeIntervalSince1970)
        let plaintext = try JSONEncoder().encode(copy)
        let sealed = try ChaChaPoly.seal(plaintext, using: SymmetricKey(data: link.secret))
        return "qrg1." + sealed.combined.base64EncodedString()
    }
}

enum SyncError: String, Error {
    case noReading = "请先打开 Mac 版 Quota Rings，等到圆环有读数。"
    case limited = "中转服务暂时限流，请稍后再试。"
    case server = "中转暂时不可用，请检查网络后重试。"
    case local = "无法启动同步，请检查本机文件和后台项目权限。"
}

private final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest,
                    completionHandler: @escaping @Sendable (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

enum Transport {
    static func send(_ snapshot: Snapshot, to link: Link) async throws {
        let body = try snapshot.encrypted(using: link)
        guard body.utf8.count < 4000 else { throw SyncError.noReading }
        var request = URLRequest(url: link.address, timeoutInterval: 12)
        request.httpMethod = "POST"
        request.setValue("text/plain", forHTTPHeaderField: "Content-Type")
        request.setValue("no", forHTTPHeaderField: "Firebase")
        request.httpBody = Data(body.utf8)
        guard try await perform(request)?["message"] as? String == body else { throw SyncError.server }
    }

    static func latest(at address: URL) async throws -> [String: Any]? {
        let url = address.appendingPathComponent("json").appending(queryItems: [
            .init(name: "poll", value: "1"), .init(name: "since", value: "latest")
        ])
        var request = URLRequest(url: url, timeoutInterval: 9)
        request.setValue("no-cache", forHTTPHeaderField: "Cache-Control")
        return try await perform(request)
    }

    static func joined(_ link: Link, challenge: String) async throws -> Bool {
        let reply = try await latest(at: link.joinAddress)
        return reply?["message"] as? String == "join1." + challenge
    }

    private static func perform(_ request: URLRequest) async throws -> [String: Any]? {
        let settings = URLSessionConfiguration.ephemeral
        settings.httpShouldSetCookies = false
        let session = URLSession(configuration: settings, delegate: NoRedirect(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        do {
            let (data, response) = try await session.data(for: request)
            let status = (response as? HTTPURLResponse)?.statusCode
            if status == 429 { throw SyncError.limited }
            guard status == 200, data.count < 8192 else { throw SyncError.server }
            if data.isEmpty { return nil }
            guard let reply = try JSONSerialization.jsonObject(with: data) as? [String: Any],
                  reply["event"] as? String == "message" else {
                throw SyncError.server
            }
            return reply
        } catch let error as SyncError { throw error }
        catch { throw SyncError.server }
    }
}
