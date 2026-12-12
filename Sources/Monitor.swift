import AppKit

@MainActor
final class Monitor {
    private(set) var readings: [Source: Reading] = [:]
    private(set) var messages: [Source: String] = [:]
    private(set) var activities: [Source: Activity] = [:]
    private(set) var recent: Activity?
    private(set) var history: QuotaHistory
    var onChange: (() -> Void)?
    var onFinished: ((TurnDone) -> Void)?
    private let conversations = ConversationScanner()
    private var filtering = CompletionFilter()
    private var collecting = false

    func setRate(_ rate: ModelRate?, for model: String) {
        history.setRate(rate, model: model)
        onChange?()
    }

    private func applyConversations(_ change: ConversationChanges) {
        if change.usage.values.contains(where: { !$0.isEmpty }) {
            history.recordSessions(change.usage)
            onChange?()
        }
        for turn in filtering.take(change.finished) where BubbleMode.current != .off { onFinished?(turn) }
    }

    private let scanner = LocalScanner()
    private let google = Antigravity()
    private var timer: Timer?
    private var scanning = false
    private var loading: Set<Source> = []
    private var next: [Source: Date] = [:]
    private var limitID: String?
    private var lastProxy = Date.distantPast
    private var lastEvent = Date.distantPast
    private var balanceVersion: [Source: Int] = [:]
    private var googleActive = false
    private var lastBalanceRequest = Date.distantPast
    private var wasStale: Set<Source> = []
    private var gateways: [GatewayProfile] = []

    init(historyFile: URL? = support.appendingPathComponent("History.sqlite3")) {
        history = QuotaHistory(file: historyFile)
        gateways = GatewayCatalog.profiles
        for id in Source.allCases {
            readings[id] = history.restore(id)
        }
    }

    func start() {
        let timer = Timer(timeInterval: 1.5, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.tick() }
        }
        timer.tolerance = 0.15
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
        tick()
    }

    func refresh() {
        next.removeAll()
        tick()
        onChange?()
    }

    func refresh(_ id: Source) {
        if id == .claude { loading.insert(.claude) }
        next[id == .partner ? .gemini : id] = nil
        tick()
        onChange?()
    }

    func isRefreshing(_ id: Source) -> Bool {
        return loading.contains(id == .partner ? .gemini : id)
    }

    private func accept(_ reading: Reading) {
        var snapshot = reading
        snapshot.completedTurns = []
        readings[reading.source] = snapshot
        history.record(reading)
        messages[reading.source] = nil
        if !reading.completedTurns.isEmpty {
            applyConversations(ConversationChanges(finished: reading.completedTurns))
        }
    }

    func forgetClaude() {
        history.clear(.claude)
        readings[.claude] = nil
        activities[.claude] = nil
        messages[.claude] = nil
        if recent?.source == .claude { recent = activities.values.max { $0.time < $1.time } }
        onChange?()
    }

    func changedKey(_ source: Source) {
        history.clear(source)
        balanceVersion[source, default: 0] += 1
        readings[source] = nil
        messages[source] = nil
        next[source] = nil
        onChange?()
        tick()
    }

    func changeGateway(_ source: Source, reading: Reading?) {
        gateways = GatewayCatalog.profiles
        balanceVersion[source, default: 0] += 1
        next[source] = nil
        messages[source] = nil
        readings[source] = nil
        activities[source] = nil
        if recent?.source == source { recent = activities.values.max { $0.time < $1.time } }
        if let reading {
            accept(reading)
            if let activity = reading.gatewayModel { record(activity) }
            next[source] = Date().addingTimeInterval(45)
        } else { history.clear(source) }
        onChange?()
    }

    private func poll(_ profile: GatewayProfile) {
        let id = profile.source
        let version = balanceVersion[id]
        loading.insert(id)
        Task {
            defer { loading.remove(id); onChange?() }
            do {
                let (_, reading) = try await GatewayAPI.check(profile)
                guard balanceVersion[id] == version else { return }
                accept(reading)
                if let activity = reading.gatewayModel { record(activity) }
                let active = reading.gatewayModel.map { Date().timeIntervalSince($0.time) < 120 } ?? false
                next[id] = Date().addingTimeInterval(active ? 10 : 45)
            } catch {
                guard balanceVersion[id] == version else { return }
                messages[id] = GatewayError.describe(error)
                readings[id]?.offline = true
                next[id] = Date().addingTimeInterval(120)
            }
        }
    }

    private func record(_ activity: Activity) {
        if let id = activity.source, activity.time > (activities[id]?.time ?? .distantPast) {
            activities[id] = activity
        }
        if activity.time > (recent?.time ?? .distantPast) { recent = activity }
    }

    private func apply(_ change: LocalUpdate) {
        scanning = false
        let previous = recent
        for model in change.activities { record(model) }
        if let proxy = change.proxy, proxy.time > lastProxy {
            record(proxy)
            lastProxy = proxy.time
            for profile in gateways where profile.providerID != nil {
                let id = profile.source
                if Date().timeIntervalSince(readings[id]?.updated ?? .distantPast) >= 10, messages[id] == nil {
                    next[id] = nil
                }
            }
            // A model ID alone cannot prove a proxy is billing a given account.
            if proxy.model.lowercased().contains("deepseek"), Date().timeIntervalSince(lastBalanceRequest) >= 10 {
                next[.deepseek] = nil
            }
        }
        if let value = change.codex, value.updated > (readings[.codex]?.updated ?? .distantPast) {
            for event in change.previous.sorted(by: { $0.time < $1.time })
                where event.limit == change.limit && event.time < value.updated && Date().timeIntervalSince(event.time) <= 86400 {
                history.record(Reading(source: .codex, meters: event.meters, updated: event.time, note: value.note))
            }
            var fresh = value
            if limitID == change.limit { fresh.models = readings[.codex]?.models ?? [] }
            limitID = change.limit
            lastEvent = fresh.updated
            accept(fresh)
        }
        if change.changedClaude {
            if let reading = change.claude { accept(reading) }
            else {
                readings[.claude] = nil
                messages[.claude] = "当前会话未提供订阅额度"
            }
        }
        let requestedClaude = loading.remove(.claude) != nil
        if change.codex != nil || change.changedClaude || requestedClaude || previous?.model != recent?.model { onChange?() }
    }

    private func fail(_ source: Source, _ error: Error) {
        let message: String
        if let reason = error as? ReadError {
            if case .missing = reason { message = source.setupHint }
            else { message = reason.message }
        } else { message = "连接失败，等待重试" }
        messages[source] = message
        readings[source]?.offline = true
    }

    private func due(_ id: Source, now: Date) -> Bool {
        !loading.contains(id) && (next[id] ?? .distantPast) <= now
    }

    private func tick() {
        let now = Date()
        if !collecting {
            collecting = true
            Task {
                let changes = await conversations.scan(showNames: BubbleMode.current == .title)
                collecting = false
                applyConversations(changes)
            }
        }
        if !scanning {
            scanning = true
            Task { apply(await scanner.scan()) }
        }
        let stale = Set(readings.values.filter(\.stale).map(\.source))
        if stale != wasStale {
            wasStale = stale
            onChange?()
        }
        let front = NSWorkspace.shared.frontmostApplication?.localizedName ?? ""
        let active = front.localizedCaseInsensitiveContains("Antigravity")
        if active && !googleActive { next[.gemini] = nil }
        googleActive = active
        if due(.codex, now: now) {
            loading.insert(.codex)
            let id = limitID
            Task {
                do {
                    let value = try await Task.detached(priority: .utility) { try CodexServer.fetch(limit: id) }.value
                    if lastEvent <= now {
                        accept(value)
                    }
                } catch {
                    if now.timeIntervalSince(lastEvent) > 120 { fail(.codex, error) }
                }
                next[.codex] = Date().addingTimeInterval(120)
                loading.remove(.codex)
                onChange?()
            }
        }
        if due(.gemini, now: now) {
            loading.insert(.gemini)
            Task {
                do {
                    let (list, model) = try await google.load(showNames: BubbleMode.current == .title)
                    for id in [Source.gemini, .partner] {
                        if let value = list.first(where: { $0.source == id }) { accept(value) }
                        else {
                            readings[id] = nil
                            messages[id] = "账户没有提供该组额度"
                        }
                    }
                    if let model { record(model) }
                    let running = model.map { Date().timeIntervalSince($0.time) < 90 } ?? false
                    next[.gemini] = Date().addingTimeInterval(googleActive || running ? 4 : 15)
                    applyConversations(await google.drain())
                } catch {
                    fail(.gemini, error)
                    fail(.partner, error)
                    next[.gemini] = Date().addingTimeInterval(30)
                }
                loading.remove(.gemini)
                onChange?()
            }
        }
        for gateway in gateways where due(gateway.source, now: now) { poll(gateway) }
        for source in [Source.deepseek, .openRouter] where due(source, now: now) {
            loading.insert(source)
            if source == .deepseek { lastBalanceRequest = now }
            let version = balanceVersion[source]
            Task {
                defer { loading.remove(source); onChange?() }
                do {
                    let value = try await BalanceAPI.load(source)
                    guard balanceVersion[source] == version else { return }
                    accept(value)
                    next[source] = Date().addingTimeInterval(60)
                } catch {
                    guard balanceVersion[source] == version else { return }
                    fail(source, error)
                    next[source] = Date().addingTimeInterval(120)
                }
            }
        }
    }
}
