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
                    INSERT INTO daily VALUES(?,?,?,?,NULLIF(?,''),?)
                    ON CONFLICT(source,series,day) DO UPDATE SET
                    tokens=excluded.tokens, requests=excluded.requests, stamp=excluded.stamp
                    WHERE excluded.stamp >= daily.stamp
                    """, [key, series, day.date, String(day.tokens), day.requests.map(String.init) ?? "", stamp])
            }
            for event in events {
                try query("""
                    INSERT INTO usage_events VALUES(?,?,?,?,?,?,?)
                    ON CONFLICT(source,series,day,local,fingerprint) DO UPDATE SET
                    model=excluded.model, tokens=excluded.tokens
                    WHERE model<>excluded.model OR tokens<>excluded.tokens
                    """, [key, series, event.day, event.local ? "1" : "0", event.fingerprint,
                          event.model, String(event.tokens)])
            }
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

    func days(_ id: Source, _ group: String) throws -> [UsageDay] {
        var days: [UsageDay] = []
        try query("SELECT day,tokens,requests FROM daily WHERE source=? AND series=? ORDER BY day DESC LIMIT 30",
                  [id.rawValue, group]) { stmt in
            let requests = sqlite3_column_type(stmt, 2) == SQLITE_NULL ? nil : Int(sqlite3_column_int64(stmt, 2))
            days.append(UsageDay(date: String(cString: sqlite3_column_text(stmt, 0)),
                                 tokens: Int(sqlite3_column_int64(stmt, 1)), requests: requests))
        }
        return days.reversed()
    }

    func breakdowns(_ id: Source, _ group: String) throws -> [String: DayBreakdown] {
        var result = [String: DayBreakdown]()
        try query("""
            SELECT day,local,model,SUM(tokens),COUNT(*) FROM usage_events
            WHERE source=?1 AND series=?2 AND day IN (
                SELECT day FROM daily WHERE source=?1 AND series=?2 ORDER BY day DESC LIMIT 30
            )
            GROUP BY day,local,model ORDER BY day,local,SUM(tokens) DESC,model
            """, [id.rawValue, group]) { stmt in
            let day = String(cString: sqlite3_column_text(stmt, 0))
            let local = sqlite3_column_int(stmt, 1) != 0
            // The proxy and the gateway may observe the same call under different IDs.
            if local && result[day]?.local == false { return }
            let row = ModelUsage(model: String(cString: sqlite3_column_text(stmt, 2)),
                                 tokens: Int(sqlite3_column_int64(stmt, 3)), requests: Int(sqlite3_column_int64(stmt, 4)))
            result[day, default: DayBreakdown(local: local)].rows.append(row)
        }
        return result
    }

    func forgetSnapshot(_ id: Source) throws {
        try query("DELETE FROM latest WHERE source=?", [id.rawValue])
    }
}
