import AppKit

@main
struct Installer {
    @MainActor static func main() async {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        do { try await install() }
        catch {
            let message = NSAlert()
            message.messageText = "Quota Rings 安装失败"
            message.informativeText = error.localizedDescription
            app.activate(ignoringOtherApps: true)
            message.runModal()
            exit(1)
        }
    }

    @MainActor static func install() async throws {
        let files = FileManager.default
        let folder = files.homeDirectoryForCurrentUser.appendingPathComponent("Applications", isDirectory: true)
        let target = folder.appendingPathComponent("QuotaRings.app", isDirectory: true)
        let identifier = "local.quota-rings"
        func fail(_ text: String) -> NSError {
            NSError(domain: "QuotaRings.Install", code: 1, userInfo: [NSLocalizedDescriptionKey: text])
        }
        guard let payload = Bundle.main.url(forResource: "QuotaRings", withExtension: "app"),
              Bundle(url: payload)?.bundleIdentifier == identifier else { throw fail("请重新下载完整的安装包。") }
        try files.createDirectory(at: folder, withIntermediateDirectories: true)
        let staging = folder.appendingPathComponent(".quota-" + UUID().uuidString + ".app")
        try files.copyItem(at: payload, to: staging)
        var preserveBackup = false
        defer { if !preserveBackup { try? files.removeItem(at: staging) } }
        let exists = files.fileExists(atPath: target.path)
        if exists {
            guard Bundle(url: target)?.bundleIdentifier == identifier,
                  try target.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink != true else {
                throw fail("应用程序文件夹内有同名项目，请先移开。")
            }
            for running in NSRunningApplication.runningApplications(withBundleIdentifier: identifier)
                where running.bundleURL?.standardizedFileURL == target.standardizedFileURL {
                running.terminate()
                for _ in 0..<50 where !running.isTerminated { try await Task.sleep(for: .milliseconds(100)) }
                if !running.isTerminated { throw fail("请退出正在运行的 Quota Rings 再试。") }
            }
            guard renamex_np(staging.path, target.path, UInt32(RENAME_SWAP)) == 0 else {
                throw fail("无法替换应用，请检查应用程序文件夹权限。")
            }
        } else {
            try files.moveItem(at: staging, to: target)
        }
        do {
            _ = try await NSWorkspace.shared.openApplication(at: target, configuration: .init())
        } catch {
            if exists && renamex_np(staging.path, target.path, UInt32(RENAME_SWAP)) != 0 {
                preserveBackup = true
                throw fail("无法恢复先前版本。原应用保存在 \(staging.path)。")
            }
            throw error
        }
    }
}
