import CryptoKit
import Foundation
import Security

// Only the publisher runs this tool. The desktop app embeds just the public key.
@main
struct SignUpdate {
    private static let identity: [String: Any] = [
        kSecClass as String: kSecClassGenericPassword,
        kSecAttrService as String: "local.quota-rings.release.ed25519",
        kSecAttrAccount as String: "macOS"
    ]

    private static func fail(_ message: String) -> Never {
        FileHandle.standardError.write(Data((message + "\n").utf8))
        exit(1)
    }

    private static func signingKey(create: Bool) throws -> Curve25519.Signing.PrivateKey {
        var query = identity
        query[kSecReturnData as String] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(query as CFDictionary, &result)
        if status == errSecSuccess, let bytes = result as? Data {
            return try Curve25519.Signing.PrivateKey(rawRepresentation: bytes)
        }
        guard create, status == errSecItemNotFound else {
            fail("无法读取发布密钥，请在保存密钥的 Mac 上签名。钥匙串状态 \(status)")
        }
        let key = Curve25519.Signing.PrivateKey()
        var item = identity
        item[kSecValueData as String] = key.rawRepresentation
        item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        let added = SecItemAdd(item as CFDictionary, nil)
        guard added == errSecSuccess else { fail("无法保存发布密钥。钥匙串状态 \(added)") }
        return key
    }

    static func main() {
        do {
            let arguments = CommandLine.arguments.dropFirst()
            let initialize = arguments.elementsEqual(["--public-key"])
            guard initialize || arguments.count == 1 && arguments.first?.hasSuffix(".zip") == true else {
                fail("Usage: sign-update --public-key | QuotaRings-macOS.zip")
            }
            let key = try signingKey(create: initialize)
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
