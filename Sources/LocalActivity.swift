import Foundation
import SQLite3

// Read-only queries for usage metadata and, when enabled, short conversation names. No message bodies.
func rows(_ url: URL, _ sql: String) -> [[String]] {
    var db: OpaquePointer?
    defer { sqlite3_close(db) }
    guard sqlite3_open_v2(url.path, &db, SQLITE_OPEN_READONLY | SQLITE_OPEN_NOMUTEX, nil) == SQLITE_OK else { return [] }
    sqlite3_busy_timeout(db, 75)
    var statement: OpaquePointer?
    defer { sqlite3_finalize(statement) }
    guard sqlite3_prepare_v2(db, sql, -1, &statement, nil) == SQLITE_OK else { return [] }
    var result: [[String]] = []
    while sqlite3_step(statement) == SQLITE_ROW {
        result.append((0..<sqlite3_column_count(statement)).map { index in
            sqlite3_column_text(statement, index).map { String(cString: $0) } ?? ""
        })
    }
    return result
}

struct LocalUpdate {
    var codex: Reading?
    var previous: [LogEvent] = []
    var limit: String?
    var activities: [Activity] = []
    var claude: Reading?
    var changedClaude = false
    var proxy: Activity?
}

struct LogEvent {
    let time: Date
    let limit: String
    let meters: [Meter]

    static func decode(_ line: Data) -> LogEvent? {
        let prefix = String(decoding: line.prefix(160), as: UTF8.self)
        guard prefix.contains(#""type":"token_count""#), line.count < 65_536,
              let entry = json(line), entry["type"] as? String == "event_msg",
              let payload = entry["payload"] as? Object, payload["type"] as? String == "token_count",
              let limits = payload["rate_limits"] as? Object, let time = date(entry["timestamp"]) else { return nil }
        let meters = Decode.codex(limits)
        if meters.isEmpty { return nil }
        return LogEvent(time: time, limit: limits["limit_id"] as? String ?? "codex", meters: meters)
    }
}

// Isolate the incremental offsets and keep partial JSON lines until the next write.
actor LocalScanner {
    private let root: URL
    private var database: URL?
    private let proxyDatabase = userHome.appendingPathComponent(".cc-switch/cc-switch.db")
    private var offsets: [String: UInt64] = [:]
    private var claudeDate: Date?
    private var lastEvent = Date.distantPast

    init() {
        let path = ProcessInfo.processInfo.environment["CODEX_HOME"]
        root = path.map { URL(fileURLWithPath: $0) } ?? userHome.appendingPathComponent(".codex")
    }

    private func tail(_ url: URL, size: UInt64, previous: inout [LogEvent]) -> LogEvent? {
        var offset = offsets[url.path] ?? 0
        if offset > size { offset = 0 }
        guard size > offset, let file = try? FileHandle(forReadingFrom: url) else { return nil }
        defer { try? file.close() }
        let start = size - min(size - offset, 512 * 1024)
        do {
            try file.seek(toOffset: start)
            guard let bytes = try file.read(upToCount: Int(size - start)),
                  let end = bytes.lastIndex(of: 10) else { return nil }
            offsets[url.path] = start + UInt64(end + 1)
            let events = bytes[..<end].split(separator: 10).compactMap(LogEvent.decode)
            previous.append(contentsOf: events.dropLast())
            return events.last
        } catch { return nil }
    }

    private func codex(_ update: inout LocalUpdate) {
        if database == nil || !FileManager.default.fileExists(atPath: database!.path) {
            database = (try? FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil))?
                .filter { $0.lastPathComponent.range(of: #"^state_[0-9]+\.sqlite$"#, options: .regularExpression) != nil }
                .max { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
        }
        guard let database else { return }
        let threads = rows(database, """
            SELECT rollout_path,model,model_provider,updated_at FROM threads
            WHERE archived = 0 AND model IS NOT NULL AND model != 'codex-auto-review'
            AND source NOT LIKE '%subagent%' AND source NOT LIKE '%guardian%'
            ORDER BY updated_at DESC LIMIT 8
            """)
        let directory = root.appendingPathComponent("sessions").resolvingSymlinksInPath().path + "/"
        var newest: Activity?
        var liveFiles = Set<String>()
        for row in threads {
            guard let model = modelName(row[1]), let time = date(row[3]) else { continue }
            let url = URL(fileURLWithPath: row[0]).resolvingSymlinksInPath()
            guard url.path.hasPrefix(directory), url.pathExtension == "jsonl",
                  let info = try? url.resourceValues(forKeys: [.contentModificationDateKey, .fileSizeKey]) else { continue }
            let modified = info.contentModificationDate ?? time
            let direct = row[2] == "openai" && !model.contains("/") && !model.lowercased().hasPrefix("deepseek")
            if modified > (newest?.time ?? .distantPast) {
                newest = Activity(model: model, time: modified, source: direct ? .codex : nil)
            }
            if !direct || Date().timeIntervalSince(modified) > 300 { continue }
            liveFiles.insert(url.path)
            if let event = tail(url, size: UInt64(info.fileSize ?? 0), previous: &update.previous), event.time > lastEvent,
               Date().timeIntervalSince(event.time) < 300 {
                lastEvent = event.time
                update.limit = event.limit
                update.codex = Reading(source: .codex, meters: event.meters, updated: event.time,
                                       note: event.limit == "codex" ? "Codex 共享额度" : "额度组 · \(event.limit)")
            }
        }
        offsets = offsets.filter { liveFiles.contains($0.key) }
        if let newest { update.activities.append(newest) }
    }

    func scan() -> LocalUpdate {
        var update = LocalUpdate()
        codex(&update)
        let info = try? claudeSnapshot.resourceValues(forKeys: [.contentModificationDateKey])
        if let stamp = info?.contentModificationDate, stamp != claudeDate,
           let data = try? Data(contentsOf: claudeSnapshot), let obj = json(data) {
            claudeDate = stamp
            let (reading, model) = Decode.claude(obj, timestamp: stamp)
            update.changedClaude = true
            update.claude = reading
            if let model { update.activities.append(model) }
        }
        if FileManager.default.fileExists(atPath: proxyDatabase.path),
           let row = rows(proxyDatabase, """
                SELECT model, created_at FROM proxy_request_logs
                WHERE data_source='proxy' ORDER BY created_at DESC LIMIT 1
                """).first,
           let model = modelName(row[0]), let time = date(row[1]),
           Date().timeIntervalSince(time) < 300 {
            update.proxy = Activity(model: model, time: time, source: nil)
        }
        return update
    }
}

enum CodexServer {
    static func fetch(limit: String?) throws -> Reading {
        let locations = [
            "/Applications/ChatGPT.app/Contents/Resources/codex-cli/CodexCLI.app/Contents/MacOS/codex",
            "/Applications/Codex.app/Contents/Resources/codex",
            userHome.appendingPathComponent("Applications/ChatGPT.app/Contents/Resources/codex-cli/CodexCLI.app/Contents/MacOS/codex").path,
            "/opt/homebrew/bin/codex", "/usr/local/bin/codex",
            userHome.appendingPathComponent(".local/bin/codex").path
        ]
        guard let path = locations.first(where: FileManager.default.isExecutableFile(atPath:)) else { throw ReadError.missing }
        let process = Process()
        let input = Pipe()
        let output = Pipe()
        process.executableURL = URL(fileURLWithPath: path)
        process.arguments = ["app-server", "--listen", "stdio://"]
        process.currentDirectoryURL = userHome
        process.standardInput = input
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        try process.run()
        let timeout = DispatchWorkItem {
            if process.isRunning { process.terminate() }
        }
        DispatchQueue.global().asyncAfter(deadline: .now() + 12, execute: timeout)
        defer {
            timeout.cancel()
            try? input.fileHandleForWriting.close()
            if process.isRunning { process.terminate() }
            try? output.fileHandleForReading.close()
        }

        func send(_ message: Object) throws {
            var bytes = try JSONSerialization.data(withJSONObject: message)
            bytes.append(10)
            try input.fileHandleForWriting.write(contentsOf: bytes)
        }
        let client = ["name": "quota_rings", "title": "Quota Rings", "version": "1.0.0"]
        try send(["method": "initialize", "id": 1, "params": ["clientInfo": client]])
        var buffer = Data()
        while buffer.count < 2_000_000 {
            let chunk = output.fileHandleForReading.availableData
            if chunk.isEmpty { throw ReadError.timeout }
            buffer.append(chunk)
            while let newline = buffer.firstIndex(of: 10) {
                let line = buffer[..<newline]
                buffer.removeSubrange(...newline)
                guard let reply = json(line), let id = reply["id"] as? Int else { continue }
                guard let result = reply["result"] as? Object else { throw ReadError.invalid }
                switch id {
                case 1:
                    try send(["method": "initialized", "params": Object()])
                    try send(["method": "account/rateLimits/read", "id": 2, "params": NSNull()])
                case 2: return try Decode.codexResponse(result, limitID: limit)
                default: continue
                }
            }
        }
        throw ReadError.invalid
    }
}
