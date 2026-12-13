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
    var pairing: String { pairing(script: "QuotaRingsGo") }
    func pairing(script: String) -> String {
        let key = secret.map { String(format: "%02x", $0) }.joined()
        return "scriptable:///run/\(script)?link=" + channel + "." + key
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

    // A provider refresh can change its timestamp even when the four readings are identical.
    func fingerprint() throws -> Data {
        let values = rings.map {
            Ring(icon: $0.icon, level: $0.level, time: nil, reset: $0.reset, amount: $0.amount, unit: $0.unit)
        }
        let encoder = JSONEncoder()
        encoder.outputFormatting = .sortedKeys
        return Data(SHA256.hash(data: try encoder.encode(values)))
    }
}

struct Delivery: Codable {
    static let interval = 300
    let fingerprint: Data
    let sent: Date
    let budget: Budget?

    struct Budget: Codable {
        let remaining: Int
        let reset: Date

        // ntfy can return both "requests" and "messages" in the same RateLimit header.
        init?(header: String?, now: Date) {
            guard let policy = header?.split(separator: ",").first(where: {
                $0.trimmingCharacters(in: .whitespaces).hasPrefix("\"messages\";")
            }) else { return nil }
            let fields = policy.split(separator: ";").map { $0.trimmingCharacters(in: .whitespaces) }
            guard let r = fields.first(where: { $0.hasPrefix("r=") }), let left = Int(r.dropFirst(2)), left >= 0,
                  let t = fields.first(where: { $0.hasPrefix("t=") }), let delay = Int(t.dropFirst(2)),
                  (0...86400).contains(delay) else { return nil }
            remaining = left
            reset = now.addingTimeInterval(TimeInterval(delay))
        }
    }

    func shouldSend(_ next: Data, at now: Date) -> Bool {
        let elapsed = now.timeIntervalSince(sent)
        if elapsed < 0 { return true }
        let tick = TimeInterval(Self.interval)
        // Leave room for manual refreshes and pairing, stretching only when necessary.
        if let budget, budget.reset > now {
            guard budget.remaining > 5 else { return false }
            let spacing = budget.reset.timeIntervalSince(sent) / TimeInterval(budget.remaining - 5)
            // Switch to alternate ticks before the budget would require skipping two ticks.
            if spacing >= 2 * tick - 30 && elapsed < max(2 * tick, spacing) - 30 { return false }
        }
        // Allow for launchd jitter and the network time of the preceding send.
        return elapsed >= (next == fingerprint ? 2 * tick : tick) - 30
    }
}

enum SyncError: String, Error {
    case profile = "本机的自定义同步配置不完整，已暂停发送。请检查配置和文件权限。"
    case unauthorized = "中转服务拒绝请求，请检查签名和系统时间。"
    case conflict = "已有更新的读数，请检查系统时间。"
    case timeout = "连接中转服务超时，请稍后重试。"
    case noReading = "请先打开 Mac 版 Quota Rings，等到圆环有读数。"
    case limited = "中转服务暂时限流，请稍后再试。"
    case busy = "正在同步，请稍后再试。"
    case server = "中转暂时不可用，请检查网络后重试。"
    case local = "无法启动同步，请检查本机文件和后台项目权限。"
}

final class RelayNoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest,
                    completionHandler: @escaping @Sendable (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

enum Transport {
    @discardableResult
    static func send(_ snapshot: Snapshot, to link: Link) async throws -> Delivery {
        let body = try snapshot.encrypted(using: link)
        guard body.utf8.count < 4000 else { throw SyncError.noReading }
        var request = URLRequest(url: link.address, timeoutInterval: 12)
        request.httpMethod = "POST"
        request.setValue("text/plain", forHTTPHeaderField: "Content-Type")
        request.setValue("no", forHTTPHeaderField: "Firebase")
        request.httpBody = Data(body.utf8)
        let (reply, response) = try await perform(request)
        guard reply?["message"] as? String == body else { throw SyncError.server }
        let date = Date()
        let budget = Delivery.Budget(header: response.value(forHTTPHeaderField: "RateLimit"), now: date)
        return Delivery(fingerprint: try snapshot.fingerprint(), sent: date, budget: budget)
    }

    static func latest(at address: URL) async throws -> [String: Any]? {
        let url = address.appendingPathComponent("json").appending(queryItems: [
            .init(name: "poll", value: "1"), .init(name: "since", value: "latest")
        ])
        var request = URLRequest(url: url, timeoutInterval: 9)
        request.setValue("no-cache", forHTTPHeaderField: "Cache-Control")
        return try await perform(request).0
    }

    static func joined(_ link: Link, challenge: String) async throws -> Bool {
        let reply = try await latest(at: link.joinAddress)
        return reply?["message"] as? String == "join1." + challenge
    }

    private static func perform(_ request: URLRequest) async throws -> ([String: Any]?, HTTPURLResponse) {
        let settings = URLSessionConfiguration.ephemeral
        settings.httpShouldSetCookies = false
        let session = URLSession(configuration: settings, delegate: RelayNoRedirect(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        do {
            let (data, response) = try await session.data(for: request)
            guard let http = response as? HTTPURLResponse else { throw SyncError.server }
            let status = http.statusCode
            if status == 429 { throw SyncError.limited }
            guard status == 200, data.count < 8192 else { throw SyncError.server }
            if data.isEmpty { return (nil, http) }
            guard let reply = try JSONSerialization.jsonObject(with: data) as? [String: Any],
                  reply["event"] as? String == "message" else {
                throw SyncError.server
            }
            return (reply, http)
        } catch let error as SyncError { throw error }
        catch { throw SyncError.server }
    }
}
