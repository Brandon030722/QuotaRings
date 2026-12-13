import AppKit
import CoreImage.CIFilterBuiltins
import SwiftUI

@MainActor
final class PhoneSetup: NSObject, NSWindowDelegate {
    private var window: NSWindow?
    private lazy var setup = Setup()

    func showOnce(defaults: UserDefaults) {
        let key = "phoneSetupShown"
        guard !defaults.bool(forKey: key) else { return }
        defaults.set(true, forKey: key)
        if !FileManager.default.fileExists(atPath: SyncSession.pairingFile.path) { show() }
    }

    func show() {
        if let window {
            window.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
            return
        }
        setup.updateStatus()
        let view = SetupView(setup: setup) { [weak self] in self?.window?.performClose(nil) }
        let host = NSHostingController(rootView: view.preferredColorScheme(.dark))
        let panel = NSWindow(contentViewController: host)
        panel.title = "Quota Rings · 连接手机"
        panel.styleMask = [.titled, .closable, .fullSizeContentView]
        panel.titleVisibility = .hidden
        panel.titlebarAppearsTransparent = true
        panel.appearance = NSAppearance(named: .darkAqua)
        panel.isReleasedWhenClosed = false
        panel.isMovableByWindowBackground = true
        panel.isRestorable = false
        panel.delegate = self
        panel.setContentSize(host.view.fittingSize)
        panel.center()
        window = panel
        NSApp.activate(ignoringOtherApps: true)
        panel.makeKeyAndOrderFront(nil)
    }

    func windowWillClose(_ notification: Notification) {
        setup.cancel()
        window = nil
    }
}

private struct Frost: NSViewRepresentable {
    func makeNSView(context: Context) -> NSVisualEffectView {
        let view = NSVisualEffectView()
        view.material = .hudWindow
        view.state = .active
        view.blendingMode = .behindWindow
        return view
    }
    func updateNSView(_ nsView: NSVisualEffectView, context: Context) {}
}

@MainActor
private final class Setup: ObservableObject {
    @Published var connected = FileManager.default.fileExists(atPath: SyncSession.pairingFile.path)
    @Published var link: String?
    @Published var status = ""
    @Published var busy = false
    @Published var failed = false
    private var poll: Task<Void, Never>?
    private var share: NSSharingService?
    var relay: SignedRelay? { try? SyncSession.relayProfile.get() }
    var profileError: Bool { if case .failure = SyncSession.relayProfile { return true }; return false }
    var scriptName: String { relay?.scriptName ?? "QuotaRingsGo" }
    private var script: URL { relay?.script ?? Bundle.main.url(forResource: "QuotaRingsGo", withExtension: "js")! }

    func airDrop() {
        share = NSSharingService(named: .sendViaAirDrop)
        if let share, share.canPerform(withItems: [script]) { share.perform(withItems: [script]) }
        else { showFile() }
    }

    func showFile() { NSWorkspace.shared.activateFileViewerSelecting([script]) }

    func cancel() {
        poll?.cancel()
        poll = nil
        link = nil
        failed = false
        status = ""
    }

    func copyLink() {
        guard let link else { return }
        let board = NSPasteboard.general
        board.clearContents()
        board.setData(Data(), forType: NSPasteboard.PasteboardType("org.nspasteboard.ConcealedType"))
        board.setString(link, forType: .string)
        let version = board.changeCount
        status = "已复制私密链接，60 秒后清除"
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) {
            if board.changeCount == version { board.clearContents() }
        }
    }

    func report(_ error: Error) {
        failed = true
        status = (error as? SyncError ?? .local).rawValue
    }

    func updateStatus() {
        guard !busy && link == nil else { return }
        guard !profileError else { report(SyncError.profile); return }
        connected = FileManager.default.fileExists(atPath: SyncSession.pairingFile.path)
        guard connected else { return }
        guard (try? SyncSession.link()) != nil, FileManager.default.fileExists(atPath: SyncSession.agent.path) else {
            failed = true
            status = "配对记录不完整，请停止同步后重新连接"
            return
        }
        if FileManager.default.fileExists(atPath: SyncSession.failure.path) {
            failed = true
            status = "上次同步失败，稍后自动重试"
        } else if let date = try? SyncSession.lastUpdate.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate {
            failed = false
            status = "上次同步 " + date.formatted(date: .omitted, time: .standard)
        }
    }

    func pair() {
        cancel()
        guard !profileError else { report(SyncError.profile); return }
        if connected {
            do { link = try SyncSession.link().pairing(script: scriptName) }
            catch { report(error) }
            return
        }
        let pair = Link()
        let challenge = UUID().uuidString.lowercased().replacingOccurrences(of: "-", with: "")
        poll = Task {
            if let relay {
                busy = true
                status = "正在建立临时配对…"
                do { try await relay.prepare(pair) }
                catch {
                    busy = false
                    if !Task.isCancelled { report(error) }
                    return
                }
                busy = false
                guard !Task.isCancelled else { return }
            }
            link = pair.pairing(script: scriptName) + "." + challenge
            status = "等待手机确认 · 二维码 5 分钟内有效"
            let expiration = Date().addingTimeInterval(300)
            var failures = 0
            while Date() < expiration {
                if Task.isCancelled { return }
                do {
                    let joined: Bool
                    if let relay { joined = try await relay.joined(pair, challenge: challenge) }
                    else { joined = try await Transport.joined(pair, challenge: challenge) }
                    if Task.isCancelled { return }
                    if joined && Date() < expiration {
                        // Finish a confirmed connection even if the user closes the guide.
                        poll = nil
                        busy = true
                        link = nil
                        status = "手机已确认，正在同步…"
                        do {
                            try await SyncSession.start(pair)
                            connected = true
                            status = "已连接 · 关闭窗口后继续同步"
                        } catch { report(error) }
                        busy = false
                        return
                    }
                    failures = 0
                } catch {
                    if Task.isCancelled { return }
                    failures += 1
                    if failures >= 3 || (error as? SyncError) == .limited {
                        link = nil
                        report(error)
                        return
                    }
                }
                try? await Task.sleep(for: .seconds(4))
            }
            if !Task.isCancelled {
                link = nil
                status = "二维码已过期，请重新生成"
            }
        }
    }

    func refresh() {
        guard !busy else { return }
        cancel()
        busy = true
        status = "正在同步…"
        Task {
            do { try await SyncSession.send(); status = "四环已更新" }
            catch { report(error) }
            busy = false
        }
    }

    func stop() {
        cancel()
        do {
            let previous = try? SyncSession.link()
            try SyncSession.stop()
            connected = false
            status = "已停止，重新连接将使用新的配对码"
            if let relay, let previous {
                busy = true
                Task {
                    defer { busy = false }
                    do { try await relay.clear(previous) }
                    catch { failed = true; status = "已停止，无法确认中转端已清除密文" }
                }
            }
        } catch { report(error) }
    }
}

private struct SetupView: View {
    @ObservedObject var setup: Setup
    let close: () -> Void
    @State private var confirmingStop = false
    @AppStorage("androidGuide") private var android = false
    @State private var showingDownload = false
    private let apk = "https://github.com/Brandon030722/QuotaRings/releases/latest/download/QuotaRings-Android.apk"
    private let green = Color(red: 0.30, green: 0.90, blue: 0.51)

    private func qr(_ link: String) -> NSImage {
        let filter = CIFilter.qrCodeGenerator()
        filter.message = Data(link.utf8)
        filter.correctionLevel = "M"
        let image = filter.outputImage!.transformed(by: CGAffineTransform(scaleX: 8, y: 8))
        let pixels = CIContext().createCGImage(image, from: image.extent)!
        return NSImage(cgImage: pixels, size: image.extent.size)
    }

    private func instruction(_ icon: String, _ title: String, _ detail: String) -> some View {
        HStack(alignment: .top, spacing: 12) {
            Image(systemName: icon).foregroundStyle(green).font(.system(size: 17, weight: .medium))
                .frame(width: 21, height: 21)
            VStack(alignment: .leading, spacing: 4) {
                Text(title).font(.system(size: 14, weight: .semibold))
                Text(detail).font(.system(size: 12)).foregroundStyle(.secondary)
                    .lineSpacing(2).fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private var instructions: some View {
        VStack(alignment: .leading, spacing: 15) {
            if setup.profileError {
                Text(SyncError.profile.rawValue)
            } else if setup.relay != nil {
                Text("iPhone · 已配置中转").font(.callout.bold()).foregroundStyle(green)
            } else {
                Picker("手机系统", selection: $android) {
                    Text("iPhone").tag(false)
                    Text("Android").tag(true)
                }.labelsHidden().pickerStyle(.segmented)
                    .onChange(of: android) { showingDownload = false }
            }
            if !setup.profileError && setup.relay == nil && android {
                instruction("arrow.down.app", "安装 Android 版", "用手机相机扫下载码，打开 APK 完成安装。")
                HStack(spacing: 14) {
                    Button(showingDownload ? "收起下载码" : "显示下载码") { showingDownload.toggle() }
                        .disabled(setup.link != nil || setup.busy)
                    Button("下载 APK") { NSWorkspace.shared.open(URL(string: apk)!) }.buttonStyle(.link)
                }.padding(.leading, 33)
                instruction("qrcode.viewfinder", "在应用里扫配对码", "打开 Quota Rings，点「扫描配对码」，扫码后确认连接。")
                instruction("rectangle.stack", "添加到桌面", "在手机点「添加到桌面」，或长按桌面选择 Quota Rings 小组件。")
            } else if !setup.profileError {
                instruction("square.and.arrow.up", "把脚本发到 iPhone", "先安装并打开 Scriptable，再把收到的脚本存入「iCloud 云盘 → Scriptable」。")
                HStack(spacing: 14) {
                    Button("隔空投送", action: setup.airDrop)
                    Button("显示脚本", action: setup.showFile).buttonStyle(.link)
                }.padding(.leading, 33)
                instruction("qrcode.viewfinder", "用 iPhone 相机扫码", "确认脚本列表里有 \(setup.scriptName)，已配对的手机无需再次扫码。")
                instruction("rectangle.stack", "添加主屏幕小组件", "添加中号 Scriptable，编辑小组件并选择 \(setup.scriptName)。")
            }
        }.frame(width: 265, height: 288, alignment: .topLeading)
    }

    @ViewBuilder private var pairing: some View {
        if showingDownload {
            VStack(spacing: 10) {
                Text("Android 安装包 · 公开下载码").font(.callout.bold())
                Image(nsImage: qr(apk)).interpolation(.none).resizable().frame(width: 176, height: 176)
                    .padding(17).background(.white, in: RoundedRectangle(cornerRadius: 17))
                Button("已安装，下一步") { showingDownload = false }
            }
        } else if let link = setup.link {
            VStack(spacing: 9) {
                Text("私密配对码 · 请勿分享").font(.callout.bold())
                Image(nsImage: qr(link)).interpolation(.none).resizable().frame(width: 176, height: 176)
                    .padding(17).background(.white, in: RoundedRectangle(cornerRadius: 17))
                HStack(spacing: 18) {
                    Button("复制配对链接", action: setup.copyLink)
                    Button("隐藏", action: setup.cancel)
                }.buttonStyle(.link).font(.callout)
            }
        } else {
            VStack(spacing: 14) {
                if setup.busy { ProgressView().frame(height: 58) }
                else {
                    Image(systemName: setup.connected ? "checkmark.circle" : "qrcode.viewfinder")
                        .font(.system(size: 48, weight: .light)).foregroundStyle(green).frame(height: 58)
                }
                Text(setup.connected ? "已开启自动同步" : "手机确认后开始同步")
                    .font(.system(size: 14, weight: .semibold))
                Button(setup.connected ? "显示配对码" : "生成配对码", action: setup.pair)
                    .controlSize(.large).buttonStyle(.borderedProminent).tint(green)
                    .foregroundStyle(.black).disabled(setup.busy)
                if setup.connected {
                    Button("立即同步", action: setup.refresh).buttonStyle(.link).disabled(setup.busy)
                }
            }
            .frame(width: 210, height: 216)
            .background(.white.opacity(0.055), in: RoundedRectangle(cornerRadius: 21))
            .overlay(RoundedRectangle(cornerRadius: 21).stroke(.white.opacity(0.12)))
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack(spacing: 11) {
                Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 46, height: 46)
                VStack(alignment: .leading, spacing: 3) {
                    Text(setup.connected ? "手机同步" : "连接手机").font(.system(size: 22, weight: .bold))
                    Text(setup.connected ? "已连接，关掉窗口后会继续同步" : "桌面四环已就绪，手机可以稍后连接")
                        .font(.callout).foregroundStyle(.secondary)
                }
                Spacer()
                if setup.connected {
                    Button("停止同步", role: .destructive) { confirmingStop = true }
                        .disabled(setup.busy)
                }
            }
            HStack(alignment: .center, spacing: 26) {
                instructions
                pairing.frame(width: 210, height: 288)
            }
            Divider()
            HStack(spacing: 7) {
                Image(systemName: setup.failed ? "exclamationmark.circle" : "lock.fill")
                    .foregroundStyle(setup.failed ? Color.orange : green)
                Text(setup.status.isEmpty ? "手机确认后才会开启同步" : setup.status)
                    .font(.system(size: 13, weight: .medium))
                Spacer()
                if setup.relay == nil && !setup.profileError {
                    Button("手机教程") {
                        let folder = android ? "Android" : "iOS"
                        NSWorkspace.shared.open(URL(string: "https://github.com/Brandon030722/QuotaRings/blob/main/\(folder)/README.md")!)
                    }.buttonStyle(.link)
                }
                Button(setup.connected || setup.busy ? "完成" : "暂时跳过", action: close)
                    .keyboardShortcut(.cancelAction)
            }
            Text(setup.profileError ? "当前暂停同步" : setup.relay != nil ? "Mac 每 5 分钟向已配置的中转发送加密读数。手机后台刷新由系统安排。" : "Mac 每 5 分钟检查，变化时加密发送，余量不足时降频。ntfy.sh 可见网络地址、时间和随机频道名。手机后台刷新由系统安排。")
                .foregroundStyle(.secondary).font(.system(size: 12)).lineSpacing(3)
                .fixedSize(horizontal: false, vertical: true)
        }
        .padding(.horizontal, 27).padding(.top, 32).padding(.bottom, 22)
        .frame(width: 560)
        .tint(green)
        .background {
            ZStack {
                Frost()
                LinearGradient(colors: [Color(red: 0.14, green: 0.17, blue: 0.18).opacity(0.84),
                                        Color(red: 0.10, green: 0.11, blue: 0.12).opacity(0.9)],
                               startPoint: .topLeading, endPoint: .bottomTrailing)
            }.ignoresSafeArea()
        }
        .onReceive(Timer.publish(every: 30, on: .main, in: .common).autoconnect()) { _ in setup.updateStatus() }
        .alert("停止本机同步？", isPresented: $confirmingStop) {
            Button("停止同步", role: .destructive, action: setup.stop)
            Button("取消", role: .cancel) {}
        } message: { Text("手机会保留上次读数。重新开启时需要再次扫码。") }
    }
}
