import AppKit

@main
struct Installer {
    private static let isUpdate = CommandLine.arguments.contains("--apply-update")

    @MainActor static func main() async {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        defer { if isUpdate { cleanDownload() } }
        do { try await install() }
        catch {
            let message = NSAlert()
            message.messageText = "Quota Rings 安装失败"
            message.informativeText = error.localizedDescription
            app.activate(ignoringOtherApps: true)
            message.runModal()
            if isUpdate { cleanDownload() }
            exit(1)
        }
    }

    private static func cleanDownload() {
        let files = FileManager.default
        let bundle = Bundle.main.bundleURL
        let folder = bundle.deletingLastPathComponent()
        let prefix = "QuotaRingsUpdate-"
        guard bundle.lastPathComponent == "Install Quota Rings.app",
              folder.lastPathComponent.hasPrefix(prefix),
              UUID(uuidString: String(folder.lastPathComponent.dropFirst(prefix.count))) != nil,
              folder.deletingLastPathComponent().resolvingSymlinksInPath().path ==
                files.temporaryDirectory.resolvingSymlinksInPath().path else { return }
        try? files.removeItem(at: bundle)
        _ = rmdir(folder.path)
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
        if isUpdate {
            guard exists,
                  let installed = Bundle(url: target)?.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String,
                  let version = Bundle(url: payload)?.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String,
                  version.compare(installed, options: .numeric) == .orderedDescending else {
                throw fail("当前版本已变化，请重新检查更新。")
            }
        }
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
                if isUpdate { NSWorkspace.shared.open(target) }
                throw fail("无法替换应用，请检查应用程序文件夹权限。")
            }
        } else {
            try files.moveItem(at: staging, to: target)
        }
        do {
            let config = NSWorkspace.OpenConfiguration()
            if isUpdate { config.arguments = ["--updated"] }
            _ = try await NSWorkspace.shared.openApplication(at: target, configuration: config)
        } catch {
            if exists && renamex_np(staging.path, target.path, UInt32(RENAME_SWAP)) != 0 {
                preserveBackup = true
                throw fail("无法恢复先前版本。原应用保存在 \(staging.path)。")
            }
            if isUpdate { NSWorkspace.shared.open(target) }
            throw error
        }
    }
}
