import Foundation

// All amounts are kept in their original currency. No inferred FX rates or quota-percent math.
struct Money: Codable, Equatable {
    enum Origin: String, Codable, CaseIterable {
        case charged = "实扣", gateway = "网关折算", custom = "自定估算", api = "API 估算", proxy = "代理估算"
    }
    let value: Double
    let currency: String
    let origin: Origin

    static func formatted(_ amount: Double, _ currency: String) -> String {
        let symbol = currency == "USD" ? "$" : "¥"
        if amount > 0 && amount < 0.0001 { return "<" + symbol + "0.0001" }
        return symbol + String(format: amount < 1 && amount > 0 ? "%.4f" : "%.2f", amount)
    }
    var text: String { origin.rawValue + " " + Self.formatted(value, currency) }

    // Later summary-only responses may omit charges. Prefer the latest equally authoritative correction.
    static func best(_ current: Money?, previous: Money?) -> Money? {
        guard let current else { return previous }
        if previous?.origin == .charged && current.origin != .charged { return previous }
        if previous?.origin == .gateway && current.origin == .proxy { return previous }
        return current
    }

    static func reported(_ row: Object, currency fallback: String? = nil) -> Money? {
        let provided = (row["currency"] ?? row["cost_currency"]) as? String
        let unit = provided?.uppercased() ?? fallback
        for (field, currency, origin): (String, String?, Origin) in [
            ("charged_usd", "USD", .charged), ("charged_cny", "CNY", .charged),
            ("billed_cost_usd", "USD", .charged), ("billed_cost_cny", "CNY", .charged),
            ("charged_amount", unit, .charged), ("billed_cost", unit, .charged),
            ("cost_usd", "USD", .gateway), ("total_cost_usd", "USD", .gateway),
            ("cost_cny", "CNY", .gateway), ("total_cost_cny", "CNY", .gateway),
            ("cost", unit, .gateway), ("total_cost", unit, .gateway)
        ] {
            if let currency, ["USD", "CNY"].contains(currency),
               let v = number(row[field]), v.isFinite, (0...1e12).contains(v) {
                return Money(value: v, currency: currency, origin: origin)
            }
        }
        return nil
    }
}

struct TokenParts: Codable, Equatable {
    var input: Int
    var output: Int
    var cached: Int
    var written: Int

    var total: Int { input + output + cached + written }

    static func count(_ value: Any?) -> Int? {
        guard let n = number(value), (0...1e12).contains(n), n.rounded() == n else { return nil }
        return Int(n)
    }

    // Codex/OpenAI include cache hits in input_tokens. Claude and the local Hub expose
    // independent buckets. Reasoning tokens are already included in output_tokens.
    static func read(_ row: Object, inclusive: Bool = true) -> Self? {
        let details = (row["prompt_tokens_details"] ?? row["input_tokens_details"]) as? Object
        guard let input = count(row["input_tokens"] ?? row["prompt_tokens"] ?? row["inputTokens"]),
              let output = count(row["output_tokens"] ?? row["completion_tokens"] ?? row["outputTokens"]),
              let cached = count(row["cached_input_tokens"] ?? row["cached_tokens"] ?? row["cache_read_input_tokens"]
                   ?? row["cacheReadTokens"] ?? details?["cached_tokens"] ?? 0),
              let written = count(row["cache_write_input_tokens"] ?? row["cache_creation_tokens"]
                   ?? row["cache_creation_input_tokens"] ?? row["cacheWriteTokens"] ?? 0) else { return nil }
        let regular = input - (inclusive ? cached + written : 0)
        guard regular >= 0 else { return nil }
        return Self(input: regular, output: output, cached: cached, written: written)
    }

    static func - (a: Self, b: Self) -> Self {
        Self(input: a.input - b.input, output: a.output - b.output, cached: a.cached - b.cached,
             written: a.written - b.written)
    }

    var valid: Bool { min(input, output, cached, written) >= 0 }
    var key: String { "\(input)/\(output)/\(cached)/\(written)" }
}

struct UsageBill: Equatable, Codable {
    var parts: TokenParts?
    var reported: Money?
    var at: Int?
    var available: UsageBill? { parts == nil && reported == nil ? nil : self }

    static func merged(_ current: UsageBill?, with previous: UsageBill?, sameTokens: Bool) -> UsageBill? {
        guard let previous else { return current }
        return UsageBill(parts: current?.parts ?? (sameTokens ? previous.parts : nil),
                         reported: Money.best(current?.reported, previous: previous.reported),
                         at: current?.at ?? previous.at).available
    }
}

struct ModelRate: Codable, Equatable {
    var currency: String
    var input: Double
    var output: Double
    var cached: Double
    var written: Double
    var threshold = 0
    var inputFactor = 1.0
    var outputFactor = 1.0

    var valid: Bool {
        ["USD", "CNY"].contains(currency) && [input,output,cached,written].allSatisfy { $0.isFinite && (0...1e7).contains($0) }
    }

    func price(_ parts: TokenParts, multiplier: Double = 1) -> Double {
        let long = threshold > 0 && parts.total - parts.output > threshold
        let prompt = Double(parts.input) * input + Double(parts.cached) * cached + Double(parts.written) * written
        return (prompt * (long ? inputFactor : 1) + Double(parts.output) * output * (long ? outputFactor : 1)) * multiplier / 1e6
    }

    static func canonical(_ model: String) -> String {
        var key = model.lowercased().trimmingCharacters(in: .whitespacesAndNewlines)
        for prefix in ["openai/","anthropic/","google/","deepseek/","qwen/"] where key.hasPrefix(prefix) {
            key.removeFirst(prefix.count)
        }
        key = key.replacingOccurrences(of: #"[\s_()]+"#, with: "-", options: .regularExpression)
            .trimmingCharacters(in: CharacterSet(charactersIn: "-"))
        if key.hasPrefix("gemini-") {
            key = key.replacingOccurrences(of: #"-(tiered-)?(high|low|medium|minimal|thinking)$"#, with: "", options: .regularExpression)
        }
        if key.hasPrefix("claude-") {
            key = key.replacingOccurrences(of: ".", with: "-")
                .replacingOccurrences(of: #"-(thinking|[0-9]{8})$"#, with: "", options: .regularExpression)
        }
        return key
    }

    static let catalog: [String: ModelRate] = {
        guard let url = Bundle.main.url(forResource: "ModelRates", withExtension: "tsv"),
              let file = try? String(contentsOf: url, encoding: .utf8) else { return [:] }
        var items = [String: ModelRate]()
        for row in file.split(whereSeparator: \.isNewline) where !row.hasPrefix("#") {
            let fields = row.split(separator: "\t").map(String.init)
            guard [6,9].contains(fields.count) else { continue }
            let prices = fields.dropFirst(2).compactMap(Double.init)
            guard prices.count == fields.count - 2 else { continue }
            var rate = ModelRate(currency: fields[1], input: prices[0], output: prices[1], cached: prices[2], written: prices[3])
            if fields.count == 9 {
                rate.threshold = Int(prices[4]); rate.inputFactor = prices[5]; rate.outputFactor = prices[6]
            }
            if rate.valid { items[fields[0]] = rate }
        }
        return items
    }()
}

struct RateBook {
    var custom: [String: ModelRate] = [:]
    static let defaultsKey = "modelPrices.v1"

    static func load(_ defaults: UserDefaults = .standard) -> Self {
        guard let data = defaults.data(forKey: defaultsKey),
              let rates = try? JSONDecoder().decode([String: ModelRate].self, from: data) else { return Self() }
        return Self(custom: rates.filter { $0.value.valid })
    }

    mutating func set(_ rate: ModelRate?, for model: String, defaults: UserDefaults = .standard) {
        guard rate?.valid != false else { return }
        custom[model.lowercased()] = rate
        if let data = try? JSONEncoder().encode(custom) { defaults.set(data, forKey: Self.defaultsKey) }
    }

    func resolve(_ model: String, tokens: Int, bill: UsageBill?) -> Money? {
        if let charge = bill?.reported, charge.origin != .proxy { return charge }
        let key = ModelRate.canonical(model)
        let override = custom[model.lowercased()]
        guard let rate = override ?? ModelRate.catalog[key] else { return bill?.reported }
        var parts = bill?.parts
        if parts == nil && override != nil && rate.input == rate.output && rate.cached == rate.input && rate.written == rate.input {
            parts = TokenParts(input: tokens, output: 0, cached: 0, written: 0)
        }
        guard let parts, parts.valid else { return bill?.reported }
        var factor = 1.0
        if override == nil && key.hasPrefix("deepseek-"), let stamp = bill?.at {
            let hour = stamp / 3600 % 24, weekday = (stamp / 86400 + 3) % 7
            if weekday < 5 && ((1..<4).contains(hour) || (6..<10).contains(hour)) { factor = 2 }
        }
        return Money(value: rate.price(parts, multiplier: factor), currency: rate.currency,
                     origin: override == nil ? .api : .custom)
    }
}

// Group like amounts only. A partial subtotal is never presented as the day's bill.
struct Spend: Equatable {
    var items: [String: Double] = [:]
    var priced = 0
    var parts: TokenParts?
    var splitCount = 0
    mutating func add(_ charge: Money?, _ tokens: TokenParts? = nil) {
        if let charge {
            items[charge.origin.rawValue + "|" + charge.currency, default: 0] += charge.value
            priced += 1
        }
        if let tokens { mergeParts(tokens, 1) }
    }
    private mutating func mergeParts(_ more: TokenParts, _ count: Int) {
        var p = parts ?? TokenParts(input: 0, output: 0, cached: 0, written: 0)
        p.input += more.input; p.output += more.output; p.cached += more.cached; p.written += more.written
        parts = p; splitCount += count
    }
    mutating func merge(_ value: Spend) {
        for (k,v) in value.items { items[k, default: 0] += v }
        priced += value.priced
        if let p = value.parts { mergeParts(p, value.splitCount) }
    }
    var lines: [String] {
        Money.Origin.allCases.flatMap { origin in
            ["CNY", "USD"].compactMap { currency in
                items[origin.rawValue + "|" + currency].map { origin.rawValue + " " + Money.formatted($0, currency) }
            }
        }
    }
    func label(_ count: Int, partial: Bool = false, compact: Bool = false) -> String {
        let lines = lines
        guard let first = lines.first else { return "暂无法计价" }
        let prefix = partial || priced < count ? "部分 · " : ""
        return prefix + (compact && lines.count > 1 ? "\(first) 等 \(lines.count) 项" : lines.joined(separator: " · "))
    }
}

extension DayBreakdown {
    var spend: Spend { rows.reduce(into: Spend()) { $0.merge($1.spend) } }

    // A day total already includes the itemized rows. Only complete actual charges
    // outrank a daily estimate. A reported daily debit always wins, including zero.
    func billing(for day: UsageDay) -> (amounts: Spend, daily: Bool, partial: Bool) {
        let itemized = spend, count = requests
        let partial = day.loggedOnly || day.tokens != tokens ||
            day.requests.map { $0 != count } == true || count > itemized.priced
        let allCharged = !partial && day.requests != nil && count > 0 &&
            itemized.items.keys.allSatisfy { $0.hasPrefix(Money.Origin.charged.rawValue + "|") }
        guard let reported = day.reported, reported.origin == .charged || !allCharged else {
            return (itemized, false, partial)
        }
        var summary = Spend()
        summary.add(reported)
        return (summary, true, partial)
    }

    static func merge(_ list: [DayBreakdown]) -> DayBreakdown {
        var sums = [String: ModelUsage]()
        for day in list {
            for row in day.rows {
                var total = sums[row.model] ?? ModelUsage(model: row.model, tokens: 0, requests: 0)
                total.tokens += row.tokens
                total.requests += row.requests
                total.spend.merge(row.spend)
                sums[row.model] = total
            }
        }
        return DayBreakdown(rows: sums.values.sorted { $0.tokens == $1.tokens ? $0.model < $1.model : $0.tokens > $1.tokens })
    }
}

enum UsageDates {
    static func key(_ date: Date = Date(), zone: TimeZone = .current) -> String {
        var c = Calendar(identifier: .gregorian)
        c.timeZone = zone
        let p = c.dateComponents([.year, .month, .day], from: date)
        return String(format: "%04d-%02d-%02d", p.year!, p.month!, p.day!)
    }
    static func first(_ today: String, _ range: Int) -> String {
        let p = today.split(separator: "-").compactMap { Int($0) }
        let c = Calendar(identifier: .gregorian)
        guard p.count == 3, let date = c.date(from: DateComponents(year:p[0], month:p[1], day:p[2])),
              let start = c.date(byAdding: .day, value: 1-range, to: date) else { return today }
        return key(start)
    }
}
