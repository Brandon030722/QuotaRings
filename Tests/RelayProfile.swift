import Foundation
import CryptoKit

@main enum RelayProfileTests {
    static func main() throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        let folder = root.appendingPathComponent("PrivateRelay")
        let config = root.appendingPathComponent("PhoneRelay/Relay.json")
        try fm.createDirectory(at: config.deletingLastPathComponent(), withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: root) }
        func store(_ settings: [String: String]) throws {
            try JSONEncoder().encode(settings).write(to: config)
            try fm.setAttributes([.posixPermissions: 0o600], ofItemAtPath: config.path)
        }
        func rejected() throws {
            do { _ = try SignedRelay.load(root: root); fatalError("Invalid profile accepted") }
            catch SyncError.profile {}
        }
        let empty = try SignedRelay.load(root: root)
        let link = Link()
        precondition(empty == nil && link.pairing.contains("run/QuotaRingsGo?"))
        try fm.createDirectory(at: folder, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        try rejected()
        let key = Curve25519.Signing.PrivateKey()
        for (name, bytes) in [("demo.key", key.rawRepresentation), ("TestWidget.js", Data())] {
            let file = folder.appendingPathComponent(name)
            try bytes.write(to: file)
            try fm.setAttributes([.posixPermissions: 0o600], ofItemAtPath: file.path)
        }
        let settings = ["key": "demo.key", "script": "TestWidget.js", "endpoint": "https://relay.invalid/v1"]
        try store(settings)
        let relay = try SignedRelay.load(root: root)!
        let uri = link.pairing(script: relay.scriptName)
        precondition(uri.contains("run/TestWidget?") && uri.split(separator:"=").last == link.pairing.split(separator:"=").last)
        let request = try relay.signedRequest(.publish, digest:"channel", payload:"ciphertext", milliseconds:1234, key:key)
        let signature = Data(base64Encoded: request.value(forHTTPHeaderField: "X-Quota-Signature")!)!
        precondition(request.url?.absoluteString == "https://relay.invalid/v1/publish")
        precondition(request.httpBody == Data("channel\nciphertext".utf8))
        precondition(key.publicKey.isValidSignature(signature, for: Data("quotarings-v1\npublish\n1234\nchannel\nciphertext".utf8)))
        precondition(!key.publicKey.isValidSignature(signature, for: Data("quotarings-v1\nclear\n1234\nchannel\nciphertext".utf8)))
        for (field, value) in [("key","../demo.key"), ("script","x.js?link=x"), ("endpoint","http://relay.invalid"),
                               ("endpoint","https://relay.invalid/?query"), ("endpoint","https://name@relay.invalid")] {
            var bad = settings
            bad[field] = value
            try store(bad)
            try rejected()
        }
        try store(settings)
        try fm.setAttributes([.posixPermissions: 0o644], ofItemAtPath: relay.signingKeyURL.path)
        try rejected()
        try fm.removeItem(at: folder)
        try rejected()
        print("PASS · default pairing, local profile, signed request, invalid or incomplete settings stop delivery")
    }
}
