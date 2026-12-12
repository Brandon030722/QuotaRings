import CoreGraphics
import Foundation

@main
struct Checks {
    private static func checkDesktopFocus() {
        let display = CGRect(x: -1440, y: 0, width: 1440, height: 900)
        func window(_ rect: CGRect, pid: Int32 = 2, layer: Int = 0, alpha: Double = 1) -> [String: Any] {
            [kCGWindowBounds as String: rect.dictionaryRepresentation, kCGWindowOwnerPID as String: NSNumber(value: pid),
             kCGWindowLayer as String: layer, kCGWindowAlpha as String: alpha]
        }
        let ignored = [
            window(display, pid: 1), window(display, layer: -1), window(display, layer: 3), window(display, alpha: 0),
            window(CGRect(x: -1425, y: 500, width: 126, height: 115)),
            window(CGRect(x: -10, y: 0, width: 1200, height: 800)),
            window(CGRect(x: 100, y: 0, width: 1200, height: 800))
        ]
        precondition(!DesktopFocus.hasWindow(ignored, on: display, excluding: 1))
        precondition(DesktopFocus.hasWindow(ignored + [window(display)], on: display, excluding: 1))
        precondition(!DesktopFocus.hasWindow([], on: display, excluding: 1))
        let outgoing = [window(display)]
        let finder: Int32 = 3
        precondition(!DesktopFocus.hasWindow(outgoing, on: display, excluding: 1, onlyOwner: finder))
        precondition(DesktopFocus.hasWindow(outgoing + [window(display, pid: finder)], on: display,
                                            excluding: 1, onlyOwner: finder))
        print("PASS · desktop focus, secondary display, Stage Manager thumbnails and floating panels")
    }

    static func main() async throws {
        checkDesktopFocus()
        try UpdateChecks.run()
        try await DesktopChecks.run()
        let fixture: Object = ["primary": ["used_percent": 9, "window_minutes": 10080],
                               "secondary": ["used_percent": 2, "window_minutes": 300]]
        let codex = Reading(source: .codex, meters: Decode.codex(fixture))
        precondition(codex.value == "91%" && codex.meters.count == 2)
        let additional: Object = ["rateLimitsByLimitId": ["codex":fixture, "extra":["limitId":"extra", "primary":["windowDurationMins":300, "usedPercent":82]]]]
        let separate = try Decode.codexResponse(additional, limitID:"extra")
        precondition(separate.value == "18%" && separate.models.count == 2)
        let old = Meter("old",remaining:10,reset:Date.distantPast)!
        precondition(Reading(source:.codex,meters:[old]).stale)
        let event = #"{"timestamp":"2026-12-11T10:01:49.456Z","type":"event_msg","payload":{"type":"token_count","rate_limits":{"limit_id":"codex","primary":{"used_percent":10,"window_minutes":10080}}}}"#
        let updated = LogEvent.decode(Data(event.utf8))
        precondition(updated?.meters.first?.text == "90%")
        let google: Object = ["groups": [["displayName":"Gemini Models", "buckets": [
            ["window":"weekly","remainingFraction":0.20833227], ["window":"5h","remainingFraction":0.9975]
        ]], ["displayName":"Claude and GPT models", "buckets":[["window":"5h","remainingFraction":0]]]]]
        let parsed = try Decode.google(google, models: ["m":"Gemini 4", "s":"Claude Sonnet"])
        precondition(parsed.map(\.value) == ["21%", "0%"] && parsed[1].models == ["Claude Sonnet"])
        let claude: Object = ["model": ["display_name":"Sonnet"],"irrelevant":"discard",
                              "rate_limits":["five_hour":["used_percentage":10.5],"seven_day":["used_percentage":35]]]
        let safe = ClaudeBridge.filtered(claude)
        precondition(safe["irrelevant"] == nil && Decode.claude(safe).0?.value == "65%")
        precondition(Decode.claude(["model":["id":"test"]]).0 == nil)
        let balance = try Decode.money(["is_available":true,"balance_infos":[["currency":"CNY","total_balance":"18.36"]]], source:.deepseek)
        precondition(balance.value == "¥18.36" && balance.fraction == 1)
        let empty = try Decode.money(["is_available":false,"balance_infos":[["currency":"USD","total_balance":"0.00"]]], source:.deepseek)
        precondition(empty.value == "$0.00" && empty.fraction == 0)
        let router = try Decode.money(["data":["total_credits":100.5,"total_usage":25.75]], source:.openRouter)
        precondition(router.value == "$74.75")
        precondition((try? Decode.money([:],source:.deepseek)) == nil)
        precondition(Meter("empty",remaining:nil) == nil && Meter("bad",remaining:101) == nil)
        var history = QuotaHistory()
        let stamp = Date()
        func sample(_ elapsed: TimeInterval, _ pct: Double, note: String = "Shared", offline: Bool = false) -> Reading {
            Reading(source: .codex, meters: [Meter("每周", remaining: pct)!, Meter("5 小时", remaining: 93)!],
                    updated: stamp.addingTimeInterval(elapsed), note: note, offline: offline)
        }
        history.record(sample(-86410, 96))
        history.record(sample(-90, 89))
        history.record(sample(-88, 89))
        history.record(sample(-79, 88))
        history.record(sample(-84, 99))
        history.record(sample(-70, 38, offline: true))
        history.record(sample(-2, 88))
        precondition(history.points(for: .codex, window: "每周").map(\.remaining) == [89, 88, 88])
        precondition(history.points(for: .codex, window: "5 小时").map(\.remaining) == [93, 93])
        precondition(history.points(for: .claude, window: "每周").isEmpty)
        history.record(sample(0, 75, note: "Extra"))
        precondition(history.points(for: .codex, window: "每周").map(\.remaining) == [75])
        precondition(ResetClock.duration(86400 + 62) == "1天 00:01:02")
        precondition(ResetClock.compact(stamp.addingTimeInterval(7200 + 120), now: stamp) == "2时2分")
        precondition(ResetClock.compact(stamp, now: stamp) == "待更新" && ResetClock.compact(nil) == "—")
        try checkArchive(stamp)
        try checkModelArchive()
        try checkGateways()
        print("PASS · history isolation, sampling, 24h expiration, countdown and reset boundaries")
        print("PASS · quota windows, 1% event, model mapping, empty data, status filtering and two balance formats")
        if CommandLine.arguments.contains("--live") {
            let update = await LocalScanner().scan()
            print("Codex event:", update.activities.first?.model ?? "unavailable", update.codex?.value ?? "no recent sample")
            let live = try CodexServer.fetch(limit: update.limit)
            print("Codex account:", live.value ?? "unavailable")
            let (values, activity) = try await Antigravity().load()
            for entry in values {
                print(entry.source.name, entry.models.count, entry.meters.map { "\($0.name) \($0.text)" })
            }
            print("Recent Antigravity model:", activity?.model ?? "unavailable")
        }
        if let index = CommandLine.arguments.firstIndex(of: "--check-gateway"),
           CommandLine.arguments.indices.contains(index + 1) {
            let host = CommandLine.arguments[index + 1]
            guard let provider = SwitchGateway.available().first(where: { $0.base.host == host }) else {
                print("No matching CC Switch configuration")
                exit(1)
            }
            var profile = GatewayProfile()
            profile.address = provider.base.absoluteString
            profile.providerID = provider.id
            do {
                let (resolved, sample) = try await GatewayAPI.check(profile)
                print("Gateway:",resolved.route,sample.meters.map { "\($0.name) \($0.text)" },
                      "daily counts:", sample.daily.count,"models:", sample.models.count)
            } catch {
                print(GatewayError.describe(error))
                exit(1)
            }
        }
    }

    static func checkArchive(_ now: Date) throws {
        // This instant rounds up when converted from Foundation's epoch to Unix seconds.
        let second = Date(timeIntervalSince1970: floor(now.timeIntervalSince1970) - 1)
        let stamp = second.addingTimeInterval(3 * second.timeIntervalSinceReferenceDate.ulp)
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("QuotaRings-" + UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: dir) }
        let file = dir.appendingPathComponent("Archive.sqlite3")
        let id = Source.gateway(UUID().uuidString)
        let first = stamp.addingTimeInterval(-200000)
        func reading(_ value: Double, _ time: Date) -> Reading {
            Reading(source: id, meters: [Meter("Daily", remaining: value)!], updated: time,
                    seriesID: "first", daily: [UsageDay(date: "2026-10-11", tokens: 900, requests: 2)])
        }
        do {
            var history = QuotaHistory(file: file)
            history.record(reading(90, first))
            history.record(reading(77, stamp))
            history.record(reading(77, stamp))
            history.record(Reading(source: .deepseek, balances: [Balance(amount: 855, currency: "CNY", available: true, total: nil)]))
            precondition(!history.storageError)
        }
        var restarted = QuotaHistory(file: file)
        let restored = restarted.restore(id)
        precondition(restored?.value == "77%" && restored?.offline == true)
        precondition(restarted.points(for: id, window: "Daily", hours: 720).map(\.remaining) == [90,77])
        precondition(restarted.days[id]?.count == 1 && restarted.days[id]?.first?.tokens == 900)
        let money = restarted.restore(.deepseek)
        precondition(money?.value == "¥855.00")
        precondition(restarted.points(for: .deepseek, window: "balance.CNY").first?.remaining == 855)
        var changed = reading(22, stamp)
        changed.seriesID = "second"
        restarted.record(changed)
        precondition(restarted.points(for: id, window: "Daily").map(\.remaining) == [22])
        print("PASS · SQLite reopen, old samples, currency, deduplication, daily totals and key isolation")
    }

    static func checkModelArchive() throws {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: dir) }
        let file = dir.appendingPathComponent("history.sqlite3")
        let profile = GatewayProfile()
        let id = profile.source
        let day = "2026-04-08"
        func log(_ id: Int, _ model: String, _ tokens: Int, _ status: Int = 200) -> Object {
            ["id": id, "model": model, "total_tokens": tokens, "status_code": status,
             "timestamp": "2026-04-07T16:01:00Z"]
        }
        func read(_ logs: [Object]) throws -> Reading {
            let obj: Object = ["current_user": ["daily_limit": 1000], "today_used_tokens": 60,
                              "today_requests": 3, "current_date": day, "timezone": "Asia/Shanghai",
                              "recent_logs": logs]
            var sample = try GatewayAPI.decode(obj, profile: profile)
            sample.seriesID = "primary"
            return sample
        }
        do {
            var history = QuotaHistory(file: file)
            var first = try read([log(1, "Example-A", 11), log(1, "Example-A", 11), log(9, "failed", 9, 403)])
            first.usageEvents.append(UsageEvent(fingerprint: "local", day: day, model: "Example-A", tokens: 11, local: true))
            history.record(first)
            history.record(first)
            precondition(history.breakdowns[id]?[day]?.requests == 1)
            history.record(try read([log(1, "Example-A", 10), log(2, "Example-B", 20)]))
            history.record(try read([log(3, "Example-A", 30)]))
            precondition(!history.storageError)
        }
        var reopened = QuotaHistory(file: file)
        _ = reopened.restore(id)
        let result = reopened.breakdowns[id]?[day]
        precondition(result?.rows == [ModelUsage(model: "Example-A", tokens: 40, requests: 2),
                                      ModelUsage(model: "Example-B", tokens: 20, requests: 1)])
        var other = try read([])
        other.seriesID = "secondary"
        reopened.record(other)
        precondition(reopened.breakdowns[id]?.isEmpty == true)
        print("PASS · per-model archive, timezone, rolling logs, duplicates, corrections, source priority and isolation")
    }

    static func checkGateways() throws {
        var p = GatewayProfile()
        p.address = "https://gateway.example/v1"
        let url = try p.endpoint("/api/stats")
        precondition(url.absoluteString == "https://gateway.example/api/stats")
        precondition((try? p.endpoint("//other.example")) == nil)
        precondition((try? GatewayProfile.baseURL("http://gateway.example")) == nil)
        precondition((try? GatewayProfile.baseURL("https://gateway.example/?key=test")) == nil)
        let response: Object = [
            "current_user": ["daily_limit": 1000, "daily_credit_limit": 50],
            "today_used_tokens": 650, "today_credit": 15,
            "current_date": "2026-12-11", "timezone": "Asia/Shanghai",
            "daily_summaries": NSNull(), "gemini_daily_summaries": NSNull()
        ]
        let daily = try GatewayAPI.decode(response, profile: p)
        precondition(daily.meters.map(\.text) == ["35%","70%"] && daily.daily.count == 1)
        precondition(daily.primary?.reset == date("2026-12-11T16:00:00Z"))
        let single = try GatewayAPI.decode(["current_user":["daily_limit":100, "daily_credit_limit":0],"today_used_tokens":101], profile:p)
        precondition(single.meters.count == 1 && single.value == "0%")
        let token = try GatewayAPI.decode(["data":["total_available":15, "total_granted":60]], profile:p)
        precondition(token.value == "25%")
        precondition((try? GatewayAPI.decode(["is_logged_in":false],profile:p)) == nil)
        precondition((try? GatewayAPI.decode(["current_user":["daily_limit":100]],profile:p)) == nil)
        p.mode = .used
        p.valuePath = "data.0.spent"
        p.limitPath = "500"
        let custom = try GatewayAPI.decode(["data":[["spent":"325"]]], profile:p)
        precondition(custom.value == "35%")
        p.mode = .cny
        let wallet = try GatewayAPI.decode(["data":[["spent":"11.25"]]], profile:p)
        precondition(wallet.value == "¥11.25")
        print("PASS · automatic and custom gateway schemas, timezone, missing fields and URL restrictions")
    }
}
