// Render the actual updater with an isolated preference suite and no network or installation.
import AppKit

@main @MainActor enum UpdateDemo {
    static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        Task {
            await run()
            app.terminate(nil)
        }
        app.run()
    }

    static func run() async {
        let domain = UUID().uuidString
        let defaults = UserDefaults(suiteName: domain)!
        defer { defaults.removePersistentDomain(forName: domain) }
        var version = "1.6.9", calls = 0, failed = false
        func makePanel() -> UpdatePanel {
            UpdatePanel(defaults: defaults) { _ in
                calls += 1
                try await Task.sleep(for:.milliseconds(25))
                if failed { throw UpdateFailure.network }
                let json: [String:Any] = [
                    "tag_name":"v"+version, "draft":false, "prerelease":false,
                    "body":"### 示例\n启动后自动检查新版本，有更新时提醒你。\n- 可以稍后提醒，或跳过这次更新。\n- 手动检查仍能找到跳过的版本。",
                    "assets":[["name":"QuotaRings-macOS.zip","size":123,"digest":"sha256:"+String(repeating:"a",count:64)],
                              ["name":"QuotaRings-macOS.zip.sig","size":64]]
                ]
                return try MacUpdate.parse(JSONSerialization.data(withJSONObject: json), current: "1.6.8")
            }
        }
        func wait() async { try? await Task.sleep(for:.milliseconds(350)) }
        func panel() -> NSWindow? { NSApp.windows.first { $0.isVisible && $0.title=="Quota Rings · 软件更新" } }
        let first = makePanel()
        first.start(updated:false)
        first.backgroundCheck()
        await wait()
        precondition(calls == 1 && first.state == .offer)
        first.close()
        let next = makePanel()
        next.start(updated:false)
        await wait()
        precondition(panel() == nil)
        next.backgroundCheck()
        next.show()
        await wait()
        precondition(calls == 3 && next.state == .offer && panel() != nil)
        let view = panel()!.contentView!
        precondition(view.bounds.height >= 250)
        let bitmap = view.bitmapImageRepForCachingDisplay(in:view.bounds)!
        view.cacheDisplay(in:view.bounds,to:bitmap)
        try! bitmap.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:CommandLine.arguments[1]))
        next.skip()
        next.backgroundCheck()
        await wait()
        precondition(panel() == nil && defaults.string(forKey:"update.skip")==version)
        version = "1.6.10"
        next.backgroundCheck()
        await wait()
        precondition(panel() != nil && next.title.contains(version))
        next.close()
        version = "1.6.8"
        next.backgroundCheck()
        await wait()
        precondition(panel() == nil)
        next.show()
        await wait()
        precondition(next.title == "已是最新版本")
        next.close()
        failed = true
        next.backgroundCheck()
        await wait()
        precondition(panel() == nil)
        next.show()
        await wait()
        precondition(next.state == .failed)
        next.close()
        print("PASS Mac startup, manual during background check, later, skip, next version, silent success and network failure")
    }
}
