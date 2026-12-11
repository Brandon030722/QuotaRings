import Foundation
import Security

// For the publisher only. Keep the password and PKCS#12 inside the login keychain.
// Materialize the encrypted keystore in a private temporary directory only during signing.
@main
struct SignAndroid {
    private static let query: [String: Any] = [
        kSecClass as String: kSecClassGenericPassword,
        kSecAttrService as String: "local.quota-rings.android.publisher",
        kSecAttrAccount as String: "app.quotarings"
    ]

    struct Identity: Codable {
        let password: String
        let store: Data
    }

    enum Failure: Error { case tools, missingKey, keychain, signing, fingerprint }

    static func run(_ tool: URL, _ args: [String], password: String = "") throws -> String {
        let process = Process()
        process.executableURL = tool
        process.arguments = args
        var environment = ProcessInfo.processInfo.environment
        if !password.isEmpty { environment["QR_PUBLISH_PASSWORD"] = password }
        process.environment = environment
        let pipe = Pipe()
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = pipe
        try process.run()
        let output = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else { throw Failure.signing }
        return String(decoding: output, as: UTF8.self)
    }

    static func identity(_ file: URL, java: URL, create: Bool) throws -> Identity {
        var request = query
        request[kSecReturnData as String] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(request as CFDictionary, &result)
        if status == errSecSuccess, let data = result as? Data {
            let saved = try PropertyListDecoder().decode(Identity.self, from: data)
            try saved.store.write(to: file, options: .atomic)
            return saved
        }
        guard status == errSecItemNotFound, create else { throw Failure.missingKey }
        let pass = UUID().uuidString + UUID().uuidString
        _ = try run(java.appendingPathComponent("bin/keytool"), [
            "-genkeypair", "-keystore", file.path, "-storetype", "PKCS12",
            "-storepass:env", "QR_PUBLISH_PASSWORD", "-alias", "quotarings",
            "-keyalg", "RSA", "-keysize", "3072", "-validity", "12000",
            "-dname", "CN=Quota Rings Android, O=Quota Rings"
        ], password: pass)
        let saved = Identity(password: pass, store: try Data(contentsOf: file))
        var item = query
        item[kSecValueData as String] = try PropertyListEncoder().encode(saved)
        item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        guard SecItemAdd(item as CFDictionary, nil) == errSecSuccess else { throw Failure.keychain }
        return saved
    }

    static func main() {
        do { try sign() }
        catch {
            FileHandle.standardError.write(Data("Android signing failed: \(error as? Failure ?? .signing)\n".utf8))
            exit(1)
        }
    }

    private static func sign() throws {
        let env = ProcessInfo.processInfo.environment
        guard let java = env["JAVA_HOME"], let sdk = env["ANDROID_HOME"] else { throw Failure.tools }
        let signer = URL(fileURLWithPath: sdk).appendingPathComponent("build-tools/35.0.0/apksigner")
        let files = FileManager.default
        let stage = files.temporaryDirectory.appendingPathComponent("QR-sign-" + UUID().uuidString)
        try files.createDirectory(at: stage, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? files.removeItem(at: stage) }
        let file = stage.appendingPathComponent("signing.p12")
        let fingerprint = URL(fileURLWithPath: "Android/signing-cert.sha256")
        let initialize = CommandLine.arguments.dropFirst().elementsEqual(["--initialize"])
        let pinned = files.fileExists(atPath: fingerprint.path)
        let key = try identity(file, java: URL(fileURLWithPath: java), create: initialize && !pinned)
        let signed = stage.appendingPathComponent("QuotaRings-Android.apk")
        _ = try run(signer, ["sign", "--ks", file.path, "--ks-pass", "env:QR_PUBLISH_PASSWORD",
                             "--out", signed.path, ".build/android/QuotaRings-unsigned.apk"], password: key.password)
        let details = try run(signer, ["verify", "--print-certs", signed.path])
        let prefix = "Signer #1 certificate SHA-256 digest: "
        guard let line = details.split(separator: "\n").first(where: { $0.hasPrefix(prefix) }) else {
            throw Failure.fingerprint
        }
        let digest = String(line.dropFirst(prefix.count))
        guard digest.count == 64, digest.allSatisfy(\.isHexDigit) else { throw Failure.fingerprint }
        if initialize && !pinned {
            try Data((digest + "\n").utf8).write(to: fingerprint, options: .withoutOverwriting)
        }
        let expected = try String(contentsOf: fingerprint, encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines)
        guard expected == digest else { throw Failure.fingerprint }
        try Data(contentsOf: signed).write(to: URL(fileURLWithPath: ".build/QuotaRings-Android.apk"), options: .atomic)
        print("APK verified. Certificate SHA-256: \(digest)")
    }
}
