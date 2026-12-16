import Foundation
import CoreGraphics
import SQLite3

enum DesktopChecks {
    static func run() async throws {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }
        try prices()
        try receipts(root.appendingPathComponent("receipt.sqlite"))
        try streaks(root.appendingPathComponent("streak.sqlite"))
        try gateway(root.appendingPathComponent("legacy.sqlite"))
        try await sessions(root)
        hub()
        geometry()
        edges()
        widgets()
        iconLayout()
        print("PASS · desktop cost precedence and rate overrides, schema upgrade, JSONL, Hub, privacy and bubble placement")
    }

    private static func iconLayout() {
        let left = CGRect(x: -1200, y: -400, width: 1200, height: 1500)
        let primary = CGRect(x: 0, y: 0, width: 1440, height: 900)
        let points = ["a":CGPoint(x: -65, y: 50), "b":CGPoint(x: -65, y: 162), "c":CGPoint(x: 500, y: 300)]
        let obstacle = CGRect(x: -344, y: 25, width: 344, height: 164)
        let widget = CGRect(x: -410, y: 215, width: 400, height: 190)
        for right in [false, true] {
            let icons = IconLayout(points: points, size: 64, right: right)
            let goals = icons.destinations(home: points, obstacles: [obstacle], areas: [left, primary], reserved: [widget])
            precondition(goals["c"] == points["c"])
            for key in ["a","b"] {
                let box = icons.box(goals[key]!)
                precondition(left.contains(box) && !widget.intersects(box) && !obstacle.intersects(box))
            }
            precondition(!icons.box(goals["a"]!).intersects(icons.box(goals["b"]!)))
            precondition(icons.destinations(home: points, obstacles: [], areas: [left,primary]) == points)
            precondition(icons.destinations(home: points, obstacles: [left], areas: [left,primary]) == points)
        }
        let row = ["upper": CGPoint(x: 1330, y: 496), "lower": CGPoint(x: 1330, y: 384)]
        let layout = IconLayout(points: row, size: 64, right: false)
        let card = CGRect(x: 1050, y: 324, width: 344, height: 164)
        let away = layout.destinations(home: row, obstacles: [card], areas: [primary])
        precondition(away["upper"]!.y > row["upper"]!.y && away["lower"]!.y < row["lower"]!.y)
        print("PASS · desktop icons, non-overlap, restoration, crowded display and secondary display")
    }

    private static func widgets() {
        let screen = CGRect(x: 0, y: 0, width: 1440, height: 900)
        let other = CGRect(x: -1200, y: -1100, width: 1200, height: 2000)
        let layer = Int(CGWindowLevelForKey(.desktopIconWindow)) + 2
        func row(_ rect: CGRect, _ pid: pid_t = 42, level: Int? = nil, alpha: Double = 1, visible: Bool = true) -> [String: Any] {
            [kCGWindowBounds as String: rect.dictionaryRepresentation, kCGWindowOwnerPID as String: pid,
             kCGWindowLayer as String: level ?? layer, kCGWindowAlpha as String: alpha, kCGWindowIsOnscreen as String: visible]
        }
        let cell = CGRect(x: 8, y: 161, width: 360, height: 180)
        let rows = [row(cell), row(cell.offsetBy(dx: -540, dy: 900)), row(cell, 7), row(cell, level: 21),
                    row(cell, alpha: 0), row(cell, visible: false), row(screen), row(.zero), [:]]
        let live = WidgetAvoidance.extract(rows, hosts: [42], primaryTop: 900, screens: [screen, other])
        precondition(live.frames == [cell.offsetBy(dx: 0, dy: 398), cell.offsetBy(dx: -540, dy: -502)])
        let column = CGRect(x: 10, y: 260, width: 100, height: 404)
        let corrected = live.nearest(column, in: screen, pinned: .left)!
        precondition(corrected.maxY == 551 && corrected.minX == 10 && !live.blocked(corrected))
        precondition(live.nearest(corrected, in: screen) == corrected)
        precondition(WidgetAvoidance().nearest(column, in: screen) == column)
        precondition(WidgetAvoidance([screen]).nearest(column, in: screen) == nil)
        let barrier = CGRect(x: 400, y: 350, width: 180, height: 180)
        let field = WidgetAvoidance([barrier])
        let row = CGRect(x: 405, y: 456, width: 164, height: 164)
        let slot = field.landing(row.offsetBy(dx: 20, dy: 0), in: screen, previous: nil)!
        precondition(slot.minX == 408 && slot.minY == 538)
        let center = CGRect(x: 408, y: 358, width: 164, height: 164)
        precondition(field.landing(center.offsetBy(dx: 0, dy: -3), in: screen, previous: slot) == slot)
        precondition(field.landing(center.offsetBy(dx: 0, dy: -13), in: screen, previous: slot)!.maxY == 342)
        let box = CGRect(x: 50, y: 368, width: 100, height: 80)
        let stop = field.slide(from: box, toward: box.offsetBy(dx: 950, dy: 0))
        precondition(stop.maxX == 392 && stop.midY == box.midY)
        precondition(field.slide(from: stop, toward: box) == box)
        let glide = field.slide(from: box, toward: box.offsetBy(dx: 950, dy: 65))
        precondition(glide.maxX == 392 && glide.minY == 433)
        precondition(field.slide(from: box.offsetBy(dx: 950, dy: 0), toward: box).minX == 588)
        let above = box.offsetBy(dx: 370, dy: 270), below = above.offsetBy(dx: 0, dy: -570)
        precondition(field.slide(from: above, toward: below).minY == 538)
        precondition(field.slide(from: below, toward: above).maxY == 342)
        let aligned = field.aligned(CGRect(x: 403, y: 538, width: 164, height: 164), in: screen)
        precondition(aligned.minX == 408 && !field.blocked(aligned))
        let cursor = CGPoint(x: barrier.midX, y: barrier.midY)
        let right = CGRect(x: 588, y: 358, width: 164, height: 164)
        let left = right.offsetBy(dx: -360, dy: 0)
        let up = right.offsetBy(dx: -180, dy: 180)
        let down = right.offsetBy(dx: -180, dy: -180)
        for (edge, rest) in [(SnapEdge.left, right), (.right, left), (.bottom, up), (.top, down)] {
            var last: WidgetAvoidance.Contact?
            for distance in stride(from: 43, through: 0, by: -1) {
                let frame = edge.shift(rest, by: CGFloat(distance))
                let join = field.contact(frame, in: screen, cursor: cursor, previous: last)!
                precondition(join.edge == edge && join.gap == CGFloat(distance))
                precondition(join.latched == (distance <= 12))
                precondition(join.strength > (last?.strength ?? 0) && join.strength <= 1)
                precondition(join.bridge.intersection(barrier.insetBy(dx: 8, dy: 8)).isEmpty)
                precondition(!join.bridge.intersection(frame).isEmpty && screen.contains(join.bridge))
                let attracted = join.pulled(frame, settling: false)
                precondition(!field.blocked(attracted) && !field.blocked(join.pulled(frame, settling: true)))
                precondition(join.pulled(frame, settling: true) == (join.latched ? rest : frame))
                last = join
            }
            precondition(field.contact(edge.shift(rest, by: 20), in: screen, cursor: cursor, previous: last)!.latched)
            precondition(!field.contact(edge.shift(rest, by: 22), in: screen, cursor: cursor, previous: last)!.latched)
            precondition(field.contact(edge.shift(rest, by: 44), in: screen, cursor: cursor) == nil)
            precondition(field.contact(edge.shift(rest, by: -1), in: screen, cursor: cursor) == nil)
        }
        let a = field.contact(right, in: screen, cursor: CGPoint(x: 600, y: 380))!
        let b = field.contact(right, in: screen, cursor: CGPoint(x: 600, y: 500))!
        precondition(a.bridge.midY < b.bridge.midY && a.bridge.minY > barrier.minY && b.bridge.maxY < barrier.maxY)
        precondition(field.contact(right.offsetBy(dx: 0, dy: 145), in: screen, cursor: cursor) == nil)
        precondition(field.contact(right, in: other, cursor: cursor) == nil)
        let pair = WidgetAvoidance([barrier, barrier.offsetBy(dx: 0, dy: 180)])
        let tall = CGRect(x: 588, y: 330, width: 100, height: 404)
        let upper = pair.contact(tall, in: screen, cursor: CGPoint(x: 600, y: 640), previous: a)!
        precondition(upper.widget.minY == 530 && upper.bridge.intersection(barrier).isEmpty)
        print("PASS · liquid widget contact on four faces, reach, release, cursor tracking, multiple cells and no overlap")
        let wall = WidgetAvoidance([CGRect(x: 0, y: 0, width: 150, height: 900)])
        precondition(wall.nearest(column, in: screen, pinned: .left) == nil)
        precondition(wall.nearest(column, in: screen)?.minX == 158)
        // Compare the placement solver to exhaustive search in a small crowded grid.
        let grid = CGRect(x: -15, y: -40, width: 76, height: 67)
        let crowded = WidgetAvoidance([CGRect(x: 0, y: -18, width: 12, height: 19),
                                       CGRect(x: 22, y: -31, width: 12, height: 20),
                                       CGRect(x: 30, y: 16, width: 12, height: 10)])
        var vacant: [CGRect] = []
        for x in -15...48 {
            for y in -40...15 {
                let spot = CGRect(x: x, y: y, width: 13, height: 12)
                if !crowded.blocked(spot) { vacant.append(spot) }
            }
        }
        for x in stride(from: -15, through: 48, by: 3) {
            for y in stride(from: -40, through: 15, by: 3) {
                let target = CGRect(x: x, y: y, width: 13, height: 12)
                let actual = crowded.nearest(target, in: grid)!
                func cost(_ r: CGRect) -> CGFloat { hypot(r.minX - target.minX, r.minY - target.minY) }
                precondition(!crowded.blocked(actual) && cost(actual) == vacant.map(cost).min()!)
                for start in vacant.prefix(10) { precondition(!crowded.blocked(crowded.slide(from: start, toward: target))) }
            }
        }
        print("PASS · native widget filtering, cross-display conversion, swept contact, edge lanes and nearest vacancy")
    }

    private static func edges() {
        for area in [CGRect(x:0,y:35,width:1300,height:740), CGRect(x:-1440,y:-1120,width:1440,height:2560)] {
            for style in CardLayout.allCases {
                for edge in SnapEdge.allCases {
                    let anchor = CGPoint(x:area.midX, y:area.midY)
                    let frame = EdgeSnap.place(center:anchor,size:edge.side ? style.column : style.size,in:area,edge:edge)
                    precondition(area.contains(frame) && edge.gap(frame,in:area) == 10)
                    for i in 0..<4 {
                        let point = style.ring(i,progress:edge.side ? 1 : 0)
                        precondition(style.hitBox(i,vertical:edge.side).contains(point))
                        if edge.side {
                            let p = BubblePlacement(host:frame,anchor:point.y,screen:area,avoiding:nil,width:255)
                            precondition(p.side == edge && p.pointer != nil && area.contains(p.rect) && !p.rect.intersects(frame))
                            precondition(abs((p.rect.maxY - p.pointer!) - (frame.maxY - point.y)) < 1)
                            let path = BubbleShape(pointer:p.pointer,above:true,side:edge).path(in:p.rect)
                            precondition(abs(path.boundingRect.width - (p.rect.width - 1)) < 0.5)
                            let avoid = BubblePlacement(host:frame,anchor:point.y,screen:area,avoiding:p.rect,width:255)
                            precondition(!avoid.rect.intersects(p.rect) && area.contains(avoid.rect))
                        }
                    }
                    for d in [-15, 0, 10, 32, 40, 54, 60, 80] {
                        let test = edge.shift(frame, by:CGFloat(d) - 10)
                        let pull = EdgeSnap.pull(test,in:area,latched:nil,enabled:true)
                        precondition(pull.candidate == (d <= 32 ? edge : nil))
                        precondition(EdgeSnap.pull(test,in:area,latched:edge,enabled:true).candidate == (d <= 54 ? edge : nil))
                        let free = EdgeSnap.pull(test,in:area,latched:edge,enabled:false)
                        precondition(free.frame == test && free.candidate == nil)
                    }
                }
            }
        }
        print("PASS · edge snap, hysteresis, negative screens, all layouts, side bubble pointers and hit regions")
    }

    private static func receipts(_ file: URL) throws {
        let now = ISO8601DateFormatter().date(from: "2026-05-14T11:30:00Z")!
        let today = UsageDates.key(now)
        let zone = today == "2026-05-14" ? "Pacific/Kiritimati" : "Pacific/Pago_Pago"
        let remote = UsageDates.key(now, zone: TimeZone(identifier: zone)!)
        precondition(today != remote)
        var history = QuotaHistory(file: file)
        history.record(Reading(source: .deepseek, balances: [Balance(amount: 42, currency: "CNY", available: true, total: nil)]))
        history.recordSessions([.claude: [UsageEvent(fingerprint: "old", day: "2026-05-12", model: "Old", tokens: 100)]])
        let empty = try ReceiptLedger.data(history: history, now: now, profiles: [])
        precondition((json(empty)?["sources"] as? [Object])?.isEmpty == true && number(json(empty)?["streak"]) == 0)

        let suite = "receipt-" + UUID().uuidString
        let defaults = UserDefaults(suiteName: suite)!
        defer { defaults.removePersistentDomain(forName: suite) }
        history.setRate(ModelRate(currency: "CNY", input: 10, output: 10, cached: 10, written: 10),
                        model: "Nova", defaults: defaults)
        let parts = TokenParts(input: 10000, output: 2000, cached: 2000, written: 0)
        let api = UsageEvent(fingerprint: "secret-id", day: today, model: "openai/gpt-5.4", tokens: parts.total,
                             bill: UsageBill(parts: parts))
        let free = Money(value: 0, currency: "CNY", origin: .charged)
        history.recordSessions([.codex: [api, api,
            UsageEvent(fingerprint: "custom", day: today, model: "Nova", tokens: 1000),
            UsageEvent(fingerprint: "free", day: today, model: "Nova", tokens: 20, bill: UsageBill(reported: free)),
            UsageEvent(fingerprint: "unknown", day: today, model: "user@demo.invalid", tokens: 42)]])
        let paid = Money(value: 0.31, currency: "USD", origin: .charged)
        var first = GatewayProfile(id: "fixture-a", name: "INTRANET")
        first.address = "https://intranet/api"
        let second = GatewayProfile(id: "fixture-b", name: "测试网关")
        let third = GatewayProfile(id: "fixture-c", name: "sk-redacted")
        func gateway(_ profile: GatewayProfile, _ origin: Money.Origin) -> Reading {
            let total = Money(value: 0.7, currency: "USD", origin: origin)
            return Reading(source: profile.source, updated: now, note: "secret-name", seriesID: "secret-account",
                           daily: [UsageDay(date: remote, tokens: 120, requests: 1, reported: total)],
                           usageEvents: [UsageEvent(fingerprint: "secret-log", day: remote, model: "/private/model",
                                                   tokens: 120, bill: UsageBill(reported: paid))], usageZone: zone)
        }
        let a = gateway(first, .charged), b = gateway(second, .gateway)
        history.record(a)
        history.record(b)
        history.record(Reading(source: third.source, updated: now, daily: [UsageDay(date: today, tokens: 95, requests: nil)]))
        let data = try ReceiptLedger.data(history: history, readings: [a.source: a, b.source: b],
                                          now: now, profiles: [first, second, third])
        let raw = String(decoding: data, as: UTF8.self)
        for secret in ["fixture", "secret", "INTRANET", "demo.invalid", "private", "redacted", "Old"] {
            precondition(!raw.contains(secret))
        }
        let receipt = json(data)!
        precondition(receipt["date"] as? String == today && receipt["storageError"] as? Bool == false)
        let sources = receipt["sources"] as! [Object]
        precondition(sources.count == 4)
        func rows(_ item: Object, _ key: String = "amounts") -> [Object] { item[key] as! [Object] }
        let local = sources[0], costs = rows(local), models = rows(local, "models")
        precondition(local["name"] as? String == "Codex" && local["partial"] as? Bool == true)
        precondition(number(local["requests"]) == 4 && number(local["tokens"]) == 15062)
        precondition(costs.count == 3 && costs[0]["origin"] as? String == "charged" && number(costs[0]["value"]) == 0)
        precondition(costs[1]["origin"] as? String == "custom" && costs[1]["currency"] as? String == "CNY")
        precondition(number(costs[1]["value"]) == 0.01 && costs[2]["origin"] as? String == "api")
        precondition(costs[2]["currency"] as? String == "USD" && abs(number(costs[2]["value"])! - 0.0555) < 1e-10)
        precondition(models[0]["name"] as? String == "gpt-5.4" && number(models[0]["splitCount"]) == 1)
        precondition(number((models[0]["parts"] as? Object)?["cached"]) == 2000)
        precondition(models[2]["parts"] is NSNull && rows(models[2]).isEmpty && number(models[2]["priced"]) == 0)
        let daily = sources[1], complete = sources[2], partial = sources[3]
        precondition(daily["name"] as? String == "Gateway 01" && daily["day"] as? String == remote)
        precondition(daily["basis"] as? String == "daily" && rows(daily).count == 1 && number(rows(daily)[0]["value"]) == 0.7)
        precondition(number(rows(rows(daily, "models")[0])[0]["value"]) == 0.31)
        precondition(complete["name"] as? String == "测试网关" && complete["partial"] as? Bool == false)
        precondition(complete["basis"] as? String == "models" && number(rows(complete)[0]["value"]) == 0.31)
        precondition(partial["requests"] is NSNull && partial["partial"] as? Bool == true && rows(partial).isEmpty)
        // The inspector uses the same rule today and when rolling up multiple days.
        let end = UsageDates.key(), previous = UsageDates.first(end, 2)
        let detail = history.breakdowns[b.source]![remote]!
        let estimate = UsageDay(date: end, tokens: 120, requests: 1, reported: b.daily[0].reported)
        let earlier = UsageDay(date: previous, tokens: 120, requests: 1, reported: a.daily[0].reported)
        let inspector = DetailData(source: b.source, reading: nil, selected: nil, activity: nil, message: nil,
                                   updating: false, automatic: true, daily: [earlier, estimate], breakdowns: [end: detail])
        precondition(SpendPeriod(inspector, range: 1).totals == "实扣 $0.3100")
        let week = SpendPeriod(inspector, range: 7)
        precondition(week.partial && week.totals == "实扣 $1.01")
        let incomplete = UsageDay(date: end, tokens: 240, requests: 2, reported: estimate.reported)
        precondition(detail.billing(for: incomplete).daily && detail.billing(for: incomplete).partial)
        let waived = UsageDay(date: end, tokens: 120, requests: 1, reported: free)
        precondition(detail.billing(for: waived).amounts.lines == ["实扣 ¥0.00"])
        print("PASS · receipt day boundaries, no double counting, known zero vs unpriced, currencies and privacy")
    }

    private static func streaks(_ file: URL) throws {
        let now = ISO8601DateFormatter().date(from: "2026-03-20T11:30:00Z")!
        let today = UsageDates.key(now)
        let zone = today == "2026-03-20" ? "Pacific/Kiritimati" : "Pacific/Pago_Pago"
        let remote = UsageDates.key(now, zone: TimeZone(identifier: zone)!)
        func key(_ daysAgo: Int, _ date: String) -> String { UsageDates.first(date, daysAgo + 1) }
        let profile = GatewayProfile(id: "usage", name: "Lab")
        let source = profile.source
        var history = QuotaHistory(file: file)
        let sessions = (0...44).filter { ![1,32,35,40].contains($0) }.map {
            UsageEvent(fingerprint: "demo-\($0)", day: key($0, today), model: "Nova", tokens: 10)
        }
        history.recordSessions([.codex: sessions, .claude: [
            UsageEvent(fingerprint: "bridge", day: key(1, today), model: "Nova", tokens: 10)]])
        history.record(Reading(source: source, updated: now, seriesID: "old",
                               daily: [UsageDay(date: key(40, remote), tokens: 20, requests: 1)]))
        let charge = Money(value: 0.42, currency: "USD", origin: .charged)
        let days = (-1...44).map { i in
            UsageDay(date: key(i, remote), tokens: i == 0 || i == -1 ? 5 : 0, requests: i == 32 ? 1 : nil,
                     reported: i == 35 ? charge : nil)
        }
        let reading = Reading(source: source, updated: now, seriesID: "current", daily: days, usageZone: zone)
        history.record(reading)
        var restored = QuotaHistory(file: file)
        _ = restored.restore(source)
        precondition(restored.days[.codex]?.count == 30 && restored.days[source]?.count == 30)
        let receipt = try json(ReceiptLedger.data(history: restored, readings: [source: reading], now: now, profiles: [profile]))!
        let sources = receipt["sources"] as! [Object]
        precondition(number(receipt["streak"]) == 40 && sources.count == 2)
        let localDays = sources[0]["activeDays"] as! [String]
        precondition(localDays.count == 37 && localDays.first == today && localDays.last == key(39, today))
        precondition(sources[1]["requests"] is NSNull)
        precondition(sources[1]["activeDays"] as? [String] == [remote, key(32, remote), key(35, remote)])
        print("PASS · 40-day receipt streak, archive reopen, source time zones, account isolation and empty days")
    }

    private static func prices() throws {
        let parts = TokenParts(input: 10000, output: 2000, cached: 2000, written: 0)
        let bill = UsageBill(parts: parts)
        let book = RateBook()
        precondition(ModelRate.catalog.count >= 35)
        precondition(book.resolve("openai/gpt-5.4", tokens: 14000, bill: bill)?.text == "API 估算 $0.0555")
        precondition(book.resolve("gpt-5.4-unlisted", tokens: 14000, bill: bill) == nil)
        precondition(book.resolve("gpt-5.4", tokens: 14000, bill: nil) == nil)
        precondition(book.resolve("Claude Sonnet 4.6 (Thinking)", tokens: 14000, bill: bill)?.text == "API 估算 $0.0606")
        precondition(book.resolve("Gemini 4 Neon (High)", tokens: 14000, bill: bill)?.text == "API 估算 $0.0603")
        let long = TokenParts(input:280000,output:1000,cached:0,written:0)
        precondition(book.resolve("gpt-5.4",tokens:long.total,bill:UsageBill(parts:long))?.text == "API 估算 $1.42")
        let fixed = ModelRate(currency:"CNY",input:10,output:10,cached:10,written:10)
        let blended = RateBook(custom:["nova":fixed])
        precondition(blended.resolve("Nova",tokens:14000,bill:nil)?.text == "自定估算 ¥0.1400")
        let free = Money.reported(["charged_usd":0,"cost_usd":11])!
        precondition(free.text == "实扣 $0.00")
        precondition(blended.resolve("Nova",tokens:14000,bill:UsageBill(parts:parts,reported:free)) == free)
        precondition(Money.reported(["cost":1,"currency":"EUR"]) == nil && Money.reported(["charged_amount":1]) == nil)
        precondition(Money.reported(["charged_cny":-1]) == nil && Money.reported(["cost_usd":true]) == nil)
        precondition(!ModelRate(currency:"USD",input:.nan,output:1,cached:1,written:1).valid)
        precondition(TokenParts.read(["input_tokens":20,"cached_tokens":21,"output_tokens":10]) == nil)
        precondition(TokenParts.read(["input_tokens":100,"output_tokens":22,"cached_tokens":4,
                                      "reasoning_output_tokens":10])?.total == 122)
        precondition(UsageDates.first("2026-01-03",7) == "2025-12-28")
        let defaultsID = "qr-demo-" + UUID().uuidString
        let defaults = UserDefaults(suiteName:defaultsID)!
        defer { defaults.removePersistentDomain(forName: defaultsID) }
        var custom = RateBook()
        custom.set(fixed,for:"Nova",defaults:defaults)
        precondition(RateBook.load(defaults).custom["nova"] == fixed)
        custom.set(nil,for:"Nova",defaults:defaults)
        precondition(RateBook.load(defaults).custom.isEmpty)
        var mixed = Spend()
        mixed.add(free)
        mixed.add(blended.resolve("Nova",tokens:14000,bill:nil))
        precondition(mixed.label(3) == "部分 · 实扣 $0.00 · 自定估算 ¥0.1400")
    }

    private static func create(_ file: URL, _ sql: String) {
        var db: OpaquePointer?
        precondition(sqlite3_open(file.path,&db) == SQLITE_OK)
        defer { sqlite3_close(db) }
        precondition(sqlite3_exec(db,sql,nil,nil,nil) == SQLITE_OK)
    }

    private static func gateway(_ file: URL) throws {
        let profile = GatewayProfile()
        let id = profile.source
        let today = UsageDates.key()
        let now = Date()
        create(file,"""
          CREATE TABLE daily(source TEXT,series TEXT,day TEXT,tokens INTEGER,requests INTEGER,stamp REAL,
             PRIMARY KEY(source,series,day)) WITHOUT ROWID;
          CREATE TABLE usage_events(source TEXT,series TEXT,day TEXT,local INTEGER,fingerprint TEXT,model TEXT,tokens INTEGER,
             PRIMARY KEY(source,series,day,local,fingerprint)) WITHOUT ROWID;
          INSERT INTO daily VALUES('\(id.rawValue)','demo','2025-08-03',200,1,1);
          INSERT INTO usage_events VALUES('\(id.rawValue)','demo','2025-08-03',0,'0','gpt-5.4',200);
          """)
        func sample(_ extras: Object, _ seconds: Int, summary: Object = [:]) throws -> Reading {
            let row: Object = ["id":1,"timestamp":now.ISO8601Format(),"model":"gpt-5.4","total_tokens":14000,
                               "prompt_tokens":12000,"cached_tokens":2000,"completion_tokens":2000,"status_code":200]
            let day: Object = ["date":today,"total_tokens":14000,"request_count":1]
            let data: Object = ["current_date":today,"current_user":["daily_limit":1000000],"today_used_tokens":14000,
                                "today_requests":1, "currency":"CNY","today_cost":4.8,
                                "daily_summaries":[day.merging(summary) { _,v in v }],
                                "recent_logs":[row.merging(extras) { _,v in v }]]
            var reading = try GatewayAPI.decode(data,profile:profile)
            reading.seriesID = "demo"; reading.updated = now.addingTimeInterval(Double(seconds))
            return reading
        }
        do {
            var history = QuotaHistory(file:file)
            history.record(try sample(["charged_usd":0.33,"cost":3],0,summary:["charged_usd":0.7]))
            history.record(try sample([:],1))
            history.record(try sample(["cost_cny":44],2))
            precondition(history.breakdowns[id]?[today]?.spend.label(1) == "实扣 $0.3300")
            precondition(history.days[id]?.last?.reported?.text == "实扣 $0.7000")
            history.record(try sample(["charged_usd":0.31],3))
        }
        var history = QuotaHistory(file:file)
        _ = history.restore(id)
        precondition(!history.storageError)
        precondition(history.breakdowns[id]?["2025-08-03"]?.spend.label(1) == "暂无法计价")
        precondition(history.breakdowns[id]?[today]?.spend.label(1) == "实扣 $0.3100")
        precondition(history.breakdowns[id]?[today]?.requests == 1)
        let data = DetailData(source:id,reading:nil,selected:nil,activity:nil,message:nil,updating:false,automatic:true,
                              daily:history.days[id]!,breakdowns:history.breakdowns[id]!)
        precondition(SpendPeriod(data,range:1).title == "实扣 $0.7000")
        var custom = GatewayProfile()
        custom.mode = .percent
        custom.valuePath = "remaining"
        let request: Object = ["timestamp":now.ISO8601Format(), "status_code":200, "model":"gpt-5.4", "id":5,
                               "usage":["input_tokens":10000,"output_tokens":2000], "conversation_title":"合成验收"]
        let plain = try GatewayAPI.decode(["remaining":73,"recent_logs":[request]], profile:custom)
        precondition(plain.completedTurns.isEmpty && plain.usageEvents.first?.tokens == 12000)
        let completed = request.merging(["turn_status":"completed","turn_id":"turn-1"]) { _,v in v }
        let done = try GatewayAPI.decode(["remaining":73,"recent_logs":[completed]], profile:custom)
        precondition(done.completedTurns.count == 1 && done.completedTurns[0].source == custom.source)
        history.record(plain)
        history.record(done)
        precondition(history.days[custom.source]?.last?.loggedOnly == true)
        precondition(history.days[custom.source]?.last?.requests == 1)
        let newData = DetailData(source:custom.source,reading:nil,selected:nil,activity:nil,message:nil,updating:false,
                                 automatic:true,daily:history.days[custom.source]!,breakdowns:history.breakdowns[custom.source]!)
        precondition(SpendPeriod(newData,range:1).title == "部分 · API 估算 $0.0550")
    }

    static func sessions(_ root: URL) async throws {
        let codexRoot = root.appendingPathComponent(".codex")
        let codex = codexRoot.appendingPathComponent("sessions/rollout-0.jsonl")
        let claude = root.appendingPathComponent(".claude/projects/project/conversation.jsonl")
        for file in [codex,claude] {
            try FileManager.default.createDirectory(at:file.deletingLastPathComponent(),withIntermediateDirectories:true)
            try Data().write(to:file)
        }
        let clock = Date()
        let stamp = clock.formatted(Date.ISO8601FormatStyle(includingFractionalSeconds:true))
        let label = "按模型核对这周的全部请求和缓存消耗"
        let db = codexRoot.appendingPathComponent("state_99.sqlite")
        create(db,"""
            CREATE TABLE threads(rollout_path TEXT,model TEXT,title TEXT,name TEXT,archived INTEGER,updated_at INTEGER,source TEXT);
            INSERT INTO threads VALUES('\(codex.path)','gpt-5.4','fallback','\(label)',0,\(Int(clock.timeIntervalSince1970)),'cli');
            """)
        func append(_ file: URL,_ line: String) throws {
            let handle = try FileHandle(forWritingTo:file)
            defer { try? handle.close() }
            try handle.seekToEnd()
            try handle.write(contentsOf:Data(line.utf8))
        }
        func event(_ kind: String, turn: String = "a", extra: String = "") -> String {
            #"{"timestamp":"\#(stamp)","type":"event_msg","payload":{"type":"\#(kind)","turn_id":"\#(turn)"\#(extra)}}"#
        }
        let token = event("token_count",extra:#","info":{"total_token_usage":{"input_tokens":12000,"cached_input_tokens":2000,"output_tokens":2000,"reasoning_output_tokens":1900}}"#)
        try append(codex,event("task_started") + "\n" + token + "\n" + token + "\n" + event("task_complete"))
        let scanner = ConversationScanner(home:root,env:[:])
        var filter = CompletionFilter(launched:clock.addingTimeInterval(-1))
        let first = await scanner.scan(showNames:true,now:clock)
        precondition(first.finished.isEmpty && first.usage[.codex]?.count == 1)
        try append(codex,"\n" + event("task_complete") + "\n" + String(repeating:" ",count:3*1024*1024) + "\n")
        try append(codex,event("turn_aborted",turn:"b")+"\n"+event("task_complete",turn:"b")+"\n")
        try append(codex,event("task_complete",turn:"c",extra:#","status":"failed""#)+"\n")
        let second = await scanner.scan(showNames:true,now:clock)
        let done = filter.take(second.finished,now:clock)
        precondition(done.count == 1 && done[0].text(.title) == "「按模型核对这周的全部请求和缓…」任务跑完")
        precondition(done[0].text(.model) == "gpt-5.4 任务跑完")
        precondition(filter.take(second.finished,now:clock).isEmpty)
        try append(codex,event("task_started",turn:"d")+"\n"+event("task_complete",turn:"d")+"\n")
        let third = await scanner.scan(showNames:false,now:clock)
        precondition(filter.take(third.finished,now:clock).first?.name == nil && third.finished.count == 1)
        var cold = CompletionFilter(launched:clock.addingTimeInterval(1))
        precondition(cold.take(done,now:clock.addingTimeInterval(3)).isEmpty)

        func response(_ id:String,reason:String) -> String {
            #"{"metadata":"\#(String(repeating:"x",count:740))","timestamp":"\#(stamp)","type":"assistant","message":{"id":"\#(id)","model":"claude-sonnet-4-6","stop_reason":"\#(reason)","usage":{"input_tokens":100,"output_tokens":200,"cache_read_input_tokens":1200,"cache_creation_input_tokens":300}}}"#
        }
        try append(claude,#"{"type":"custom-title","customTitle":"桌面验收"}"#+"\n"+response("a",reason:"tool_use")+"\n")
        let middle = await scanner.scan(showNames:false,now:clock)
        precondition(middle.finished.isEmpty && middle.usage[.claude]?.first?.tokens == 1800)
        try append(claude,response("b",reason:"end_turn")+"\n")
        let final = await scanner.scan(showNames:true,now:clock)
        precondition(final.finished.first?.name == "桌面验收")
        precondition(TurnDone.shortName("https://example.invalid") == nil && TurnDone.shortName("a\nb") == nil)
        precondition(TurnDone.shortName("实现用户加载与鉴权功能并上线验证👩🏻‍💻")?.hasSuffix("…") == true)
        let archive = root.appendingPathComponent("archive.sqlite")
        do {
            var history = QuotaHistory(file:archive)
            for group in [first,first,middle,final] { history.recordSessions(group.usage) }
            precondition(!history.storageError)
        }
        let history = QuotaHistory(file:archive)
        precondition(history.days[.codex]?.last?.requests == 1 && history.days[.claude]?.last?.requests == 2)
        precondition(history.breakdowns[.codex]?.values.first?.spend.label(1) == "API 估算 $0.0555")
        let persisted = rows(archive,"SELECT * FROM usage_events").flatMap { $0 }.joined()
        precondition(!persisted.contains(label) && !persisted.contains("桌面验收") && !persisted.contains("rollout-"))
    }

    static func hub() {
        let stamp = Date().ISO8601Format()
        var summary: Object = ["status":"CASCADE_RUN_STATUS_IDLE","summary":"完成演示",
            "latestExecutorTerminationReason":"EXECUTOR_TERMINATION_REASON_NO_TOOL_CALL"]
        let meta: Object = ["completedAt":stamp,"generatorModel":"demo","executionId":"turn1",
            "modelUsage":["inputTokens":"200","outputTokens":"100","cacheReadTokens":"1000","messageId":"response1"]]
        let steps: [Object] = [["type":"CORTEX_STEP_TYPE_PLANNER_RESPONSE","status":"CORTEX_STEP_STATUS_DONE","metadata":meta]]
        var result = ConversationChanges()
        func collect() { result.hub(id:"a",summary:summary,steps:steps,names:["demo":"Gemini 4 Neon"],showNames:true) }
        collect()
        precondition(result.finished.count == 1 && result.usage[.gemini]?.first?.tokens == 1300)
        summary["killed"] = true
        collect()
        summary["killed"] = false
        summary["trajectoryMetadata"] = ["nestingDepth":1]
        collect()
        precondition(result.finished.count == 1)
    }
    static func geometry() {
        let screen = CGRect(x:-1280,y:0,width:1280,height:800)
        let host = CGRect(x:-1278,y:600,width:344,height:164)
        let placement = BubblePlacement(host:host,anchor:51,screen:screen,avoiding:nil,width:242)
        precondition(!placement.above && screen.contains(placement.rect))
        precondition(placement.rect.minX + placement.pointer! == host.minX + 51)
        let second = BubblePlacement(host:host.offsetBy(dx:10,dy:-360),anchor:293,screen:screen,avoiding:nil,width:242)
        precondition(second.above && screen.contains(second.rect))

        for area in [screen, CGRect(x: 1530, y: -860, width: 912, height: 853),
                     CGRect(x: 60, y: 1000, width: 310, height: 100)] {
            let toast = BubblePlacement(leftOf: area, width: 350)
            precondition(toast.detached && toast.pointer == nil && toast.side == nil)
            precondition(area.contains(toast.rect) && toast.rect.minX == area.minX + 14)
            precondition(abs(toast.rect.midY - area.midY) <= 0.5)
        }
        let ring = CGPoint(x: -1060, y: 1045)
        let cover: [String: Any] = [kCGWindowNumber as String: 44, kCGWindowLayer as String: 0, kCGWindowBounds as String:
            CGRect(x: -1100, y: -180, width: 80, height: 100).dictionaryRepresentation]
        let card = [kCGWindowNumber as String: 8]
        func route(_ point: CGPoint?, _ props: [String: Any] = [:], behind: Bool = false) -> BubbleVisibility {
            let obstacle = cover.merging(props) { _, value in value }
            return BubbleVisibility.route(point: point, primaryTop: 920,
                displays: [CGRect(x: -1300, y: 880, width: 1300, height: 740)],
                windows: behind ? [card, obstacle] : [obstacle, card], host: 8, bubble: 12)
        }
        precondition(route(ring) == .left && route(nil) == .left)
        precondition(route(CGPoint(x: -961, y: 1045)) == .attached && route(ring, behind: true) == .attached)
        precondition(route(ring, [kCGWindowNumber as String: 12]) == .attached)
        precondition(route(ring, [kCGWindowAlpha as String: 0.0]) == .attached)
        for systemLayer in [21, 102] { precondition(route(ring, [kCGWindowLayer as String: systemLayer]) == .attached) }
        precondition(route(ring, [kCGWindowIsOnscreen as String: false]) == .attached)
        let full = CGRect(x: -1300, y: -700, width: 1300, height: 740)
        precondition(route(ring, [kCGWindowBounds as String: full.dictionaryRepresentation]) == .quiet)
        precondition(route(nil, [kCGWindowBounds as String: full.insetBy(dx: 1, dy: 1).dictionaryRepresentation]) == .quiet)
        precondition(route(ring, [kCGWindowBounds as String: full.insetBy(dx: 0, dy: 24).dictionaryRepresentation]) == .left)
        precondition(route(ring, [kCGWindowBounds as String: full.offsetBy(dx: 1300, dy: 0).dictionaryRepresentation]) == .attached)

        // A single outer contour leaves the neck filled but free of any stroke.
        for above in [true, false] {
            for width: CGFloat in [198, 325, 350] {
                let rect = CGRect(x: 5, y: 3, width: width, height: 62)
                let base = above ? rect.maxY - 7.5 : rect.minY + 7.5
                for x in [CGFloat(25), width / 2, width - 25] {
                    let outline = BubbleShape(pointer: x, above: above).path(in: rect).cgPath
                    let edge = outline.copy(strokingWithWidth: 0.75, lineCap: .butt, lineJoin: .round, miterLimit: 1)
                    var starts = 0, closes = 0
                    outline.applyWithBlock { item in
                        if item.pointee.type == .moveToPoint { starts += 1 }
                        if item.pointee.type == .closeSubpath { closes += 1 }
                    }
                    precondition(starts == 1 && closes == 1)
                    for dx in -4...4 {
                        let neck = CGPoint(x: rect.minX + x + CGFloat(dx), y: base)
                        precondition(outline.contains(neck) && !edge.contains(neck))
                    }
                    let inner = CGPoint(x: rect.minX + x, y: base + (above ? 5 : -5))
                    precondition(outline.contains(inner) && !edge.contains(inner))
                    precondition(rect.contains(edge.boundingBoxOfPath))
                    precondition(!BubbleShape(pointer: nil, above: above).path(in: rect).contains(inner))
                }
            }
        }
    }
}
