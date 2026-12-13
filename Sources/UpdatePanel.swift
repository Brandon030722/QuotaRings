import AppKit
import SwiftUI

@MainActor
final class UpdatePanel: NSObject, ObservableObject, NSWindowDelegate {
    private var window: NSWindow?
    private var task: Task<Void, Never>?
    @Published private(set) var title = ""
    @Published private(set) var detail = ""
    @Published private(set) var state: State = .busy

    enum State { case offer, busy, installing, success, failed }
    private let reminders: UpdateReminders
    private let latest: (String) async throws -> MacUpdate?
    private var timer: Timer?
    private var offer: MacUpdate?
    private var manual = false

    init(defaults: UserDefaults = .standard,
         latest: @escaping (String) async throws -> MacUpdate? = { try await MacUpdate.latest(after: $0) }) {
        self.reminders = UpdateReminders(defaults: defaults)
        self.latest = latest
        super.init()
    }

    func start(updated: Bool) {
        schedule()
        if updated {
            display(.success, "更新完成", "Quota Rings \(current) 已重新启动。")
            present(activate: true)
        } else { backgroundCheck() }
    }

    private func schedule() {
        timer?.invalidate()
        let timer = Timer(timeInterval: UpdateReminders.interval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.backgroundCheck() }
        }
        if let until = reminders.defaults.object(forKey: "update.until") as? Date,
           until > Date(), until < timer.fireDate { timer.fireDate = until }
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    func backgroundCheck() {
        guard window == nil, task == nil else { return }
        begin(manual: false)
    }

    func show() {
        if window == nil {
            if task == nil { begin(manual: true) }
            else { manual = true }
        }
        present(activate: true)
    }

    private func present(activate: Bool) {
        if let window {
            NSApp.activate(ignoringOtherApps: true)
            window.makeKeyAndOrderFront(nil)
            return
        }
        let host = NSHostingController(rootView: UpdateView(model: self).preferredColorScheme(.dark))
        let panel = NSWindow(contentViewController: host)
        panel.title = "Quota Rings · 软件更新"
        panel.styleMask = [.titled, .closable, .fullSizeContentView]
        panel.titleVisibility = .hidden
        panel.titlebarAppearsTransparent = true
        panel.appearance = NSAppearance(named: .darkAqua)
        panel.isMovableByWindowBackground = true
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.isRestorable = false
        panel.isReleasedWhenClosed = false
        panel.delegate = self
        window = panel

        panel.setContentSize(NSSize(width: 414, height: state == .offer ? 258 : 162))
        panel.center()
        if activate {
            NSApp.activate(ignoringOtherApps: true)
            panel.makeKeyAndOrderFront(nil)
        } else { panel.orderFrontRegardless() }
    }

    private var current: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? ""
    }

    private func display(_ state: State, _ title: String, _ detail: String) {
        self.state = state
        self.title = title
        self.detail = detail
        if let panel = window {
            panel.setContentSize(NSSize(width: 414, height: state == .offer ? 258 : 162))
        }
        window?.standardWindowButton(.closeButton)?.isEnabled = state != .installing
    }

    func close() { window?.performClose(nil) }

    func windowShouldClose(_ sender: NSWindow) -> Bool { state != .installing }

    func windowWillClose(_ notification: Notification) {
        if let offer { reminders.later(offer.version); schedule() }
        offer = nil
        task?.cancel()
        task = nil
        window = nil
    }

    func skip() {
        if let offer { reminders.skip(offer.version) }
        offer = nil
        close()
    }

    func check() { begin(manual: true) }

    private func begin(manual: Bool) {
        guard task == nil else { return }
        self.manual = manual
        display(.busy, "正在检查更新", "当前版本 \(current) · 正在查询 GitHub 正式版")
        task = Task {
            defer { if !Task.isCancelled { task = nil } }
            do {
                let result = try await latest(current)
                try Task.checkCancellation()
                guard let update = result else {
                    if self.manual { display(.success, "已是最新版本", "当前使用 Quota Rings \(current)。") }
                    return
                }
                guard reminders.shouldPrompt(update.version, manual: self.manual) else { return }
                offer = update
                display(.offer, "发现新版本 \(update.version)", "当前版本 \(current)\n\n\(update.notes)")
                if window == nil { present(activate: false) }
            } catch {
                if self.manual && !Task.isCancelled {
                    display(.failed, "检查未完成", (error as? UpdateFailure ?? .network).rawValue)
                }
            }
        }
    }

    func install() {
        guard task == nil, let update = offer else { return }
        offer = nil
        task = Task {
            defer { if !Task.isCancelled { task = nil } }
            do {
                let target = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Applications/QuotaRings.app")
                guard Bundle.main.bundleURL.standardizedFileURL.path == target.standardizedFileURL.path else {
                    throw UpdateFailure.location
                }
                guard let key = Bundle.main.object(forInfoDictionaryKey: "UpdatePublicKey") as? String else {
                    throw UpdateFailure.verification
                }
                display(.busy, "正在下载 \(update.version)", "下载并验证签名后，将自动安装并重启。")
                let data = try await update.download(publicKey: key)
                try Task.checkCancellation()
                display(.busy, "正在验证安装程序", "已通过发布签名和 SHA-256 校验。")
                let installer = try await update.unpack(data)
                do {
                    try Task.checkCancellation()
                    display(.installing, "正在安装 \(update.version)", "Quota Rings 将在更新后自动重新打开。")
                    let config = NSWorkspace.OpenConfiguration()
                    config.arguments = ["--apply-update"]
                    config.createsNewApplicationInstance = true
                    let process = try await NSWorkspace.shared.openApplication(at: installer, configuration: config)
                    // The installer terminates this instance before swapping the app bundles.
                    while !process.isTerminated { try await Task.sleep(for: .milliseconds(500)) }
                    throw UpdateFailure.installation
                } catch {
                    try? FileManager.default.removeItem(at: installer.deletingLastPathComponent())
                    throw error
                }
            } catch {
                guard !Task.isCancelled else { return }
                let failure = error as? UpdateFailure ?? (error is URLError ? .network : .installation)
                display(.failed, "更新未完成", failure.rawValue)
            }
        }
    }
}

private struct UpdateView: View {
    @ObservedObject var model: UpdatePanel

    var body: some View {
        VStack(spacing: 12) {
            HStack(spacing: 16) {
                ZStack(alignment: .bottomTrailing) {
                    Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 66, height: 66)
                    if model.state == .success || model.state == .failed {
                        Image(systemName: model.state == .success ? "checkmark.circle.fill" : "exclamationmark.circle.fill")
                            .font(.system(size: 21)).symbolRenderingMode(.palette)
                            .foregroundStyle(.black, model.state == .success ? Color.green : Color.orange)
                    }
                }
                VStack(alignment: .leading, spacing: 6) {
                    Text(model.title).font(.system(size: 18, weight: .semibold))
                    if model.state == .offer {
                        ScrollView {
                            Text(verbatim: model.detail).font(.system(size: 13)).lineSpacing(3)
                                .frame(maxWidth: .infinity, alignment: .leading)
                        }.frame(height: 134)
                    } else {
                        Text(verbatim: model.detail).font(.system(size: 13)).foregroundStyle(.secondary)
                            .lineSpacing(3).fixedSize(horizontal: false, vertical: true)
                    }
                }
                Spacer(minLength: 0)
            }.frame(maxHeight: .infinity)
            HStack {
                if model.state == .offer {
                    Button("跳过此版本", action: model.skip).buttonStyle(.link)
                    Spacer()
                    Button("稍后提醒", action: model.close).keyboardShortcut(.cancelAction)
                    Button("立即更新", action: model.install).keyboardShortcut(.defaultAction)
                } else {
                    if model.state == .busy || model.state == .installing {
                        ProgressView().controlSize(.small)
                    }
                    Spacer()
                    Button(model.state == .busy ? "取消" : "关闭", action: model.close)
                        .keyboardShortcut(.cancelAction).disabled(model.state == .installing)
                    if model.state == .failed {
                        Button("重试", action: model.check).keyboardShortcut(.defaultAction)
                    }
                }
            }
        }
        .padding(.horizontal, 22).padding(.top, 28).padding(.bottom, 18)
        .frame(width: 414, height: model.state == .offer ? 258 : 162)
        .background(UpdateGlass())
    }
}

private struct UpdateGlass: NSViewRepresentable {
    func makeNSView(context: Context) -> NSVisualEffectView {
        let glass = NSVisualEffectView()
        glass.blendingMode = .behindWindow
        glass.material = .hudWindow
        glass.state = .active
        return glass
    }

    func updateNSView(_ view: NSVisualEffectView, context: Context) {}
}
