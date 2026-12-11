import AppKit
import SwiftUI

@MainActor
final class GatewayEditor: NSObject, NSWindowDelegate {
    private var window: NSWindow?

    func windowWillClose(_ notification: Notification) { window = nil }

    func show(_ profile: GatewayProfile?, saved: @escaping (GatewayProfile, Reading) -> Void) {
        if let window, window.isVisible {
            window.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
            return
        }
        let view = GatewayForm(existing: profile, close: { [weak self] in
            self?.window?.close()
            self?.window = nil
        }, saved: saved)
        let host = NSHostingController(rootView: view)
        let panel = NSWindow(contentViewController: host)
        panel.title = profile == nil ? "添加自定义网关" : "编辑网关"
        panel.delegate = self
        panel.styleMask = [.titled, .closable]
        panel.isReleasedWhenClosed = false
        panel.setContentSize(host.view.fittingSize)
        panel.center()
        panel.level = .floating
        window = panel
        NSApp.activate(ignoringOtherApps: true)
        panel.makeKeyAndOrderFront(nil)
    }
}

private struct GatewayForm: View {
    let existing: GatewayProfile?
    let close: () -> Void
    let saved: (GatewayProfile, Reading) -> Void
    private let providers: [SwitchGateway]
    @State private var draft: GatewayProfile
    @State private var secret = ""
    @State private var busy = false
    @State private var result: (GatewayProfile, Reading)?
    @State private var problem: String?

    init(existing: GatewayProfile?, close: @escaping () -> Void, saved: @escaping (GatewayProfile, Reading) -> Void) {
        self.existing = existing
        self.close = close
        self.saved = saved
        providers = SwitchGateway.available()
        _draft = State(initialValue: existing ?? GatewayProfile())
    }

    private var canReuse: Bool {
        guard let existing, existing.providerID == nil else { return false }
        return existing.address == draft.address
    }

    private var binding: Binding<String> {
        Binding(get: { draft.providerID ?? "" }, set: { selected in
            secret = ""
            let provider = providers.first { $0.id == selected }
            draft.providerID = provider?.id
            draft.address = provider?.base.absoluteString ?? ""
            draft.route = ""
            draft.name = provider?.base.host ?? ""
            draft.useAPIKeyHeader = false
        })
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            HStack(spacing: 12) {
                Image(systemName: "network").font(.system(size: 25, weight: .medium)).foregroundStyle(.tint)
                VStack(alignment: .leading, spacing: 3) {
                    Text("网关额度").font(.headline)
                    Text("通过只读接口查询余额或用量，测试时不会发送聊天请求。").foregroundStyle(.secondary).font(.callout)
                }
            }
            Divider()
            Grid(alignment: .leading, horizontalSpacing: 16, verticalSpacing: 13) {
                GridRow {
                    Text("密钥来源")
                    Picker("密钥来源", selection: binding) {
                        Text("手动输入").tag("")
                        ForEach(providers) { provider in
                            Text("CC Switch · " + (provider.base.host ?? "Codex")).tag(provider.id)
                        }
                        if let id = draft.providerID, !providers.contains(where: { $0.id == id }) {
                            Text("原配置已移除").tag(id)
                        }
                    }.labelsHidden()
                }
                GridRow {
                    Text("显示名称")
                    TextField("例如 我的网关", text: $draft.name)
                }
                GridRow {
                    Text("网关地址")
                    TextField("https://example.com/v1", text: $draft.address).disabled(draft.providerID != nil)
                }
                if draft.providerID == nil {
                    GridRow {
                        Text("API 密钥")
                        SecureField(canReuse ? "留空沿用钥匙串中的密钥" : "仅保存到本机钥匙串", text: $secret)
                    }
                }
                GridRow {
                    Text("认证方式")
                    Picker("认证方式", selection: $draft.useAPIKeyHeader) {
                        Text("Bearer Token").tag(false)
                        Text("x-api-key").tag(true)
                    }.labelsHidden().pickerStyle(.segmented)
                }
                GridRow {
                    Text("读取方式")
                    Picker("读取方式", selection: $draft.mode) {
                        ForEach(GatewayProfile.Mode.allCases, id: \.rawValue) { mode in
                            Text(mode.rawValue).tag(mode)
                        }
                    }.labelsHidden()
                }
                GridRow {
                    Text("查询路径")
                    TextField(draft.mode == .automatic ? "留空自动查找，或指定 /api/stats" : "例如 /api/account/quota", text: $draft.route)
                }
                if draft.mode != .automatic {
                    GridRow {
                        Text(draft.mode == .used ? "已用字段" : "剩余字段")
                        TextField("例如 data.remaining", text: $draft.valuePath)
                    }
                    if draft.mode == .remaining || draft.mode == .used {
                        GridRow {
                            Text("总额字段")
                            TextField("例如 data.limit，也可直接填数字", text: $draft.limitPath)
                        }
                    }
                }
            }
            .textFieldStyle(.roundedBorder)
            .disabled(busy)
            .onChange(of: draft) { _, _ in result = nil; problem = nil }
            .onChange(of: secret) { _, _ in result = nil; problem = nil }
            .frame(maxWidth: .infinity, alignment: .leading)
            Group {
                if let problem {
                    Label(problem, systemImage: "exclamationmark.circle").foregroundStyle(.orange)
                } else if let (profile, sample) = result {
                    Label("已连接  \(profile.route)   ·   剩余 \(sample.value ?? "—")", systemImage: "checkmark.circle.fill")
                        .foregroundStyle(.green)
                } else {
                    Text(draft.providerID == nil ? "密钥只会发送到填写的网关。切换地址时需要重新输入。" : "直接读取所选 Codex 配置中的密钥，地址随该配置锁定。")
                        .foregroundStyle(.secondary)
                }
            }.font(.callout).fixedSize(horizontal: false, vertical: true).frame(minHeight: 32, alignment: .leading)
            Divider()
            HStack {
                Button("取消", action: close).keyboardShortcut(.cancelAction)
                Spacer()
                if busy { ProgressView().controlSize(.small) }
                Button(busy ? "检测中…" : "测试连接", action: test).disabled(busy)
                Button("保存", action: save).keyboardShortcut(.defaultAction).disabled(result == nil || busy)
            }
        }
        .padding(22).frame(width: 472).fixedSize(horizontal: false, vertical: true)
    }

    private func test() {
        busy = true
        problem = nil
        result = nil
        var profile = draft
        let key = secret.trimmingCharacters(in: .whitespacesAndNewlines)
        profile.name = profile.name.trimmingCharacters(in: .whitespacesAndNewlines)
        profile.route = profile.route.trimmingCharacters(in: .whitespacesAndNewlines)
        Task {
            defer { busy = false }
            do {
                let base = try GatewayProfile.baseURL(profile.address)
                if profile.name.isEmpty { profile.name = base.host ?? "自定义网关" }
                guard modelName(profile.name) != nil, profile.name.count <= 40 else {
                    problem = "名称应为 1 至 40 个字符。"
                    return
                }
                if profile.providerID == nil && key.isEmpty && !canReuse { throw GatewayError.secret }
                let fields = [profile.address, profile.name, profile.route, profile.valuePath, profile.limitPath]
                if !key.isEmpty && fields.contains(where: { $0.contains(key) }) { throw GatewayError.address }
                result = try await GatewayAPI.check(profile, newKey: key)
            } catch { problem = GatewayError.describe(error) }
        }
    }

    private func save() {
        guard let (profile, sample) = result else { return }
        do {
            try GatewayCatalog.save(profile, secret: secret.trimmingCharacters(in: .whitespacesAndNewlines))
            saved(profile, sample)
            close()
        } catch { problem = "无法保存到本机，请检查登录钥匙串权限。" }
    }
}
