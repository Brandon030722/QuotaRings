import Foundation

typealias Object = [String: Any]

let userHome = FileManager.default.homeDirectoryForCurrentUser
let support = userHome.appendingPathComponent("Library/Application Support/QuotaRings", isDirectory: true)
let claudeSnapshot = support.appendingPathComponent("claude.json")

enum Source: Hashable, RawRepresentable {
    case codex, gemini, partner, claude, deepseek, openRouter
    case gateway(String)

    private static let builtins: [Source] = [.codex, .gemini, .partner, .claude, .deepseek, .openRouter]
    static var allCases: [Source] { builtins + GatewayCatalog.profiles.map(\.source) }

    var rawValue: String {
        switch self {
        case .codex: return "codex"
        case .gemini: return "gemini"
        case .partner: return "partner"
        case .claude: return "claude"
        case .deepseek: return "deepseek"
        case .openRouter: return "openRouter"
        case .gateway(let id): return "gateway." + id
        }
    }

    init?(rawValue: String) {
        guard let match = Self.allCases.first(where: { $0.rawValue == rawValue }) else { return nil }
        self = match
    }

    var isGateway: Bool {
        if case .gateway = self { return true }
        return false
    }

    var name: String {
        switch self {
        case .codex: return "ChatGPT · Codex"
        case .gemini: return "Antigravity · Gemini"
        case .partner: return "Antigravity · Claude / GPT"
        case .claude: return "Claude Code · 订阅"
        case .deepseek: return "DeepSeek · API 余额"
        case .openRouter: return "OpenRouter · API 余额"
        case .gateway: return GatewayCatalog.profile(self)?.name ?? "自定义网关"
        }
    }

    var setupHint: String {
        switch self {
        case .codex: return "请在 Codex 中登录 ChatGPT"
        case .gemini, .partner: return "请打开 Antigravity 并登录"
        case .claude: return "可在菜单中连接 Claude Code 状态栏"
        case .deepseek, .openRouter: return "在菜单中添加 API 密钥"
        case .gateway: return "请检查网关地址和密钥"
        }
    }
}

struct Meter: Equatable, Codable {
    let name: String
    let percent: Double
    let reset: Date?
    let used: Double?
    let total: Double?
    var expired: Bool { reset.map { $0 <= Date() } ?? false }

    init?(_ name: String, remaining: Double?, reset: Date? = nil, used: Double? = nil, total: Double? = nil) {
        guard let value = remaining, value.isFinite, (0...100).contains(value) else { return nil }
        self.name = name
        self.percent = value
        self.reset = reset
        self.used = used
        self.total = total
    }

    var text: String {
        if percent > 0 && percent < 1 { return "<1%" }
        if percent > 99 && percent < 100 { return ">99%" }
        return "\(Int(percent.rounded()))%"
    }
}

struct Activity: Equatable {
    let model: String
    let time: Date
    let source: Source?
}

struct Balance: Equatable, Codable {
    let amount: Double
    let currency: String
    let available: Bool
    let total: Double?

    var symbol: String { currency == "USD" ? "$" : (currency == "CNY" ? "¥" : "") }
    var text: String { symbol + String(format: "%.2f", amount) }
    var compact: String {
        if text.count <= 7 { return text }
        if abs(amount) < 10_000 { return symbol + String(format: "%.0f", amount) }
        return symbol + String(format: "%.1fk", amount / 1000)
    }
}

struct Reading: Equatable {
    let source: Source
    var meters: [Meter] = []
    var models: [String] = []
    var balances: [Balance] = []
    var updated = Date()
    var note: String?
    var offline = false
    var seriesID: String?
    var daily: [UsageDay] = []
    var gatewayModel: Activity?
    var usageEvents: [UsageEvent] = []
    var usageZone: String?
    var completedTurns: [TurnDone] = []

    var metric: String? { primary?.name ?? balances.first.map { "balance." + $0.currency } }

    var primary: Meter? { meters.min { $0.percent < $1.percent } }
    var stale: Bool {
        if offline || meters.contains(where: \.expired) { return true }
        return Date().timeIntervalSince(updated) > (source == .claude ? 900 : 300)
    }
    var value: String? { balances.first?.compact ?? primary?.text }

    var fraction: Double? {
        if let money = balances.first {
            guard money.available && money.amount > 0 else { return 0 }
            // DeepSeek returns a balance without a credit limit. A full ring indicates availability.
            guard let total = money.total, total > 0 else { return 1 }
            return min(1, money.amount / total)
        }
        return primary.map { $0.percent / 100 }
    }
}

func json(_ data: Data) -> Object? {
    (try? JSONSerialization.jsonObject(with: data)) as? Object
}

func number(_ value: Any?) -> Double? {
    if let n = value as? NSNumber, CFGetTypeID(n) != CFBooleanGetTypeID() { return n.doubleValue }
    if let s = value as? String { return Double(s) }
    return nil
}

func date(_ value: Any?) -> Date? {
    if let n = number(value), n > 0 { return Date(timeIntervalSince1970: n) }
    guard let s = value as? String else { return nil }
    let formatter = ISO8601DateFormatter()
    if s.contains(".") { formatter.formatOptions.insert(.withFractionalSeconds) }
    return formatter.date(from: s)
}

func modelName(_ value: Any?) -> String? {
    guard let s = value as? String, !s.isEmpty, s.count < 120,
          s.rangeOfCharacter(from: .controlCharacters) == nil else { return nil }
    if s.hasPrefix("sk-") || s.hasPrefix("Bearer ") { return nil }
    return s
}

enum ReadError: Error {
    case missing, invalid, timeout, rejected(Int), occupied
    var message: String {
        switch self {
        case .missing: return "未连接"
        case .invalid: return "服务没有返回有效额度"
        case .timeout: return "读取超时"
        case .rejected(let status):
            switch status {
            case 401, 403: return "授权失效，请检查登录或密钥"
            case 429: return "请求过于频繁，稍后重试"
            default: return "服务返回 HTTP \(status)"
            }
        case .occupied: return "已有其他状态栏命令，已保留原配置"
        }
    }
}

enum Decode {
    static func codex(_ limits: Object, prefix: String = "") -> [Meter] {
        ["primary", "secondary"].compactMap { key -> Meter? in
            guard let entry = limits[key] as? Object,
                  let used = number(entry["usedPercent"] ?? entry["used_percent"]) else { return nil }
            let minutes = Int(number(entry["windowDurationMins"] ?? entry["window_minutes"]) ?? 0)
            let label: String
            switch minutes {
            case 10080: label = "每周"
            case 1440: label = "每天"
            case 0: label = key == "primary" ? "主要额度" : "次要额度"
            case let n where n % 60 == 0: label = "\(n / 60) 小时"
            default: label = "\(minutes) 分钟"
            }
            return Meter(prefix + label, remaining: 100 - used, reset: date(entry["resetsAt"] ?? entry["resets_at"]))
        }
    }

    static func codexResponse(_ result: Object, limitID: String? = nil) throws -> Reading {
        let all = result["rateLimitsByLimitId"] as? [String: Object] ?? [:]
        let selected = limitID.flatMap { all[$0] } ?? all["codex"] ?? result["rateLimits"] as? Object
        guard let selected else { throw ReadError.invalid }
        let meters = codex(selected)
        guard !meters.isEmpty else { throw ReadError.invalid }
        let id = selected["limitId"] as? String ?? "codex"
        let others = all.keys.sorted().filter { $0 != id }.flatMap { key in
            codex(all[key] ?? [:]).map { "\(key) · \($0.name) 剩余 \($0.text)" }
        }
        return Reading(source: .codex, meters: meters, models: others,
                       note: id == "codex" ? "Codex 共享额度" : "额度组 · \(id)")
    }

    static func googleSource(_ name: String) -> Source? {
        let key = name.lowercased()
        if key.contains("gemini") || key.contains("orchestrator") { return .gemini }
        if key.contains("claude") || key.contains("gpt") || key.hasPrefix("3p-") { return .partner }
        return nil
    }

    static func google(_ response: Object, models: [String: String]) throws -> [Reading] {
        guard let groups = response["groups"] as? [Object] else { throw ReadError.invalid }
        var values = [Reading]()
        for group in groups {
            guard let items = group["buckets"] as? [Object],
                  let source = googleSource(group["displayName"] as? String ?? "")
                    ?? googleSource(items.first?["bucketId"] as? String ?? "") else { continue }
            let meters = items.compactMap { item -> Meter? in
                let window = item["window"] as? String ?? ""
                let name = ["weekly": "每周", "5h": "5 小时", "daily": "每天"][window] ?? window
                // Protobuf JSON can omit a scalar with its default value (zero).
                let share = number(item["remainingFraction"]) ?? (item["resetTime"] != nil && item["remainingFraction"] == nil ? 0 : nil)
                return Meter(name, remaining: share.map { $0 * 100 }, reset: date(item["resetTime"]))
            }
            if !meters.isEmpty {
                let names = Set(models.values.filter { googleSource($0) == source }).sorted()
                values.append(Reading(source: source, meters: meters, models: names, note: "组内模型共享额度"))
            }
        }
        guard !values.isEmpty else { throw ReadError.invalid }
        return values
    }

    static func claude(_ data: Object, timestamp: Date = Date()) -> (Reading?, Activity?) {
        let obj = data["model"] as? Object
        let model = modelName(obj?["display_name"]) ?? modelName(obj?["id"])
        let activity = model.map { Activity(model: $0, time: timestamp, source: .claude) }
        let limits = data["rate_limits"] as? Object ?? [:]
        let meters = [("five_hour", "5 小时"), ("seven_day", "每周")].compactMap { key, label -> Meter? in
            guard let entry = limits[key] as? Object, let used = number(entry["used_percentage"]) else { return nil }
            return Meter(label, remaining: 100 - used, reset: date(entry["resets_at"]))
        }
        let reading = meters.isEmpty ? nil : Reading(source: .claude, meters: meters, updated: timestamp, note: "Claude Code 状态栏")
        return (reading, activity)
    }

    static func money(_ obj: Object, source: Source) throws -> Reading {
        if source == .openRouter, let data = obj["data"] as? Object,
           let total = number(data["total_credits"]), let used = number(data["total_usage"]),
           total.isFinite, used.isFinite, total >= 0, used >= 0 {
            let balance = Balance(amount: total - used, currency: "USD", available: total > used, total: total)
            return Reading(source: source, balances: [balance], note: "余额占累计充值比例")
        }
        guard source == .deepseek, let rows = obj["balance_infos"] as? [Object],
              let usable = obj["is_available"] as? Bool else { throw ReadError.invalid }
        let balances = rows.compactMap { row -> Balance? in
            guard let amount = number(row["total_balance"]), amount.isFinite,
                  let currency = row["currency"] as? String, ["CNY", "USD"].contains(currency) else { return nil }
            return Balance(amount: amount, currency: currency, available: usable, total: nil)
        }.sorted { $0.amount > 0 && $1.amount <= 0 }
        guard !balances.isEmpty else { throw ReadError.invalid }
        return Reading(source: source, balances: balances, note: usable ? "API 可用 · 绿环表示可用" : "API 余额不足")
    }
}
