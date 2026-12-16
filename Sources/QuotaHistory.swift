import Foundation

struct QuotaPoint: Equatable {
    let time: Date
    let remaining: Double
}

struct UsageDay: Equatable {
    let date: String
    let tokens: Int
    let requests: Int?
    var reported: Money?
    var loggedOnly = false
    var active: Bool { tokens > 0 || (requests ?? 0) > 0 || (reported?.value ?? 0) > 0 }

    func enriched(by old: UsageDay?) -> Self {
        guard let old, old.date == date, old.tokens == tokens, old.requests == requests else { return self }
        var copy = self
        copy.reported = Money.best(reported, previous: old.reported)
        return copy
    }
}

struct UsageEvent: Equatable {
    let fingerprint: String
    let day: String
    let model: String
    let tokens: Int
    var local = false
    var bill: UsageBill?
}

struct ModelUsage: Equatable {
    let model: String
    var tokens: Int
    var requests: Int
    var spend = Spend()
}

struct DayBreakdown: Equatable {
    var rows: [ModelUsage] = []
    var local = false
    var sessions = false
    var tokens: Int { rows.reduce(0) { $0 + $1.tokens } }
    var requests: Int { rows.reduce(0) { $0 + $1.requests } }

    func status(for day: UsageDay) -> String {
        if day.loggedOnly { return "仅有已记录请求 · 网关未提供全天汇总" }
        if rows.isEmpty {
            return day.requests == 0 && day.tokens == 0 ? "当日没有调用" : "网关仅提供了当天的汇总"
        }
        if sessions { return "本机会话记录 · 按模型请求统计" }
        if local { return "仅本机代理记录 · 输入和输出合计" }
        if day.requests == requests && day.tokens == tokens { return "明细与当日总量一致" }
        if let total = day.requests, total > requests {
            return "明细覆盖 \(requests.formatted()) / \(total.formatted()) 次调用"
        }
        return "已记录 \(tokens.formatted()) Token · 与汇总待核对"
    }
}

// Disk is append-only for samples. Only the chart's 30-day working set is kept in memory.
struct QuotaHistory {
    private var samples: [Source: [String: [QuotaPoint]]] = [:]
    private var groups: [Source: String] = [:]
    // Compare timestamps in the same epoch as SQLite, including after a restart.
    private var latestTimes: [Source: TimeInterval] = [:]
    private(set) var days: [Source: [UsageDay]] = [:]
    private(set) var breakdowns: [Source: [String: DayBreakdown]] = [:]
    private var lastEvents: [Source: [UsageEvent]] = [:]
    private(set) var storageError = false
    private var store: HistoryStore?
    private(set) var rates = RateBook.load()
    private static let sessionSeries = "desktop-sessions-v1"
    private static let horizon: TimeInterval = 30 * 86400

    init(file: URL? = nil) {
        guard let file else { return }
        do {
            store = try HistoryStore(file: file)
            for id in [Source.codex, .claude, .gemini, .partner] { try loadUsage(id) }
        }
        catch { storageError = true }
    }

    private mutating func activate(_ id: Source, group: String) {
        if groups[id] == group { return }
        groups[id] = group
        samples[id] = [:]
        if id.isGateway { days[id] = []; breakdowns[id] = [:] }
        lastEvents[id] = nil
        latestTimes[id] = nil
        do {
            samples[id] = try store?.series(id, group, since: Date().addingTimeInterval(-Self.horizon)) ?? [:]
            if id.isGateway { try loadUsage(id) }
        } catch { storageError = true }
    }

    mutating func restore(_ id: Source) -> Reading? {
        do {
            guard let (series, reading) = try store?.latest(id) else { return nil }
            activate(id, group: series)
            latestTimes[id] = reading.updated.timeIntervalSince1970
            return reading
        } catch {
            storageError = true
            return nil
        }
    }

    mutating func record(_ reading: Reading) {
        guard !reading.offline, !reading.meters.isEmpty || !reading.balances.isEmpty || !reading.daily.isEmpty else { return }
        let id = reading.source
        let stamp = reading.updated.timeIntervalSince1970
        guard stamp >= (latestTimes[id] ?? -.infinity) else { return }
        let group = reading.seriesID ?? (id == .codex ? reading.note ?? "codex" : id.rawValue)
        activate(id, group: group)
        latestTimes[id] = stamp
        var values = [String: Double]()
        for meter in reading.meters where !meter.expired {
            values[meter.name] = meter.percent
        }
        for balance in reading.balances { values["balance." + balance.currency] = balance.amount }
        for (name, value) in values {
            let previous = samples[id]?[name]?.last
            if let previous {
                let elapsed = stamp - previous.time.timeIntervalSince1970
                if elapsed <= 0 || (elapsed < 60 && previous.remaining == value) {
                    values[name] = nil
                    continue
                }
            }
            let point = QuotaPoint(time: reading.updated, remaining: value)
            samples[id, default: [:]][name, default: []].append(point)
            let limit = reading.updated.addingTimeInterval(-Self.horizon)
            if let first = samples[id]?[name]?.first, first.time < limit {
                samples[id]?[name]?.removeAll { $0.time < limit }
            }
        }
        let prior = days[id] ?? []
        let changes = reading.daily.map { day in day.enriched(by: prior.first { $0.date == day.date }) }.filter { !prior.contains($0) }
        if !changes.isEmpty {
            var merged = Dictionary(uniqueKeysWithValues: (days[id] ?? []).map { ($0.date, $0) })
            for day in changes { merged[day.date] = day }
            days[id] = Array(merged.values.sorted { $0.date < $1.date }.suffix(30))
        }
        let events = reading.usageEvents
        let newEvents = !events.isEmpty && events != lastEvents[id]
        guard !values.isEmpty || !changes.isEmpty || newEvents else { return }
        do {
            try store?.save(reading, series: group, values: values, days: changes, events: newEvents ? events : [])
            if newEvents || !changes.isEmpty {
                try loadUsage(id)
                lastEvents[id] = events
            }
        }
        catch { storageError = true }
    }

    private mutating func loadUsage(_ id: Source) throws {
        guard let store else { return }
        let series = id.isGateway ? groups[id] : Self.sessionSeries
        guard let series else { return }
        let result = try store.breakdowns(id, series, rates: rates)
        breakdowns[id] = result
        if id.isGateway {
            var daysByDate = Dictionary(uniqueKeysWithValues: try store.days(id, series).map { ($0.date,$0) })
            for (date, detail) in result where daysByDate[date] == nil {
                daysByDate[date] = UsageDay(date: date, tokens: detail.tokens, requests: detail.requests, loggedOnly: true)
            }
            days[id] = Array(daysByDate.values.sorted { $0.date < $1.date }.suffix(30))
        }
        else {
            days[id] = result.keys.sorted().compactMap { date in
                guard let detail = result[date] else { return nil }
                return UsageDay(date: date, tokens: detail.tokens, requests: detail.requests)
            }
        }
    }

    // Keep the inspector's 30-day cache small. A receipt only needs date keys
    // from older records, and only for the currently selected account series.
    func activeDays(_ source: Source, storageError: inout Bool) -> Set<String> {
        guard let days = days[source], let first = days.first else { return [] }
        var dates = Set(days.filter { $0.active || (breakdowns[source]?[$0.date]?.requests ?? 0) > 0 }.map(\.date))
        let series = source.isGateway ? groups[source] : Self.sessionSeries
        if days.count >= 30, let store, let series {
            do { dates.formUnion(try store.activeDays(source, series, before: first.date)) }
            catch { storageError = true }
        }
        return dates
    }

    mutating func recordSessions(_ groups: [Source: [UsageEvent]]) {
        for (id, events) in groups where !id.isGateway && !events.isEmpty {
            do {
                if try store?.saveSessions(id, series: Self.sessionSeries, events: events) == true {
                    try loadUsage(id)
                }
            } catch { storageError = true }
        }
    }

    mutating func setRate(_ rate: ModelRate?, model: String, defaults: UserDefaults = .standard) {
        rates.set(rate, for: model, defaults: defaults)
        for id in Array(breakdowns.keys) {
            do { try loadUsage(id) } catch { storageError = true }
        }
    }

    func points(for source: Source, window: String, now: Date = Date(), hours: Int = 24) -> [QuotaPoint] {
        let cutoff = now.addingTimeInterval(-Double(hours) * 3600)
        guard let line = samples[source]?[window], let first = line.first, let last = line.last else { return [] }
        if first.time >= cutoff && last.time <= now { return line }
        return line.filter { $0.time >= cutoff && $0.time <= now }
    }

    mutating func clear(_ source: Source) {
        samples[source] = nil
        groups[source] = nil
        days[source] = nil
        breakdowns[source] = nil
        lastEvents[source] = nil
        latestTimes[source] = nil
        do { try store?.forgetSnapshot(source) } catch { storageError = true }
    }
}

enum ResetClock {
    static func duration(_ seconds: Int) -> String {
        let remaining = max(seconds, 0)
        let hours = remaining / 3600
        let prefix = hours >= 24 ? "\(hours / 24)天 " : ""
        return prefix + String(format: "%02d:%02d:%02d", hours % 24, remaining / 60 % 60, remaining % 60)
    }

    static func compact(_ reset: Date?, now: Date = Date()) -> String {
        guard let reset else { return "—" }
        let seconds = Int(ceil(reset.timeIntervalSince(now)))
        if seconds <= 0 { return "待更新" }
        if seconds >= 86400 { return "\(seconds / 86400)天\(seconds / 3600 % 24)时" }
        if seconds >= 3600 { return "\(seconds / 3600)时\(seconds / 60 % 60)分" }
        if seconds >= 60 { return "\(seconds / 60)分\(seconds % 60)秒" }
        return "\(seconds)秒"
    }
}
