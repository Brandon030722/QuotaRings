import CryptoKit
import Foundation

enum UpdateFailure: String, LocalizedError {
    case metadata = "无法识别 GitHub 上的正式版本。请稍后重试。"
    case incomplete = "新版的 Mac 安装包或发布签名尚未就绪，请稍后重试。"
    case verification = "安装包校验失败，已停止更新。请稍后重新检查。"
    case network = "暂时无法从 GitHub 下载更新。请检查网络后重试。"
    case limited = "GitHub 暂时限制了检查频率，请稍后重试。"
    case installation = "无法准备安装程序。请检查可用空间和应用程序文件夹权限。"
    case location = "请从用户「应用程序」文件夹内的 Quota Rings 检查更新。"

    var errorDescription: String? { rawValue }
}

private final class AssetRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        guard let url = request.url, MacUpdate.isAssetRedirect(url),
              task.originalRequest?.url?.host == "github.com" else {
            completionHandler(nil)
            return
        }
        completionHandler(request)
    }
}

struct MacUpdate {
    private static let repo = "Brandon030722/QuotaRings"
    private static let filename = "QuotaRings-macOS.zip"
    private static let session: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.urlCredentialStorage = nil
        config.urlCache = nil
        config.timeoutIntervalForRequest = 20
        config.timeoutIntervalForResource = 120
        return URLSession(configuration: config, delegate: AssetRedirect(), delegateQueue: nil)
    }()

    private struct Release: Decodable {
        let tag_name: String
        let draft: Bool
        let prerelease: Bool
        let assets: [Asset]
        let body: String?
    }

    private struct Asset: Decodable {
        let name: String
        let size: Int
        let digest: String?
    }

    let version: String
    let notes: String
    private let size: Int
    private let digest: String

    static func isAssetRedirect(_ url: URL) -> Bool {
        let hosts = ["release-assets.githubusercontent.com", "objects.githubusercontent.com"]
        return url.scheme == "https" && hosts.contains(url.host ?? "") &&
            (url.port == nil || url.port == 443) && url.user == nil && url.password == nil
    }

    private static func parts(_ text: String) throws -> [UInt] {
        let components = text.split(separator: ".", omittingEmptySubsequences: false)
        guard components.count == 3 else { throw UpdateFailure.metadata }
        return try components.map { part in
            guard let value = UInt(part), String(value) == part else { throw UpdateFailure.metadata }
            return value
        }
    }

    static func parse(_ data: Data, current: String) throws -> MacUpdate? {
        guard let release = try? JSONDecoder().decode(Release.self, from: data),
              !release.draft, !release.prerelease, release.tag_name.hasPrefix("v") else {
            throw UpdateFailure.metadata
        }
        let version = String(release.tag_name.dropFirst())
        guard try parts(current).lexicographicallyPrecedes(parts(version)) else { return nil }
        guard let archive = release.assets.first(where: { $0.name == filename }),
              (1...64 * 1024 * 1024).contains(archive.size),
              let digest = archive.digest, digest.hasPrefix("sha256:"), digest.count == 71,
              release.assets.contains(where: { $0.name == filename + ".sig" && $0.size == 64 }) else {
            throw UpdateFailure.incomplete
        }
        let lines = (release.body ?? "").components(separatedBy: .newlines).map {
            $0.trimmingCharacters(in: .whitespaces).replacingOccurrences(of: "**", with: "")
        }.filter { !$0.isEmpty && !"#|[<!".contains($0.first!) && !$0.contains("://") }
        let summary = lines.prefix(4).joined(separator: "\n")
        let notes = summary.isEmpty ? "本次更新包含功能改进和问题修复。" :
            String(summary.prefix(400)) + (summary.count > 400 ? "…" : "")
        return MacUpdate(version: version, notes: notes, size: archive.size, digest: digest)
    }

    static func latest(after current: String) async throws -> MacUpdate? {
        let url = URL(string: "https://api.github.com/repos/\(repo)/releases/latest")!
        let data = try await fetch(url, limit: 1024 * 1024)
        return try parse(data, current: current)
    }

    private static func fetch(_ url: URL, limit: Int) async throws -> Data {
        var request = URLRequest(url: url)
        request.setValue("QuotaRings-macOS", forHTTPHeaderField: "User-Agent")
        let (bytes, response) = try await session.bytes(for: request)
        guard let http = response as? HTTPURLResponse else { throw UpdateFailure.network }
        if http.statusCode == 403 || http.statusCode == 429 { throw UpdateFailure.limited }
        guard http.statusCode == 200 else { throw UpdateFailure.network }
        guard http.expectedContentLength <= limit else { throw UpdateFailure.verification }
        var data = Data()
        data.reserveCapacity(min(limit, 4 * 1024 * 1024))
        for try await byte in bytes {
            guard data.count < limit else { throw UpdateFailure.verification }
            data.append(byte)
        }
        return data
    }

    func download(publicKey: String) async throws -> Data {
        let path = "https://github.com/\(Self.repo)/releases/download/v\(version)/\(Self.filename)"
        let signature = try await Self.fetch(URL(string: path + ".sig")!, limit: 64)
        let archive = try await Self.fetch(URL(string: path)!, limit: size)
        try verify(archive, signature: signature, publicKey: publicKey)
        return archive
    }

    func verify(_ archive: Data, signature: Data, publicKey: String) throws {
        guard archive.count == size, signature.count == 64,
              let rawKey = Data(base64Encoded: publicKey),
              let key = try? Curve25519.Signing.PublicKey(rawRepresentation: rawKey),
              key.isValidSignature(signature, for: archive) else { throw UpdateFailure.verification }
        let hash = SHA256.hash(data: archive).map { String(format: "%02x", $0) }.joined()
        guard "sha256:" + hash == digest else { throw UpdateFailure.verification }
    }

    private func run(_ path: String, _ arguments: [String]) throws {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: path)
        process.arguments = arguments
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        try process.run()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else { throw UpdateFailure.verification }
    }

    func unpack(_ verifiedArchive: Data) async throws -> URL {
        let files = FileManager.default
        let folder = files.temporaryDirectory.appendingPathComponent("QuotaRingsUpdate-" + UUID().uuidString)
        try files.createDirectory(at: folder, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        do {
            let zip = folder.appendingPathComponent(Self.filename)
            try verifiedArchive.write(to: zip, options: .withoutOverwriting)
            try run("/usr/bin/ditto", ["-x", "-k", zip.path, folder.path])
            try files.removeItem(at: zip)
            let installer = folder.appendingPathComponent("Install Quota Rings.app")
            let payload = installer.appendingPathComponent("Contents/Resources/QuotaRings.app")
            for (url, id) in [(installer, "local.quota-rings.installer"), (payload, "local.quota-rings")] {
                guard let bundle = Bundle(url: url), bundle.bundleIdentifier == id,
                      bundle.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String == version else {
                    throw UpdateFailure.verification
                }
                try run("/usr/bin/codesign", ["--verify", "--strict", "--deep", url.path])
            }
            return installer
        } catch {
            try? files.removeItem(at: folder)
            throw error
        }
    }
}


struct UpdateReminders {
    static let interval: TimeInterval = 6 * 60 * 60
    let defaults: UserDefaults

    func skip(_ version: String) { defaults.set(version, forKey: "update.skip") }

    func later(_ version: String, now: Date = Date()) {
        defaults.set(version, forKey: "update.later")
        defaults.set(now.addingTimeInterval(Self.interval), forKey: "update.until")
    }

    func shouldPrompt(_ version: String, manual: Bool, now: Date = Date()) -> Bool {
        if manual { return true }
        if defaults.string(forKey: "update.skip") == version { return false }
        guard defaults.string(forKey: "update.later") == version,
              let until = defaults.object(forKey: "update.until") as? Date else { return true }
        return until <= now
    }
}
