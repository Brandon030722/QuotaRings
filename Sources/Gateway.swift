import Foundation
import CryptoKit
import SQLite3

func eventHash(_ id: String) -> String {
    SHA256.hash(data: Data(id.utf8)).prefix(16).map { String(format: "%02x", $0) }.joined()
}

struct GatewayProfile: Codable, Equatable, Identifiable {
    enum Mode: String, Codable, CaseIterable {
        case automatic = "自动识别"
        case percent = "剩余百分比（0–100）"
        case remaining = "剩余量 / 总额度"
        case used = "已用量 / 总额度"
        case cny = "人民币余额"
        case usd = "美元余额"
    }

    var id = UUID().uuidString
    var name = ""
    var address = ""
    var route = ""
    var mode = Mode.automatic
    var valuePath = ""
    var limitPath = ""
    var useAPIKeyHeader = false
    var providerID: String?
    var source: Source { .gateway(id) }

    static func baseURL(_ input: String) throws -> URL {
        let text = input.trimmingCharacters(in: .whitespacesAndNewlines)
        let full = text.contains("://") ? text : "https://" + text
        guard let url = URL(string: full), let host = url.host, !host.isEmpty,
              url.user == nil, url.password == nil, url.query == nil, url.fragment == nil,
              !text.contains("\\"), !text.contains(where: \.isWhitespace),
              url.scheme == "https" || (url.scheme == "http" && ["localhost", "127.0.0.1", "[::1]"].contains(host))
        else { throw GatewayError.address }
        return url.lastPathComponent == "v1" ? url.deletingLastPathComponent() : url
    }

    func endpoint(_ path: String) throws -> URL {
        let root = try Self.baseURL(address)
        guard path.hasPrefix("/"), !path.hasPrefix("//"), !path.contains(".."),
              path.range(of: #"^/[a-zA-Z0-9._~/-]+$"#, options: .regularExpression) != nil else {
            throw GatewayError.route
        }
        return root.appendingPathComponent(String(path.dropFirst()))
    }
}

enum GatewayCatalog {
    private static let key = "gatewayProfiles.v1"
    static var profiles: [GatewayProfile] {
        guard let data = UserDefaults.standard.data(forKey: key) else { return [] }
        return (try? JSONDecoder().decode([GatewayProfile].self, from: data)) ?? []
    }

    static func profile(_ source: Source) -> GatewayProfile? { profiles.first { $0.source == source } }

    static func save(_ profile: GatewayProfile, secret: String?) throws {
        var list = profiles
        if let index = list.firstIndex(where: { $0.id == profile.id }) { list[index] = profile }
        else { list.append(profile) }
        let data = try JSONEncoder().encode(list)
        if profile.providerID == nil, let secret, !secret.isEmpty {
            try Vault.set(secret, for: profile.source)
        }
        UserDefaults.standard.set(data, forKey: key)
    }

    static func remove(_ profile: GatewayProfile) throws {
        let data = try JSONEncoder().encode(profiles.filter { $0.id != profile.id })
        if profile.providerID == nil { try Vault.set(nil, for: profile.source) }
        UserDefaults.standard.set(data, forKey: key)
    }
}

enum GatewayError: Error {
    case address, route, secret, schema, noQuota, login, disabled, notFound, changed
    var message: String {
        switch self {
        case .address: return "请输入 HTTPS 地址，不含密钥、查询参数或账号。回环地址可使用 HTTP。"
        case .route: return "查询路径应以 / 开头，例如 /api/stats"
        case .secret: return "缺少网关密钥，请重新连接。"
        case .schema: return "没有找到有效的额度字段，请检查字段路径和单位。"
        case .noQuota: return "网关返回不限额，无法计算剩余百分比。"
        case .login: return "网关未认可此密钥，可能需要独立的查询凭据。"
        case .disabled: return "网关显示账户已停用。"
        case .notFound: return "未识别额度接口。可填写网关提供的 GET 路径和字段。"
        case .changed: return "CC Switch 地址已变更，请重新选择对应的网关。"
        }
    }

    static func describe(_ error: Error) -> String {
        (error as? GatewayError)?.message ?? (error as? ReadError)?.message ?? "连接失败，请检查地址与网络。"
    }
}

// Only the provider selected by the user can supply a key, and only for its configured API origin.
struct SwitchGateway: Identifiable {
    let id: String
    let base: URL

    static func available() -> [SwitchGateway] {
        lookup(providerID: nil).map(\.0)
    }

    // This fallback is labelled separately. Only read successful proxy calls for this exact provider.
    static func localUsage(provider: String, dates: Set<String>, formatter: DateFormatter) -> [UsageEvent] {
        guard let first = dates.min(), let start = formatter.date(from: first) else { return [] }
        let file = userHome.appendingPathComponent(".cc-switch/cc-switch.db")
        var db: OpaquePointer?
        var stmt: OpaquePointer?
        defer { sqlite3_finalize(stmt); sqlite3_close(db) }
        guard sqlite3_open_v2(file.path, &db, SQLITE_OPEN_READONLY | SQLITE_OPEN_NOMUTEX, nil) == SQLITE_OK else { return [] }
        let base = """
            SELECT request_id, created_at, model, input_tokens + output_tokens, input_tokens, output_tokens
            """
        let conditions = """
             FROM proxy_request_logs
            WHERE provider_id=? AND app_type='codex' AND data_source='proxy' AND created_at>=?
              AND status_code BETWEEN 200 AND 299 AND request_id IS NOT NULL AND model IS NOT NULL
              AND input_tokens>=0 AND output_tokens>=0 ORDER BY created_at, request_id
            """
        let full = base + ",cache_read_tokens,cache_creation_tokens,input_token_semantics,total_cost_usd" + conditions
        if sqlite3_prepare_v2(db, full, -1, &stmt, nil) != SQLITE_OK {
            guard sqlite3_prepare_v2(db, base + conditions, -1, &stmt, nil) == SQLITE_OK else { return [] }
        }
        guard let stmt else { return [] }
        sqlite3_bind_text(stmt, 1, provider, -1, unsafeBitCast(-1, to: sqlite3_destructor_type.self))
        sqlite3_bind_double(stmt, 2, start.timeIntervalSince1970)
        var events = [UsageEvent]()
        while sqlite3_step(stmt) == SQLITE_ROW {
            let day = formatter.string(from: Date(timeIntervalSince1970: sqlite3_column_double(stmt, 1)))
            guard dates.contains(day), let model = modelName(String(cString: sqlite3_column_text(stmt, 2))) else { continue }
            let request = String(cString: sqlite3_column_text(stmt, 0))
            let tokens = Int(sqlite3_column_int64(stmt, 3))
            guard !request.isEmpty, (0...1_000_000_000_000).contains(tokens) else { continue }
            let extended = sqlite3_column_count(stmt) >= 10
            let hits = extended ? sqlite3_column_int64(stmt, 6) : 0
            let writes = extended ? sqlite3_column_int64(stmt, 7) : 0
            let usage: Object = ["input_tokens":sqlite3_column_int64(stmt, 4), "output_tokens":sqlite3_column_int64(stmt, 5),
                                 "cached_tokens": hits, "cache_creation_tokens": writes]
            let parts = TokenParts.read(usage, inclusive: !extended || sqlite3_column_int(stmt, 8) != 2)
            let cost = extended ? sqlite3_column_double(stmt, 9) : 0
            let quote = cost > 0 && cost.isFinite ? Money(value: cost, currency: "USD", origin: .proxy) : nil
            let bill = UsageBill(parts: parts, reported: quote, at: Int(sqlite3_column_int64(stmt, 1)))
            events.append(UsageEvent(fingerprint: eventHash(request), day: day, model: model, tokens: parts?.total ?? tokens, local: true, bill: bill.available))
        }
        return events
    }

    static func key(_ id: String, for base: URL) throws -> String {
        guard let (provider, secret) = lookup(providerID: id).first,
              provider.base.absoluteString.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
                == base.absoluteString.trimmingCharacters(in: CharacterSet(charactersIn: "/")) else { throw GatewayError.changed }
        guard let secret, !secret.isEmpty else { throw GatewayError.secret }
        return secret
    }

    private static func lookup(providerID: String?) -> [(SwitchGateway, String?)] {
        let file = userHome.appendingPathComponent(".cc-switch/cc-switch.db")
        var db: OpaquePointer?
        var stmt: OpaquePointer?
        defer { sqlite3_finalize(stmt); sqlite3_close(db) }
        guard sqlite3_open_v2(file.path, &db, SQLITE_OPEN_READONLY | SQLITE_OPEN_NOMUTEX, nil) == SQLITE_OK else { return [] }
        sqlite3_busy_timeout(db, 150)
        let sql = """
            SELECT id, json_extract(settings_config,'$.config'),
                CASE WHEN id=?1 THEN json_extract(settings_config,'$.auth.OPENAI_API_KEY') END
            FROM providers WHERE app_type='codex' AND json_valid(settings_config)
            AND (?1 IS NULL OR id=?1)
            """
        guard sqlite3_prepare_v2(db, sql, -1, &stmt, nil) == SQLITE_OK else { return [] }
        if let providerID { sqlite3_bind_text(stmt, 1, providerID, -1, unsafeBitCast(-1, to: sqlite3_destructor_type.self)) }
        var result: [(SwitchGateway, String?)] = []
        let pattern = #"(?m)^\s*base_url\s*=\s*["']([^"']+)["']\s*(?:#[^\n]*)?$"#
        guard let regex = try? NSRegularExpression(pattern: pattern) else { return [] }
        while sqlite3_step(stmt) == SQLITE_ROW {
            guard let raw = sqlite3_column_text(stmt, 1) else { continue }
            let config = String(cString: raw)
            let matches = regex.matches(in: config, range: NSRange(config.startIndex..., in: config))
            guard matches.count == 1, let match = matches.first,
                  let range = Range(match.range(at: 1), in: config),
                  let url = try? GatewayProfile.baseURL(String(config[range])) else { continue }
            let id = String(cString: sqlite3_column_text(stmt, 0))
            let secret = sqlite3_column_text(stmt, 2).map { String(cString: $0) }
            result.append((SwitchGateway(id: id, base: url), secret))
        }
        return result
    }
}

enum GatewayAPI {
    static func check(_ profile: GatewayProfile, newKey: String? = nil) async throws -> (GatewayProfile, Reading) {
        let base = try GatewayProfile.baseURL(profile.address)
        let key: String
        if let provider = profile.providerID { key = try SwitchGateway.key(provider, for: base) }
        else if let newKey, !newKey.isEmpty { key = newKey }
        else {
            guard let previous = GatewayCatalog.profile(profile.source), previous.providerID == nil,
                  try GatewayProfile.baseURL(previous.address) == base,
                  let stored = Vault.read(profile.source) else { throw GatewayError.secret }
            key = stored
        }
        guard !key.isEmpty, !key.contains(where: \.isWhitespace) else { throw GatewayError.secret }
        let auto = profile.route.isEmpty && profile.mode == .automatic
        let routes = auto ? ["/api/stats", "/api/usage/token/", "/v1/usage", "/user/balance", "/api/v1/credits"] : [profile.route]
        var failure: Error = GatewayError.notFound
        for path in routes {
            let url = try profile.endpoint(path)
            var request = URLRequest(url: url)
            request.setValue("application/json", forHTTPHeaderField: "Accept")
            if profile.useAPIKeyHeader { request.setValue(key, forHTTPHeaderField: "x-api-key") }
            else { request.setValue("Bearer " + key, forHTTPHeaderField: "Authorization") }
            do {
                let object = try await Client.read(request, in: Client.external)
                var reading = try decode(object, profile: profile)
                // A changed gateway credential starts a separate local history series.
                reading.seriesID = SHA256.hash(data: Data((base.absoluteString + "\n" + key).utf8))
                    .prefix(16).map { String(format: "%02x", $0) }.joined()
                var resolved = profile
                resolved.route = path
                return (resolved, reading)
            } catch ReadError.rejected(let status) where auto && [404, 405].contains(status) {
                continue
            } catch ReadError.invalid where auto { continue }
            catch GatewayError.schema where auto { failure = GatewayError.schema; continue }
            catch GatewayError.login where auto { failure = GatewayError.login; continue }
            catch ReadError.rejected(let status) where auto && [401, 403].contains(status) {
                failure = GatewayError.login
            }
        }
        throw failure
    }

    private static func value(_ object: Object, _ path: String) -> Double? {
        var node: Any = object
        guard !path.isEmpty else { return nil }
        for part in path.split(separator: ".") {
            if let map = node as? Object, let next = map[String(part)] { node = next }
            else if let rows = node as? [Any], let index = Int(part), rows.indices.contains(index) { node = rows[index] }
            else { return nil }
        }
        guard let n = number(node), n.isFinite else { return nil }
        return n
    }

    private static func meter(_ name: String, used: Double, total: Double, reset: Date? = nil) throws -> Meter {
        guard total.isFinite, used.isFinite, total > 0, used >= 0,
              let meter = Meter(name, remaining: max(0, 1 - used / total) * 100, reset: reset, used: used, total: total)
        else { throw GatewayError.schema }
        return meter
    }

    static func decode(_ obj: Object, profile: GatewayProfile) throws -> Reading {
        var result = try quota(obj, profile: profile)
        if obj["recent_logs"] != nil || obj["daily_summaries"] != nil || obj["today_used_tokens"] != nil {
            attachUsage(obj, profile: profile, to: &result)
        }
        return result
    }

    private static func quota(_ obj: Object, profile: GatewayProfile) throws -> Reading {
        let source = profile.source
        func wallet(_ amount: Double, _ unit: String, total: Double? = nil) throws -> Reading {
            guard amount.isFinite else { throw GatewayError.schema }
            let balance = Balance(amount: amount, currency: unit, available: amount > 0, total: total)
            return Reading(source: source, balances: [balance], note: "网关余额")
        }
        if profile.mode != .automatic {
            guard let n = value(obj, profile.valuePath) else { throw GatewayError.schema }
            switch profile.mode {
            case .cny: return try wallet(n, "CNY")
            case .usd: return try wallet(n, "USD")
            case .percent:
                guard let entry = Meter("网关", remaining: n) else { throw GatewayError.schema }
                return Reading(source: source, meters: [entry])
            case .used, .remaining:
                guard let limit = value(obj, profile.limitPath) ?? Double(profile.limitPath), n >= 0 else { throw GatewayError.schema }
                return Reading(source: source, meters: [try meter("网关", used: profile.mode == .used ? n : limit - n, total: limit)])
            case .automatic: break
            }
        }
        if obj["is_logged_in"] as? Bool == false { throw GatewayError.login }
        if let user = obj["current_user"] as? Object, user["daily_limit"] != nil || user["daily_credit_limit"] != nil {
            return try dailyQuota(obj, user: user, profile: profile)
        }
        if obj["balance_infos"] != nil {
            let balance = try Decode.money(obj, source: .deepseek)
            return Reading(source: source, balances: balance.balances, note: "网关余额")
        }
        let data = obj["data"] as? Object ?? obj
        if let credits = value(data, "total_credits"), let spend = value(data, "total_usage"), credits >= 0, spend >= 0 {
            return try wallet(credits - spend, "USD", total: credits)
        }
        if data["unlimited_quota"] as? Bool == true { throw GatewayError.noQuota }
        if let total = value(data, "total_granted"), let remaining = value(data, "total_available"), remaining >= 0 {
            return Reading(source: source, meters: [try meter("密钥", used: total - remaining, total: total)])
        }
        if let used = value(data, "quota.used"), let total = value(data, "quota.limit") {
            return Reading(source: source, meters: [try meter("密钥", used: used, total: total)])
        }
        if let amount = value(data, "balance"), let currency = data["currency"] as? String, ["CNY","USD"].contains(currency) {
            return try wallet(amount, currency)
        }
        throw GatewayError.schema
    }

    private static func dailyQuota(_ obj: Object, user: Object, profile: GatewayProfile) throws -> Reading {
        let source = profile.source
        if user["is_disabled"] as? Bool == true || number(user["is_disabled"]) == 1 { throw GatewayError.disabled }
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd"
        format.isLenient = false
        let zone = (obj["timezone"] as? String).flatMap(TimeZone.init(identifier:))
        format.timeZone = zone ?? TimeZone.current
        var reset: Date?
        if let zone, let today = obj["current_date"] as? String, let day = format.date(from: today) {
            var calendar = Calendar(identifier: .gregorian)
            calendar.timeZone = zone
            reset = calendar.date(byAdding: .day, value: 1, to: day)
        }
        var meters: [Meter] = []
        for (label, cap, spent) in [("每日 Token","daily_limit","today_used_tokens"), ("每日 Credit","daily_credit_limit","today_credit")] {
            guard let total = value(user, cap) else { continue }
            if total == 0 { continue }
            guard let used = value(obj, spent) ?? value(user, spent) else { throw GatewayError.schema }
            meters.append(try meter(label, used: used, total: total, reset: reset))
        }
        guard !meters.isEmpty else { throw GatewayError.noQuota }
        let channels = obj["gemini_enabled"] as? Bool == true ? ["allowed_models", "gemini_allowed_models"] : ["allowed_models"]
        let models = Set(channels.flatMap { (obj[$0] as? [String] ?? []).compactMap(modelName) }).sorted()
        return Reading(source: source, meters: meters, models: models, note: "网关账户共用")
    }

    // Optional usage logs work for a custom balance/percentage endpoint as well as a daily-limit profile.
    private static func attachUsage(_ obj: Object, profile: GatewayProfile, to result: inout Reading) {
        let source = profile.source
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd"
        format.isLenient = false
        let zone = (obj["timezone"] as? String).flatMap(TimeZone.init(identifier:))
        format.timeZone = zone ?? TimeZone.current
        // This gateway schema labels its unqualified "cost" field in yuan. Other
        // gateways must declare their unit explicitly; credit is not a currency.
        let currency = (obj["currency"] ?? obj["cost_currency"]) as? String ??
            (obj["bailian_daily_summaries"] != nil && obj["today_credit"] != nil ? "CNY" : nil)
        var days: [String: UsageDay] = [:]
        for item in obj["daily_summaries"] as? [Object] ?? [] {
            guard let name = item["date"] as? String, name.count == 10, format.date(from: name) != nil,
                  let count = item["total_tokens"] as? Int, count >= 0 else { continue }
            days[name] = UsageDay(date: name, tokens: count, requests: item["request_count"] as? Int,
                                  reported: Money.reported(item, currency: currency))
        }
        if let today = obj["current_date"] as? String, today.count == 10, format.date(from: today) != nil,
           let count = obj["today_used_tokens"] as? Int, count >= 0 {
            let amount = Money.reported(["cost": obj["today_cost"] ?? NSNull()], currency: currency)
            days[today] = UsageDay(date: today, tokens: count, requests: obj["today_requests"] as? Int,
                                   reported: amount).enriched(by: days[today])
        }
        var events = [UsageEvent]()
        let activity = (obj["recent_logs"] as? [Object] ?? []).compactMap { item -> Activity? in
            guard let model = modelName(item["model"]), let stamp = date(item["timestamp"]),
                  let status = item["status_code"] as? Int, (200...299).contains(status) else { return nil }
            let request = (item["id"] as? String) ?? (item["id"] as? Int).map(String.init)
            // HTTP 200 alone says nothing about the conversation. Require a stable terminal turn ID.
            if let turn = item["turn_id"] as? String, !turn.isEmpty,
               item["turn_status"] as? String == "completed", item["is_subagent"] as? Bool != true,
               item["error"] == nil || item["error"] is NSNull {
                let conversation = item["conversation_id"] as? String ?? ""
                let title = BubbleMode.current == .title ? item["conversation_title"] as? String : nil
                result.completedTurns.append(TurnDone(source, model, title, stamp, conversation + "/" + turn))
            }
            let usage = item["usage"] as? Object ?? item
            let parts = TokenParts.read(usage)
            let reported = Money.best(Money.reported(item, currency: currency), previous: Money.reported(usage, currency:currency))
            let rawTotal = item["total_tokens"] ?? usage["total_tokens"]
            let count = rawTotal == nil ? parts?.total : TokenParts.count(rawTotal)
            if let request, !request.isEmpty, let count {
                let bill = UsageBill(parts: parts, reported: reported,
                                     at: Int(stamp.timeIntervalSince1970))
                events.append(UsageEvent(fingerprint: eventHash(request), day: format.string(from: stamp),
                                         model: model, tokens: count, bill: bill.available))
            }
            return Activity(model: model, time: stamp, source: source)
        }.max { $0.time < $1.time }
        if let provider = profile.providerID {
            let missing = Set(days.values.filter { $0.tokens > 0 }.map(\.date)).subtracting(events.map(\.day))
            events += SwitchGateway.localUsage(provider: provider, dates: missing, formatter: format)
        }
        result.daily = days.values.sorted { $0.date < $1.date }
        result.usageEvents = events
        result.gatewayModel = activity
        result.usageZone = zone?.identifier
    }
}
