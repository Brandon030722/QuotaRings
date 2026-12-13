import CryptoKit
import Foundation
import Security

// Only the publisher runs this tool. The desktop app embeds just the public key.
@main
struct SignUpdate {
    private static func identity(windows: Bool) -> [String: Any] { [
        kSecClass as String: kSecClassGenericPassword,
        kSecAttrService as String: windows ? "local.quota-rings.release.p256" : "local.quota-rings.release.ed25519",
        kSecAttrAccount as String: windows ? "Windows" : "macOS"
    ] }

    private static func fail(_ message: String) -> Never {
        FileHandle.standardError.write(Data((message + "\n").utf8))
        exit(1)
    }

    private static func keyData(create: Bool, windows: Bool) throws -> Data {
        let identity = identity(windows: windows)
        var query = identity
        query[kSecReturnData as String] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(query as CFDictionary, &result)
        if status == errSecSuccess, let bytes = result as? Data {
            return bytes
        }
        guard create, status == errSecItemNotFound else {
            fail("无法读取发布密钥，请在保存密钥的 Mac 上签名。钥匙串状态 \(status)")
        }
        let key = windows ? P256.Signing.PrivateKey().rawRepresentation : Curve25519.Signing.PrivateKey().rawRepresentation
        var item = identity
        item[kSecValueData as String] = key
        item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        let added = SecItemAdd(item as CFDictionary, nil)
        guard added == errSecSuccess else { fail("无法保存发布密钥。钥匙串状态 \(added)") }
        return key
    }

    static func main() {
        do {
            let arguments = CommandLine.arguments.dropFirst()
            if arguments.first == "--windows-public-key" || arguments.first == "--windows" {
                let initialize = arguments.elementsEqual(["--windows-public-key"])
                let key = try P256.Signing.PrivateKey(rawRepresentation: keyData(create: initialize, windows: true))
                let published = key.publicKey.x963Representation.dropFirst().base64EncodedString()
                if initialize { print(published); return }
                guard arguments.count == 3, arguments.first == "--windows",
                      try String(contentsOfFile: "Windows/UpdateKey.txt", encoding: .utf8)
                        .trimmingCharacters(in: .whitespacesAndNewlines) == published
                else { fail("检查 Windows 发布公钥和签名参数。") }
                let version = arguments.dropFirst().first!
                guard version.range(of: #"^[0-9]+\.[0-9]+\.[0-9]+\z"#, options:.regularExpression) != nil
                else { fail("Windows 版本号无效。") }
                let exe = URL(fileURLWithPath: arguments.last!)
                let bytes = try Data(contentsOf: exe)
                guard bytes.starts(with: [0x4d,0x5a]), bytes.count <= 64*1024*1024 else { fail("无效的 Windows 安装包。") }
                let hash = SHA256.hash(data: bytes).map { String(format:"%02x", $0) }.joined()
                let body = Data("QuotaRings-Windows\n\(version)\n\(hash)\n".utf8)
                let signature = try key.signature(for: body)
                guard key.publicKey.isValidSignature(signature, for: body) else { fail("Windows 发布签名失败。") }
                try Data("\(version)\n\(signature.rawRepresentation.base64EncodedString())\n".utf8)
                    .write(to: exe.appendingPathExtension("sig"), options:.atomic)
                print("Signed Windows release \(version) with P-256")
                return
            }
            let initialize = arguments.elementsEqual(["--public-key"])
            guard initialize || arguments.count == 1 && arguments.first?.hasSuffix(".zip") == true else {
                fail("Usage: sign-update --public-key | QuotaRings-macOS.zip")
            }
            let key = try Curve25519.Signing.PrivateKey(rawRepresentation: keyData(create: initialize, windows: false))
            let publicKey = key.publicKey.rawRepresentation.base64EncodedString()
            if initialize {
                print(publicKey)
                return
            }
            let info = try Data(contentsOf: URL(fileURLWithPath: "Info.plist"))
            let plist = try PropertyListSerialization.propertyList(from: info, format: nil) as? [String: Any]
            guard plist?["UpdatePublicKey"] as? String == publicKey else {
                fail("钥匙串中的发布密钥与项目公钥不匹配。")
            }
            let archive = URL(fileURLWithPath: arguments.first!)
            let data = try Data(contentsOf: archive, options: .mappedIfSafe)
            let signature = try key.signature(for: data)
            guard key.publicKey.isValidSignature(signature, for: data) else { fail("签名验证失败。") }
            try signature.write(to: archive.appendingPathExtension("sig"), options: .atomic)
            print("Signed \(archive.lastPathComponent) with Ed25519")
        } catch {
            fail("无法完成更新签名，请检查安装包及钥匙串。")
        }
    }
}
