import CryptoKit
import Foundation

enum UpdateChecks {
    static func run() throws {
        let data = Data("offline archive".utf8)
        let checksum = SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        let key = Curve25519.Signing.PrivateKey()
        let publicKey = key.publicKey.rawRepresentation.base64EncodedString()
        let signature = try key.signature(for: data)

        func release(_ tag: String, signed: Bool = true, draft: Bool = false, preview: Bool = false,
                     digest: String = checksum) throws -> Data {
            var assets: [[String: Any]] = [
                ["name": "QuotaRings-macOS.zip", "size": data.count, "digest": "sha256:" + digest]
            ]
            if signed { assets.append(["name": "QuotaRings-macOS.zip.sig", "size": 64]) }
            return try JSONSerialization.data(withJSONObject: [
                "body": "### 更新\n\n[下载](https://example.invalid)\n\n**新功能**\n- 升级后继续使用原配置。", "tag_name": tag, "draft": draft, "prerelease": preview, "assets": assets
            ])
        }

        func expect(_ error: UpdateFailure, _ operation: () throws -> Void) throws {
            do {
                try operation()
                preconditionFailure("Update accepted invalid data")
            } catch let failure as UpdateFailure {
                precondition(failure == error)
            }
        }

        for tag in ["v1.4.99", "v1.5.0"] {
            let update = try MacUpdate.parse(release(tag, signed: false), current: "1.5.0")
            precondition(update == nil)
        }
        for tag in ["v1.6", "v1.6.0-beta", "v1.6.0/other", "v1.6.00", "v1.6.-1", "v1.6..0"] {
            try expect(.metadata) { _ = try MacUpdate.parse(release(tag), current: "1.5.0") }
        }
        try expect(.metadata) { _ = try MacUpdate.parse(release("v2.0.0", draft: true), current: "1.5.0") }
        try expect(.metadata) { _ = try MacUpdate.parse(release("v2.0.0", preview: true), current: "1.5.0") }
        try expect(.incomplete) { _ = try MacUpdate.parse(release("v1.6.0", signed: false), current: "1.5.0") }
        let update = try MacUpdate.parse(release("v1.10.0"), current: "1.9.9")!
        precondition(update.version == "1.10.0")
        precondition(update.notes == "新功能\n- 升级后继续使用原配置。")
        let name = UUID().uuidString
        let prefs = UserDefaults(suiteName: name)!
        defer { prefs.removePersistentDomain(forName: name) }
        let reminders = UpdateReminders(defaults: prefs)
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        let v = update.version
        precondition(reminders.shouldPrompt(v, manual: false, now: now))
        reminders.later(v, now: now)
        let reopened = UpdateReminders(defaults: UserDefaults(suiteName: name)!)
        precondition(!reopened.shouldPrompt(v, manual: false, now: now.addingTimeInterval(21599)))
        precondition(reopened.shouldPrompt(v, manual: true, now: now))
        precondition(reopened.shouldPrompt(v, manual: false, now: now.addingTimeInterval(21600)))
        reopened.skip(v)
        precondition(!reminders.shouldPrompt(v, manual: false, now: now.addingTimeInterval(86400)))
        precondition(reminders.shouldPrompt("1.10.1", manual: false, now: now))
        precondition(reminders.shouldPrompt(v, manual: true, now: now))
        print("PASS · six-hour reminders, persistent skip, manual override and new version")
        try update.verify(data, signature: signature, publicKey: publicKey)
        var changed = data
        changed[0] ^= 1
        try expect(.verification) { try update.verify(changed, signature: signature, publicKey: publicKey) }
        try expect(.verification) { try update.verify(data, signature: signature.dropLast(), publicKey: publicKey) }
        let forged = try Curve25519.Signing.PrivateKey().signature(for: data)
        try expect(.verification) { try update.verify(data, signature: forged, publicKey: publicKey) }
        let mismatch = try MacUpdate.parse(release("v2.0.0", digest: String(repeating: "0", count: 64)), current: "1.5.0")!
        try expect(.verification) { try mismatch.verify(data, signature: signature, publicKey: publicKey) }
        precondition(MacUpdate.isAssetRedirect(URL(string: "https://release-assets.githubusercontent.com/a")!))
        for url in ["http://release-assets.githubusercontent.com/a", "https://objects.githubusercontent.com.evil.invalid/",
                    "https://user@objects.githubusercontent.com/a", "https://objects.githubusercontent.com:8443/a"] {
            precondition(!MacUpdate.isAssetRedirect(URL(string: url)!))
        }
        print("PASS · stable upgrades, version ordering, redirect limits, SHA-256, Ed25519 and tamper rejection")
    }
}
