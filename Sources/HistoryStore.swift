import Foundation
import SQLite3

// Store only normalized usage, model names and hashed event identifiers.
final class HistoryStore {
    private var db: OpaquePointer?
    private let copyText = unsafeBitCast(-1, to: sqlite3_destructor_type.self)
    enum Failure: Error { case database }

    init(file: URL) throws {
        let files = FileManager.default
        let dir = file.deletingLastPathComponent()
        try files.createDirectory(at: dir, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        if !files.fileExists(atPath: file.path) {
            guard files.createFile(atPath: file.path, contents: nil, attributes: [.posixPermissions: 0o600]) else {
                throw Failure.database
            }
        }
        guard sqlite3_open_v2(file.path, &db, SQLITE_OPEN_READWRITE | SQLITE_OPEN_FULLMUTEX, nil) == SQLITE_OK else {
            throw Failure.database
        }
        sqlite3_busy_timeout(db, 250)
        try exec("""
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            CREATE TABLE IF NOT EXISTS samples (
                source TEXT NOT NULL, series TEXT NOT NULL, metric TEXT NOT NULL,
                stamp REAL NOT NULL, value REAL NOT NULL,
                PRIMARY KEY (source, series, metric, stamp)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS latest (
                source TEXT PRIMARY KEY, series TEXT NOT NULL, stamp REAL NOT NULL, snapshot TEXT NOT NULL
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS daily (
                source TEXT NOT NULL, series TEXT NOT NULL, day TEXT NOT NULL,
                tokens INTEGER NOT NULL, requests INTEGER, stamp REAL NOT NULL,
                PRIMARY KEY (source, series, day)
            ) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS usage_events (
                source TEXT NOT NULL, series TEXT NOT NULL, day TEXT NOT NULL,
                local INTEGER NOT NULL, fingerprint TEXT NOT NULL, model TEXT NOT NULL, tokens INTEGER NOT NULL,
                PRIMARY KEY (source, series, day, local, fingerprint)
            ) WITHOUT ROWID;
            """)
        for (table, name) in [("daily", "reported"), ("usage_events", "bill")] {
            var exists = false
            try query("PRAGMA table_info(\(table))", []) { stmt in
                if String(cString: sqlite3_column_text(stmt, 1)) == name { exists = true }
            }
            if !exists { try exec("ALTER TABLE \(table) ADD COLUMN \(name) TEXT") }
        }
    }

    deinit { sqlite3_close(db) }

    private func exec(_ sql: String) throws {
        guard sqlite3_exec(db, sql, nil, nil, nil) == SQLITE_OK else { throw Failure.database }
    }

    private func query(_ sql: String, _ values: [String], row: (OpaquePointer) -> Void = { _ in }) throws {
        var stmt: OpaquePointer?
        defer { sqlite3_finalize(stmt) }
        guard sqlite3_prepare_v2(db, sql, -1, &stmt, nil) == SQLITE_OK, let stmt else { throw Failure.database }
        for (idx, value) in values.enumerated() {
            guard sqlite3_bind_text(stmt, Int32(idx + 1), value, -1, copyText) == SQLITE_OK else { throw Failure.database }
        }
        while true {
            switch sqlite3_step(stmt) {
            case SQLITE_ROW: row(stmt)
            case SQLITE_DONE: return
            default: throw Failure.database
            }
        }
    }

    private struct Snapshot: Codable {
        let meters: [Meter]
        let balances: [Balance]
    }

    private func encode<T: Encodable>(_ value: T?) throws -> String {
        guard let value else { return "" }
        let encoder = JSONEncoder()
        encoder.outputFormatting = .sortedKeys
        return String(decoding: try encoder.encode(value), as: UTF8.self)
    }

    private func decode<T: Decodable>(_ type: T.Type, _ stmt: OpaquePointer, _ i: Int32) -> T? {
        guard let raw = sqlite3_column_text(stmt, i) else { return nil }
        return try? JSONDecoder().decode(type, from: Data(String(cString: raw).utf8))
    }

    private func insertEvents(_ key: String, _ series: String, _ events: [UsageEvent]) throws {
        for event in events {
            let identifiers = [key, series, event.day, event.local ? "1" : "0", event.fingerprint]
            var bill = event.bill
            if key.hasPrefix("gateway.") || key == Source.claude.rawValue {
                try query("""
                    SELECT model,tokens,bill FROM usage_events WHERE source=? AND series=? AND day=? AND local=? AND fingerprint=?
                    """, identifiers) { stmt in
                    guard String(cString: sqlite3_column_text(stmt, 0)) == event.model else { return }
                    bill = UsageBill.merged(event.bill, with: decode(UsageBill.self,stmt,2),
                                            sameTokens: Int(sqlite3_column_int64(stmt,1)) == event.tokens)
                }
            }
            try query("""
                INSERT INTO usage_events(source,series,day,local,fingerprint,model,tokens,bill)
                VALUES(?,?,?,?,?,?,?,NULLIF(?,''))
                ON CONFLICT(source,series,day,local,fingerprint) DO UPDATE SET
                model=excluded.model,tokens=excluded.tokens,bill=excluded.bill
                WHERE model<>excluded.model OR tokens<>excluded.tokens OR (excluded.bill IS NOT NULL AND bill IS NOT excluded.bill)
                """, identifiers + [event.model, String(event.tokens), try encode(bill)])
        }
    }

    func saveSessions(_ source: Source, series: String, events: [UsageEvent]) throws -> Bool {
        let before = sqlite3_total_changes64(db)
        try exec("BEGIN IMMEDIATE")
        do {
            try insertEvents(source.rawValue, series, events)
            try exec("COMMIT")
            return sqlite3_total_changes64(db) != before
        } catch {
            try? exec("ROLLBACK")
            throw error
        }
    }

    func save(_ reading: Reading, series: String, values: [String: Double], days: [UsageDay],
              events: [UsageEvent]) throws {
        let key = reading.source.rawValue
        let stamp = String(reading.updated.timeIntervalSince1970)
        let snapshot = Snapshot(meters: reading.meters, balances: reading.balances)
        let encoded = String(decoding: try JSONEncoder().encode(snapshot), as: UTF8.self)
        try exec("BEGIN IMMEDIATE")
        do {
            for (name, value) in values {
                try query("INSERT OR IGNORE INTO samples VALUES(?,?,?,?,?)", [key, series, name, stamp, String(value)])
            }
            for day in days {
                try query("""
                    INSERT INTO daily(source,series,day,tokens,requests,stamp,reported) VALUES(?,?,?,?,NULLIF(?,''),?,NULLIF(?,''))
                    ON CONFLICT(source,series,day) DO UPDATE SET
                    tokens=excluded.tokens, requests=excluded.requests, stamp=excluded.stamp,reported=excluded.reported
                    WHERE excluded.stamp >= daily.stamp
                    """, [key, series, day.date, String(day.tokens), day.requests.map(String.init) ?? "", stamp, try encode(day.reported)])
            }
            try insertEvents(key, series, events)
            try query("""
                INSERT INTO latest VALUES(?,?,?,?)
                ON CONFLICT(source) DO UPDATE SET
                series=excluded.series, stamp=excluded.stamp, snapshot=excluded.snapshot
                WHERE excluded.stamp >= latest.stamp
                """, [key, series, stamp, encoded])
            try exec("COMMIT")
        } catch {
            try? exec("ROLLBACK")
            throw error
        }
    }

    func latest(_ id: Source) throws -> (String, Reading)? {
        var restored: (String, Reading)?
        try query("SELECT series, stamp, snapshot FROM latest WHERE source=?", [id.rawValue]) { stmt in
            let series = String(cString: sqlite3_column_text(stmt, 0))
            let stamp = Date(timeIntervalSince1970: sqlite3_column_double(stmt, 1))
            let data = Data(String(cString: sqlite3_column_text(stmt, 2)).utf8)
            guard let snapshot = try? JSONDecoder().decode(Snapshot.self, from: data),
                  snapshot.meters.allSatisfy({ (0...100).contains($0.percent) }) else { return }
            restored = (series, Reading(source: id, meters: snapshot.meters, balances: snapshot.balances,
                                        updated: stamp, offline: true))
        }
        return restored
    }

    func series(_ id: Source, _ group: String, since: Date) throws -> [String: [QuotaPoint]] {
        var result = [String: [QuotaPoint]]()
        try query("""
            SELECT metric,stamp,value FROM samples
            WHERE source=? AND series=? AND stamp>=? ORDER BY metric,stamp
            """, [id.rawValue, group, String(since.timeIntervalSince1970)]) { stmt in
            let metric = String(cString: sqlite3_column_text(stmt, 0))
            let time = Date(timeIntervalSince1970: sqlite3_column_double(stmt, 1))
            result[metric, default: []].append(QuotaPoint(time: time, remaining: sqlite3_column_double(stmt, 2)))
        }
        return result
    }

    private func usageDay(_ stmt: OpaquePointer) -> UsageDay {
        let requests = sqlite3_column_type(stmt, 2) == SQLITE_NULL ? nil : Int(sqlite3_column_int64(stmt, 2))
        return UsageDay(date: String(cString: sqlite3_column_text(stmt, 0)),
                        tokens: Int(sqlite3_column_int64(stmt, 1)), requests: requests, reported: decode(Money.self,stmt,3))
    }

    func days(_ id: Source, _ group: String) throws -> [UsageDay] {
        var days: [UsageDay] = []
        try query("SELECT day,tokens,requests,reported FROM daily WHERE source=? AND series=? ORDER BY day DESC LIMIT 30",
                  [id.rawValue, group]) { days.append(usageDay($0)) }
        return days.reversed()
    }

    func activeDays(_ id: Source, _ group: String, before first: String) throws -> Set<String> {
        var days = Set<String>()
        let params = [id.rawValue, group, first]
        try query("SELECT DISTINCT day FROM usage_events WHERE source=? AND series=? AND day<?", params) {
            days.insert(String(cString: sqlite3_column_text($0, 0)))
        }
        if id.isGateway {
            try query("SELECT day,tokens,requests,reported FROM daily WHERE source=? AND series=? AND day<?", params) {
                let day = usageDay($0)
                if day.active { days.insert(day.date) }
            }
        }
        return days
    }

    func breakdowns(_ id: Source, _ group: String, rates: RateBook) throws -> [String: DayBreakdown] {
        var rows = [String: [String: ModelUsage]](), proxy = [String: Bool]()
        try query("""
            SELECT day,local,model,tokens,bill FROM usage_events
            WHERE source=?1 AND series=?2 AND day IN (
                SELECT DISTINCT day FROM usage_events WHERE source=?1 AND series=?2 ORDER BY day DESC LIMIT 30
            )
            ORDER BY day,local
            """, [id.rawValue, group]) { stmt in
            let day = String(cString: sqlite3_column_text(stmt, 0))
            let local = sqlite3_column_int(stmt, 1) != 0
            // The proxy and the gateway may observe the same call under different IDs.
            if local && proxy[day] == false { return }
            proxy[day] = local
            let model = String(cString: sqlite3_column_text(stmt, 2))
            let tokens = Int(sqlite3_column_int64(stmt, 3))
            let bill = decode(UsageBill.self, stmt, 4)
            var row = rows[day]?[model] ?? ModelUsage(model: model, tokens: 0, requests: 0)
            row.requests += 1
            row.tokens += tokens
            row.spend.add(rates.resolve(model, tokens: tokens, bill: bill), bill?.parts)
            rows[day, default: [:]][model] = row
        }
        return Dictionary(uniqueKeysWithValues: rows.map { day, entries in
            let list = entries.values.sorted { $0.tokens == $1.tokens ? $0.model < $1.model : $0.tokens > $1.tokens }
            return (day, DayBreakdown(rows: list, local: proxy[day] ?? false, sessions: !id.isGateway))
        })
    }

    func forgetSnapshot(_ id: Source) throws {
        try query("DELETE FROM latest WHERE source=?", [id.rawValue])
    }
}
