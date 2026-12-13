import AppKit
import SwiftUI

struct DetailData: Equatable {
    let source: Source
    let reading: Reading?
    let selected: Meter?
    let activity: Activity?
    let message: String?
    let updating: Bool
    let automatic: Bool
    var history: [QuotaPoint] = []
    var daily: [UsageDay] = []
    var breakdowns: [String: DayBreakdown] = [:]
    var customRates: [String: ModelRate] = [:]
    var today: String { UsageDates.key(zone: reading?.usageZone.flatMap(TimeZone.init(identifier:)) ?? .current) }
}

// Keep the panel and SwiftUI state alive while new samples arrive or the desktop card moves.
@MainActor
final class DetailModel: ObservableObject {
    @Published var data: DetailData
    @Published var pinned = false
    var close: () -> Void = {}
    var reload: () -> Void = {}
    var select: (String?) -> Void = { _ in }
    var configure: () -> Void = {}
    var addGateway: () -> Void = {}
    var replace: (Source) -> Void = { _ in }
    var setRate: (String, ModelRate?) -> Void = { _,_ in }

    init(_ data: DetailData) { self.data = data }
}

private final class InspectorWindow: NSPanel {
    override var canBecomeKey: Bool { true }
    var dismiss: (() -> Void)?
    override func cancelOperation(_ sender: Any?) { dismiss?() }
}

@MainActor
final class DetailPanel {
    private let panel: InspectorWindow
    private var model: DetailModel?
    private weak var host: NSWindow?
    private var monitors: [Any] = []
    var source: Source? { panel.isVisible ? model?.data.source : nil }
    var isPinned: Bool { model?.pinned == true }
    var visibleFrame: NSRect? { panel.isVisible ? panel.frame : nil }
    var onDismiss: (() -> Void)?

    init() {
        let frame = NSRect(x: 0, y: 0, width: 366, height: 320)
        panel = InspectorWindow(contentRect: frame, styleMask: [.borderless, .nonactivatingPanel],
                                backing: .buffered, defer: false)
        panel.title = "Quota Rings · 详情"
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.isReleasedWhenClosed = false
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.animationBehavior = .none
        panel.appearance = NSAppearance(named: .darkAqua)
        panel.dismiss = { [weak self] in self?.hide() }
    }

    func show(_ next: DetailModel, beside host: NSWindow, anchor: CGFloat) {
        self.host = host
        let alreadyVisible = panel.isVisible
        next.pinned = isPinned
        next.close = { [weak self] in self?.hide() }
        model = next
        let material = NSVisualEffectView(frame: NSRect(origin: .zero, size: panel.frame.size))
        material.material = .hudWindow
        material.blendingMode = .behindWindow
        material.state = .active
        material.wantsLayer = true
        material.layer?.cornerCurve = .continuous
        material.layer?.cornerRadius = 21
        material.layer?.masksToBounds = true
        let content = NSHostingView(rootView: DetailView(model: next).environment(\.colorScheme, .dark))
        content.sizingOptions = []
        content.frame = material.bounds
        content.autoresizingMask = [.width, .height]
        material.addSubview(content)
        panel.contentView = material
        reposition(anchor: anchor)
        let animate = !alreadyVisible && !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        panel.alphaValue = animate ? 0 : 1
        panel.makeKeyAndOrderFront(nil)
        if animate {
            NSAnimationContext.runAnimationGroup { context in
                context.duration = 0.14
                panel.animator().alphaValue = 1
            }
        }
        watchOutsideClicks()
    }

    func reposition(anchor: CGFloat) {
        guard let host, let area = host.screen?.visibleFrame else { return }
        let size = panel.frame.size
        let gap: CGFloat = 10
        let parent = host.frame
        if parent.height > parent.width {
            let sideX = parent.midX < area.midX ? parent.maxX + gap : parent.minX - gap - size.width
            let x = max(area.minX + gap, min(sideX, area.maxX - size.width - gap))
            let y = max(area.minY + gap, min(parent.maxY - anchor - size.height / 2, area.maxY - size.height - gap))
            panel.setFrameOrigin(NSPoint(x: x.rounded(), y: y.rounded()))
            return
        }
        let x = min(max(parent.minX + anchor - size.width / 2, area.minX + gap), area.maxX - size.width - gap)
        let below = parent.minY - gap - size.height
        let above = parent.maxY + gap
        let y = below >= area.minY + gap ? below : min(above, area.maxY - size.height - gap)
        panel.setFrameOrigin(NSPoint(x: x.rounded(), y: max(area.minY + gap, y).rounded()))
    }

    func update(_ data: DetailData) {
        guard model?.data != data else { return }
        model?.data = data
    }

    func hide() {
        guard model != nil else { return }
        for monitor in monitors { NSEvent.removeMonitor(monitor) }
        monitors.removeAll()
        panel.orderOut(nil)
        panel.contentView = nil
        model = nil
        onDismiss?()
    }

    private func watchOutsideClicks() {
        guard monitors.isEmpty else { return }
        let clicks: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown, .otherMouseDown]
        if let outside = NSEvent.addGlobalMonitorForEvents(matching: clicks, handler: { [weak self] _ in
            guard let self, !self.isPinned else { return }
            self.hide()
        }) { monitors.append(outside) }
        if let local = NSEvent.addLocalMonitorForEvents(matching: clicks.union(.keyDown), handler: { [weak self] event in
            guard let self else { return event }
            if event.type == .keyDown {
                if event.keyCode == 53, NSApp.modalWindow == nil, event.window == self.panel {
                    self.hide()
                    return nil
                }
            } else if !self.isPinned, event.window != self.panel, event.window != self.host,
                      event.window?.isKind(of: NSPanel.self) != true, event.window?.level == .normal {
                self.hide()
            }
            return event
        }) { monitors.append(local) }
    }
}

struct DetailView: View {
    @ObservedObject var model: DetailModel
    private var data: DetailData { model.data }
    private var reading: Reading? { data.reading }
    private var selected: Meter? { data.selected }
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var showingUsed = false
    @State private var absoluteTime = false
    @State private var page: Page = .summary
    @State private var hoveredButton: String?
    @State private var range = 1
    private enum Page: Equatable { case summary, models, trend, daily, day(String), costs, editRate(String) }
    private let quiet = Color.white.opacity(0.68)
    private let green = Color(red: 0.31, green: 0.90, blue: 0.55)

    var body: some View {
        VStack(spacing: 0) {
            header
            Spacer(minLength: 0)
            switch page {
            case .summary:
                summary
                Spacer(minLength: 6)
                SpendStrip(data: data) { range = 1; page = .costs }
            case .costs:
                SpendView(data: data, range: $range) { page = .editRate($0) }
            case .editRate(let name):
                RateEditor(name: name, custom: data.customRates[name.lowercased()]) { value in
                    model.setRate(name, value)
                    page = .costs
                }.id(name)
            case .models: modelList
            case .trend: TrendView(points: data.history, name: selected?.name ?? "余额", balance: reading?.balances.first)
            case .daily: DailyView(days: data.daily) { page = .day($0) }
            case .day(let date):
                if let day = data.daily.first(where: { $0.date == date }) {
                    ModelDayView(day: day, detail: data.breakdowns[date] ?? DayBreakdown())
                } else {
                    Text("日期已超出显示范围").foregroundStyle(quiet)
                }
            }
            Spacer(minLength: 0)
            Rectangle().fill(.white.opacity(0.13)).frame(height: 1)
            footer.padding(.top, 10)
        }
        .padding(.horizontal, 19).padding(.top, 16).padding(.bottom, 13)
        .frame(width: 366, height: 320)
        .foregroundStyle(.white)
        .background(LinearGradient(colors: [Color(white: 0.12).opacity(0.62), Color(white: 0.075).opacity(0.72)],
                                   startPoint: .topLeading, endPoint: .bottomTrailing))
        .overlay {
            RoundedRectangle(cornerRadius: 21, style: .continuous)
                .strokeBorder(LinearGradient(colors: [.white.opacity(0.27), .white.opacity(0.07), .white.opacity(0.18)],
                                            startPoint: .topLeading, endPoint: .bottomTrailing), lineWidth: 1)
        }
        .animation(reduceMotion ? nil : .easeInOut(duration: 0.18), value: page)
        .onChange(of: data.source) { _, _ in page = .summary; showingUsed = false }
        .onChange(of: reading?.metric == nil) { _, missing in if missing && page == .trend { page = .summary } }
    }

    private func icon(_ symbol: String, _ title: String, active: Bool = false, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol).font(.system(size: 13, weight: .medium))
                .foregroundStyle(active ? green : .white.opacity(0.87))
                .frame(width: 26, height: 26)
                .background(.white.opacity(hoveredButton == title ? 0.16 : 0.055), in: Circle())
                .contentShape(Circle())
        }
        .buttonStyle(.plain).help(title).accessibilityLabel(title)
        .onHover { over in hoveredButton = over ? title : nil }
    }

    private var pageTitle: String {
        switch page {
        case .summary: return data.source.name
        case .models: return data.source == .codex ? "其他额度组" : "共用额度的模型"
        case .trend: return reading?.balances.first == nil ? "剩余额度趋势" : "余额趋势"
        case .daily: return "每日用量"
        case .costs: return "模型花费 · " + data.source.name
        case .editRate: return "自定义单价"
        case .day(let date): return date + " · 模型明细"
        }
    }

    private var header: some View {
        HStack(spacing: 8) {
            if case .day = page {
                icon("chevron.left", "返回每日用量") { page = .daily }
            } else if case .editRate = page {
                icon("chevron.left", "返回模型花费") { page = .costs }
            } else if page != .summary { icon("chevron.left", "返回额度") { page = .summary } }
            Text(pageTitle)
                .font(.system(size: 15, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.84)
            Spacer(minLength: 0)
            icon(model.pinned ? "pin.fill" : "pin", model.pinned ? "取消固定" : "固定详情卡", active: model.pinned) {
                model.pinned.toggle()
            }
            icon("xmark", "关闭详情", action: model.close)
        }.frame(height: 28)
    }

    @ViewBuilder private var summary: some View {
        if let selected, let reading {
            VStack(spacing: 11) {
                HStack(spacing: 19) {
                    gauge(selected)
                    VStack(alignment: .leading, spacing: 8) {
                        if let used = selected.used, let total = selected.total {
                            Text("\(selected.name) · 已用 \(used.formatted()) / \(total.formatted())")
                                .font(.system(size: 11.5, weight: .medium)).foregroundStyle(quiet)
                                .lineLimit(2).fixedSize(horizontal: false, vertical: true)
                        } else {
                            Text(selected.name + "额度").font(.system(size: 12, weight: .medium)).foregroundStyle(quiet)
                        }
                        resetClock(selected)
                        modelLink(reading)
                    }.frame(maxWidth: .infinity, alignment: .leading)
                }
                if reading.meters.count > 1 { picker(reading.meters) }
            }
        } else if let reading, let balance = reading.balances.first {
            VStack(spacing: 7) {
                Text(balance.text).font(.system(size: 36, weight: .medium, design: .rounded)).minimumScaleFactor(0.55).lineLimit(1)
                ForEach(reading.balances.dropFirst().map(\.text), id: \.self) { Text($0).font(.headline) }
                Text(balance.available ? "API 余额可用" : "余额不足").font(.callout).foregroundStyle(balance.available ? green : .orange)
                Button(data.source.isGateway ? "编辑网关" : "管理密钥", action: model.configure).buttonStyle(.plain).foregroundStyle(quiet).padding(.top, 6)
            }
        } else {
            connection
        }
    }

    private func gauge(_ meter: Meter) -> some View {
        let amount = showingUsed ? 100 - meter.percent : meter.percent
        let color: Color = showingUsed ? .cyan : (meter.percent <= 10 ? .red : (meter.percent <= 20 ? .yellow : green))
        return Button {
            withAnimation(reduceMotion ? nil : .easeInOut(duration: 0.35)) { showingUsed.toggle() }
        } label: {
            ZStack {
                Circle().stroke(.white.opacity(0.12), lineWidth: 7)
                if amount > 0 {
                    Circle().trim(from: 0, to: amount / 100)
                        .stroke(color.gradient, style: StrokeStyle(lineWidth: 7, lineCap: .round))
                        .rotationEffect(.degrees(-90))
                }
                VStack(spacing: 1) {
                    Text(Meter("", remaining: amount)?.text ?? "—")
                        .font(.system(size: 24, weight: .semibold, design: .rounded))
                        .monospacedDigit().contentTransition(.numericText())
                    Text(showingUsed ? "已用" : "剩余").font(.system(size: 11)).foregroundStyle(quiet)
                }
            }
            .frame(width: 90, height: 90).padding(5).contentShape(Circle())
        }
        .buttonStyle(.plain).help("点击切换已用与剩余")
        .accessibilityLabel("切换已用与剩余")
        .animation(reduceMotion ? nil : .easeInOut(duration: 0.34), value: amount)
    }

    @ViewBuilder private func resetClock(_ meter: Meter) -> some View {
        if let reset = meter.reset {
            Button { absoluteTime.toggle() } label: {
                TimelineView(.periodic(from: .now, by: 1)) { timeline in
                    let seconds = max(0, Int(ceil(reset.timeIntervalSince(timeline.date))))
                    let time = absoluteTime ? reset.formatted(.dateTime.month(.defaultDigits).day().hour().minute().locale(Locale(identifier: "zh_CN"))) : ResetClock.duration(seconds)
                    Text(seconds == 0 ? "等待重置确认" : time + (absoluteTime ? " 重置" : " 后重置"))
                        .font(.system(size: 16, weight: .semibold, design: .rounded))
                        .monospacedDigit().lineLimit(1).minimumScaleFactor(0.76)
                }
            }.buttonStyle(.plain).help("切换倒计时与重置日期").accessibilityLabel("切换重置时间")
        } else {
            Text(meter.percent == 100 ? "额度充足" : "重置时间未知").font(.system(size: 16, weight: .medium))
        }
    }

    @ViewBuilder private func modelLink(_ value: Reading) -> some View {
        let line = data.activity?.model ?? (value.models.isEmpty ? (value.note ?? "共享额度") : "\(value.models.count) 个模型共用")
        if value.models.isEmpty {
            Text(line).font(.system(size: 12)).foregroundStyle(quiet).lineLimit(1).truncationMode(.middle).help(line)
        } else {
            Button { page = .models } label: {
                HStack(spacing: 4) {
                    Text(line).lineLimit(1).truncationMode(.middle)
                    Image(systemName: "chevron.right").font(.system(size: 10, weight: .semibold))
                }.font(.system(size: 12)).foregroundStyle(quiet).contentShape(Rectangle())
            }.buttonStyle(.plain).help(data.source == .codex ? "查看其他额度组" : "查看共用额度的模型")
        }
    }

    private func picker(_ meters: [Meter]) -> some View {
        HStack(spacing: 5) {
            ForEach(meters, id: \.name) { meter in
                let chosen = meter.name == selected?.name
                Button { model.select(meter.name) } label: {
                    HStack(spacing: 6) {
                        Text(meter.name)
                        Text(meter.text).fontWeight(.semibold).monospacedDigit()
                    }.font(.system(size: 12)).frame(maxWidth: .infinity, minHeight: 30)
                    .background(.white.opacity(chosen ? 0.15 : 0.001), in: RoundedRectangle(cornerRadius: 9))
                    .foregroundStyle(chosen ? .white : quiet)
                    .contentShape(Rectangle())
                }.buttonStyle(.plain).help("在桌面显示" + meter.name + "额度")
            }
        }.padding(3).background(.black.opacity(0.19), in: RoundedRectangle(cornerRadius: 12))
    }

    private var connection: some View {
        let needsKey = data.source == .deepseek || data.source == .openRouter
        let canSetup = needsKey || data.source == .claude || data.source.isGateway
        return VStack(spacing: 13) {
            Image(systemName: needsKey ? "key.fill" : "link").font(.system(size: 25)).foregroundStyle(quiet)
            Text(needsKey && (data.message == nil || data.message == data.source.setupHint)
                    ? "密钥保存在这台 Mac 的钥匙串中" : (data.message ?? data.source.setupHint))
                .font(.system(size: 13)).multilineTextAlignment(.center)
            Button(data.source.isGateway ? "编辑网关" : (canSetup ? (needsKey ? "设置 API 密钥" : "管理 Claude Code 连接") : "重新读取"),
                   action: canSetup ? model.configure : model.reload)
                .buttonStyle(.bordered).controlSize(.large)
        }.frame(maxWidth: .infinity)
    }

    private var modelList: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 0) {
                ForEach(reading?.models ?? [], id: \.self) { name in
                    HStack {
                        Text(name).font(.system(size: 12.5)).lineLimit(1).truncationMode(.middle)
                        Spacer()
                        if name == data.activity?.model { Text("最近使用").font(.caption2).foregroundStyle(green) }
                    }.padding(.vertical, 6).padding(.trailing, 8).help(name)
                    Divider()
                }
            }
        }.frame(height: 154)
    }

    private var footer: some View {
        HStack(spacing: 8) {
            if data.updating {
                ProgressView().controlSize(.small).frame(width: 24, height: 24)
            } else {
                icon("arrow.clockwise", "刷新当前额度", action: model.reload)
            }
            if let reading {
                if reading.stale {
                    Text(data.message ?? "上次读数").foregroundStyle(.orange).lineLimit(1)
                } else {
                    Text("更新于 " + reading.updated.formatted(.dateTime.hour().minute().second().locale(Locale(identifier: "zh_CN"))))
                        .foregroundStyle(quiet).monospacedDigit()
                }
            }
            Spacer(minLength: 2)
            if !data.daily.isEmpty {
                Button(page == .daily ? "额度" : "每日用量") { page = page == .daily ? .summary : .daily }
                    .buttonStyle(.plain).font(.system(size: 12, weight: .medium)).padding(.horizontal, 3)
            }
            if reading?.metric != nil {
                Button { page = page == .trend ? .summary : .trend } label: {
                    Label(page == .trend ? "额度" : "趋势", systemImage: page == .trend ? "gauge.with.dots.needle.67percent" : "chart.xyaxis.line")
                        .font(.system(size: 12, weight: .medium)).labelStyle(.titleAndIcon)
                }.buttonStyle(.plain).padding(.horizontal, 3)
            }
            Menu {
                if (reading?.meters.count ?? 0) > 1 {
                    Button(data.automatic ? "✓ 自动显示较低额度" : "自动显示较低额度") { model.select(nil) }
                }
                if data.source == .claude || data.source == .deepseek || data.source == .openRouter {
                    Button(data.source == .claude ? "管理 Claude Code 连接" : "管理 API 密钥", action: model.configure)
                }
                if data.source.isGateway { Button("编辑网关…", action: model.configure) }
                Menu("更换此环") {
                    ForEach(Source.allCases, id: \.rawValue) { id in
                        Button((id == data.source ? "✓ " : "") + id.name) { model.replace(id) }
                    }
                    Divider()
                    Button("添加自定义网关…", action: model.addGateway)
                }
            } label: {
                Image(systemName: "ellipsis").font(.system(size: 13, weight: .semibold))
                    .frame(width: 26, height: 26).background(.white.opacity(0.06), in: Circle())
            }.menuStyle(.borderlessButton).menuIndicator(.hidden).fixedSize().help("更多操作").accessibilityLabel("更多操作")
        }.font(.system(size: 11.5)).frame(height: 27)
    }
}
