import Foundation

/// A read-only projection of the same priced, deduplicated days used by the desktop inspector.
/// No conversation data, source IDs, gateway settings or raw requests cross the rendering boundary.
enum ReceiptLedger {
    static func data(history: QuotaHistory, readings: [Source: Reading] = [:], now: Date = Date(),
                     profiles: [GatewayProfile] = GatewayCatalog.profiles) throws -> Data {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = .current
        let time = String(format: "%02d:%02d", calendar.component(.hour, from: now), calendar.component(.minute, from: now))
        let local: [Source] = [.codex, .claude, .gemini, .partner, .deepseek, .openRouter]
        let gateways = history.days.keys.filter(\.isGateway).sorted { $0.rawValue < $1.rawValue }
        var storageError = history.storageError
        let activity = (local + gateways).compactMap { source -> (source: Source, today: String, dates: Set<String>)? in
            let dates = history.activeDays(source, storageError: &storageError)
            guard !dates.isEmpty else { return nil }
            let zone = readings[source]?.usageZone.flatMap(TimeZone.init(identifier:)) ?? .current
            return (source, UsageDates.key(now, zone: zone), dates)
        }

        // Offset zero is each source's own billing day. Include sources silent
        // today when bridging prior days, and stop sending dates at the first gap.
        var streak = 0, activeDays = [Source: [String]]()
        let activeCount = activity.reduce(0) { $0 + $1.dates.count }
        while streak < activeCount {
            var used = false
            for (source, today, dates) in activity {
                let date = UsageDates.first(today, streak + 1)
                guard dates.contains(date) else { continue }
                used = true
                if dates.contains(today) { activeDays[source, default: []].append(date) }
            }
            guard used else { break }
            streak += 1
        }

        let sources: [Object] = activity.compactMap { source, today, _ in
            guard let dates = activeDays[source],
                  let day = history.days[source]?.first(where: { $0.date == today }) else { return nil }
            let detail = history.breakdowns[source]?[today] ?? DayBreakdown()
            let name: String
            switch source {
            case .codex: name = "Codex"
            case .claude: name = "Claude Code"
            case .deepseek: name = "DeepSeek"
            case .openRouter: name = "OpenRouter"
            case .gemini, .partner: name = source.name
            case .gateway:
                let profile = profiles.first { $0.source == source }
                let candidate = profile.flatMap { p -> String? in
                    guard p.name != p.id, p.name != p.providerID, p.name != p.address else { return nil }
                    guard let label = safeLabel(p.name),
                          URLComponents(string: p.address)?.host?.caseInsensitiveCompare(label) != .orderedSame
                    else { return nil }
                    return label
                }
                name = candidate ?? String(format: "Gateway %02d", (gateways.firstIndex(of: source) ?? 0) + 1)
            }
            return entry(name: name, gateway: source.isGateway, day: day, detail: detail, activeDays: dates)
        }
        let result: Object = ["date": UsageDates.key(now), "time": time, "streak": streak,
                              "sources": sources, "storageError": storageError]
        return try JSONSerialization.data(withJSONObject: result, options: [.sortedKeys])
    }

    private static func entry(name: String, gateway: Bool, day: UsageDay, detail: DayBreakdown,
                              activeDays: [String]) -> Object {
        let bill = detail.billing(for: day)
        let models: [Object] = detail.rows.enumerated().map { index, row in
            let label = safeLabel(row.model, model: true) ?? String(format: "Model %02d", index + 1)
            let parts: Object? = row.spend.parts.map {
                ["input": $0.input, "output": $0.output, "cached": $0.cached, "written": $0.written]
            }
            return ["name": label, "tokens": row.tokens, "requests": row.requests, "priced": row.spend.priced,
                    "amounts": amounts(row.spend), "parts": parts as Any? ?? NSNull(), "splitCount": row.spend.splitCount]
        }
        return ["name": name, "kind": gateway ? "gateway" : "local", "day": day.date, "activeDays": activeDays,
                "tokens": day.tokens, "requests": day.requests as Any? ?? NSNull(), "partial": bill.partial,
                "basis": bill.daily ? "daily" : "models", "amounts": amounts(bill.amounts),
                "models": models]
    }

    private static func amounts(_ spend: Spend) -> [Object] {
        Money.Origin.allCases.flatMap { origin in
            ["CNY", "USD"].compactMap { currency in
                guard let value = spend.items[origin.rawValue + "|" + currency] else { return nil }
                return amount(Money(value: value, currency: currency, origin: origin))
            }
        }
    }

    private static func amount(_ money: Money) -> Object {
        let origin: String
        switch money.origin {
        case .charged: origin = "charged"
        case .gateway: origin = "gateway"
        case .custom: origin = "custom"
        case .api: origin = "api"
        case .proxy: origin = "proxy"
        }
        return ["origin": origin, "currency": money.currency, "value": money.value]
    }

    // Some gateway names default to a host. For models only keep dots between
    // version digits and strip well-known provider prefixes before validating.
    private static func safeLabel(_ raw: String, model: Bool = false) -> String? {
        guard raw.utf16.count <= 128 else { return nil }
        var label = raw.precomposedStringWithCompatibilityMapping.trimmingCharacters(in: .whitespaces)
        if model {
            label = label.replacingOccurrences(of: #"(?i)^(openai|anthropic|google|deepseek|qwen)/"#,
                                                with: "", options: .regularExpression)
        }
        guard !label.isEmpty, label.count <= (model ? 100 : 40),
              label.range(of: #"[^\p{L}\p{N} _·().+-]"#, options: .regularExpression) == nil,
              label.range(of: model ? #"(?<![0-9])\.|\.(?![0-9])"# : #"\."#, options: .regularExpression) == nil,
              label.range(of: #"(?i)sk[-_]|github_pat|gh[pousr]_|bearer|api[-_ ]?key|localhost|\d{7,}|\d+(\.\d+){3}|[a-z0-9]{24,}|[0-9a-f]{8}-[0-9a-f]{4}-"#,
                          options: .regularExpression) == nil else { return nil }
        return label
    }
}
