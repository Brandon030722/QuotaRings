import Foundation

enum BubbleMode: String, CaseIterable {
    case title, model, off
    var label: String {
        switch self {
        case .title: return "显示对话名"
        case .model: return "仅显示模型"
        case .off: return "关闭提醒"
        }
    }
    static let defaultsKey = "completionBubbles"
    static var current: Self { Self(rawValue: UserDefaults.standard.string(forKey: defaultsKey) ?? "") ?? .title }
}

struct TurnDone: Equatable {
    let source: Source
    let model: String
    let name: String?
    let at: Date
    let key: String

    init(_ source: Source, _ model: String, _ title: String?, _ at: Date, _ id: String) {
        self.source = source
        self.model = model
        self.name = Self.shortName(title)
        self.at = at
        self.key = eventHash(source.rawValue + "/" + id)
    }

    static func shortName(_ raw: String?, limit: Int = 15) -> String? {
        guard let raw else { return nil }
        let title = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !title.isEmpty, title.utf8.count <= 8192, !title.contains(where: { $0.isNewline }),
              title.range(of: #"(?i)://|(?:sk|ghp|gho|github_pat)[-_]|bearer\s|/Users/|\\Users\\|[a-z0-9+/=]{30,}|[[:cntrl:]]|[\x{202A}-\x{202E}\x{2066}-\x{2069}]"#, options: .regularExpression) == nil else { return nil }
        return title.count > limit ? String(title.prefix(limit - 1)).trimmingCharacters(in: .whitespaces) + "…" : title
    }
    var displayModel: String { Self.shortName(model, limit: 32) ?? "当前模型" }
    func text(_ mode: BubbleMode) -> String {
        if mode == .title, let name { return "「\(name)」任务跑完" }
        return displayModel + " 任务跑完"
    }
}

// Never treat an ordinary completed HTTP request, token delta, quota reset or inactive
// timer as a completed conversation. Keep names out of usage storage and mobile snapshots.
struct ConversationChanges {
    var usage: [Source: [UsageEvent]] = [:]
    var finished: [TurnDone] = []
    var recent: Activity?

    mutating func record(_ source: Source, model: String, at: Date, id: String, parts: TokenParts, charge: Money? = nil) {
        guard parts.valid, parts.total > 0 || charge != nil else { return }
        let event = UsageEvent(fingerprint: eventHash(id), day: UsageDates.key(at), model: model, tokens: parts.total,
                               bill: UsageBill(parts: parts, reported: charge, at: Int(at.timeIntervalSince1970)))
        usage[source, default: []].append(event)
    }

    mutating func hub(id: String, summary: Object, steps: [Object], names: [String:String], showNames: Bool) {
        guard Self.isRoot(summary) else { return }
        var latest: Activity?
        for step in steps {
            guard let meta = step["metadata"] as? Object else { continue }
            let info = meta["modelUsage"] as? Object
            let key = meta["generatorModel"] as? String ?? info?["model"] as? String ?? ""
            guard let label = modelName(names[key] ?? modelName(info?["model"]) ?? key),
                  let source = Decode.googleSource(label),
                  let stamp = date(meta["completedAt"] ?? meta["createdAt"] ?? summary["lastModifiedTime"]) else { continue }
            latest = Activity(model: label, time: stamp, source: source)
            if let info, let parts = TokenParts.read(info, inclusive: false),
               let ref = (info["messageId"] ?? info["responseId"] ?? meta["modelApiContentId"] ?? meta["createdAt"]) as? String,
               !ref.isEmpty, step["status"] as? String == "CORTEX_STEP_STATUS_DONE" {
                record(source, model: label, at: stamp, id: id + "/" + ref, parts: parts)
            }
        }
        guard let latest, let source = latest.source else { return }
        if latest.time > (recent?.time ?? .distantPast) { recent = latest }
        guard summary["killed"] as? Bool != true, summary["status"] as? String == "CASCADE_RUN_STATUS_IDLE",
              summary["latestExecutorTerminationReason"] as? String == "EXECUTOR_TERMINATION_REASON_NO_TOOL_CALL",
              let end = steps.last, end["type"] as? String == "CORTEX_STEP_TYPE_PLANNER_RESPONSE",
              end["status"] as? String == "CORTEX_STEP_STATUS_DONE",
              let meta = end["metadata"] as? Object,
              let ref = (meta["executionId"] ?? meta["completedAt"]) as? String, !ref.isEmpty,
              let stamp = date(meta["completedAt"] ?? summary["lastModifiedTime"]) else { return }
        finished.append(TurnDone(source, latest.model, showNames ? summary["summary"] as? String : nil, stamp, id + "/" + ref))
    }

    static func isRoot(_ summary: Object) -> Bool {
        let info = summary["trajectoryMetadata"] as? Object
        return (number(info?["nestingDepth"]) ?? 0) == 0 && info?["parentConversationId"] == nil && info?["subagentSpec"] == nil
    }
}

// One cursor per JSONL file. The cursor retains only offsets, identifiers, a short display title,
// token counters and a model ID. Rollouts can have multi-megabyte tool output between events.
struct ConversationCursor {
    var offset: UInt64 = 0
    var skipping = false
    var model: String?
    var turn: String?
    var previous: TokenParts?
    var claudeTitle: String?
    private var titleLocation: (offset: UInt64, length: Int)?
    private var nested = false
    var pendingClaude: (id: String, model: String, parts: TokenParts)?
    var aborted: String?

    mutating func codex(_ item: Object, session: String, title: String?, fallback: String, into update: inout ConversationChanges) {
        guard let payload = item["payload"] as? Object else { return }
        if item["type"] as? String == "session_meta" {
            nested = (payload["source"] as? Object)?["subagent"] != nil ||
                ["subagent","guardian"].contains(payload["source"] as? String ?? "")
            return
        }
        if nested { return }
        if item["type"] as? String == "turn_context" {
            model = modelName(payload["model"]) ?? model
            turn = payload["turn_id"] as? String ?? turn
            return
        }
        guard item["type"] as? String == "event_msg", let kind = payload["type"] as? String,
              let raw = item["timestamp"] as? String, let stamp = eventDate(raw) else { return }
        let id = payload["turn_id"] as? String ?? turn ?? raw
        let name = model ?? fallback
        switch kind {
        case "task_started", "turn_started":
            turn = id
            model = modelName(payload["model"]) ?? fallback
            aborted = nil
        case "turn_aborted", "task_aborted", "turn_failed", "task_failed":
            aborted = id
        case "task_complete", "turn_completed":
            guard aborted != id, payload["error"] == nil || payload["error"] is NSNull,
                  ["completed","success","succeeded"].contains(payload["status"] as? String ?? "completed") else { return }
            update.finished.append(TurnDone(.codex, name, title, stamp, session + "/" + id))
        case "token_count":
            guard let info = payload["info"] as? Object else { return }
            let current = (info["total_token_usage"] as? Object).flatMap { TokenParts.read($0) }
            let last = (info["last_token_usage"] as? Object).flatMap { TokenParts.read($0) }
            var delta = last
            if let current {
                defer { previous = current }
                if let previous {
                    if current == previous { return }
                    let change = current - previous
                    if change.valid { delta = change }
                } else if last == nil { delta = current }
            }
            guard let delta else { return }
            let event = session + "/" + (current?.key ?? (raw + "/" + delta.key))
            update.record(.codex, model: name, at: stamp, id: event, parts: delta, charge: Money.reported(info))
        default: break
        }
    }

    mutating func claude(_ item: Object, session: String, showNames: Bool, into update: inout ConversationChanges) {
        guard item["isSidechain"] as? Bool != true, let kind = item["type"] as? String else { return }
        if kind == "custom-title" || kind == "ai-title" {
            claudeTitle = showNames ? TurnDone.shortName((item["customTitle"] ?? item["aiTitle"]) as? String) : nil
            return
        }
        guard kind == "assistant", item["isApiErrorMessage"] as? Bool != true,
              let message = item["message"] as? Object, let id = message["id"] as? String, !id.isEmpty,
              let stamp = eventDate(item["timestamp"] as? String ?? "") else { return }
        let model = modelName(message["model"]) ?? (pendingClaude?.id == id ? pendingClaude?.model : nil)
        guard let model, model != "<synthetic>" else { return }
        if let usage = message["usage"] as? Object, let parts = TokenParts.read(usage, inclusive: false) {
            pendingClaude = (id, model, parts)
        }
        guard let reason = message["stop_reason"] as? String else { return }
        if let pendingClaude, pendingClaude.id == id {
            update.record(.claude, model: model, at: stamp, id: session + "/" + id, parts: pendingClaude.parts,
                          charge: Money.reported(item))
            self.pendingClaude = nil
        }
        if reason == "end_turn" || reason == "stop_sequence" {
            update.finished.append(TurnDone(.claude, model, showNames ? claudeTitle : nil, stamp, session + "/" + id))
        }
    }

    private func eventDate(_ text: String) -> Date? {
        (try? Date.ISO8601FormatStyle(includingFractionalSeconds: text.contains(".")).parse(text)) ?? date(text)
    }

    mutating func read(_ url: URL, size: UInt64, session: String, codexModel: String?, title: String?,
                       showNames: Bool, into changes: inout ConversationChanges) {
        if !showNames { claudeTitle = nil }
        if size < offset { self = Self() }
        guard size > offset, let file = try? FileHandle(forReadingFrom: url) else { return }
        defer { try? file.close() }
        if showNames, claudeTitle == nil, let at = titleLocation,
           (try? file.seek(toOffset: at.offset)) != nil, let data = try? file.read(upToCount: at.length),
           let item = json(data), ["custom-title", "ai-title"].contains(item["type"] as? String ?? "") {
            claudeTitle = TurnDone.shortName((item["customTitle"] ?? item["aiTitle"]) as? String)
        }
        // Process whole lines. Never advance past an incomplete final event.
        var balance: UInt64 = 64 * 1024 * 1024
        while offset < size && balance > 0 {
            let length = min(size - offset, 2 * 1024 * 1024)
            guard (try? file.seek(toOffset: offset)) != nil, let data = try? file.read(upToCount: Int(length)),
                  !data.isEmpty else { break }
            var processed = 0
            data.withUnsafeBytes { bytes in
                guard let start = bytes.baseAddress else { return }
                while processed < bytes.count,
                      let lf = memchr(start.advanced(by: processed), 10, bytes.count - processed) {
                    let end = start.distance(to: lf)
                    let index = processed
                    processed = end + 1
                    if skipping { skipping = false; continue }
                    let n = end - index
                    if n <= 0 { continue }
                    if codexModel != nil {
                        let prefix = String(decoding: bytes[index..<min(end,index + 320)], as: UTF8.self)
                        if !prefix.contains("\"turn_context\"") && !prefix.contains("\"event_msg\"") && !prefix.contains("\"session_meta\"") { continue }
                        if prefix.contains("\"event_msg\"") && !["token_count","task_complete","turn_completed","turn_aborted","task_started","turn_started","task_aborted","turn_failed","task_failed"].contains(where: prefix.contains) { continue }
                    }
                    guard let item = json(Data(bytes: start.advanced(by: index), count: n)) else { continue }
                    if let codexModel { codex(item, session: session, title: showNames ? title : nil, fallback: codexModel, into: &changes) }
                    else {
                        // Claude metadata can be longer than a kilobyte before the type field.
                        if item["isSidechain"] as? Bool != true,
                           ["custom-title", "ai-title"].contains(item["type"] as? String ?? "") {
                            titleLocation = (offset + UInt64(index), n)
                        }
                        claude(item, session: session, showNames: showNames, into: &changes)
                    }
                }
            }
            if processed == 0 {
                if data.count < 2 * 1024 * 1024 { break }
                skipping = true
                processed = data.count
            }
            offset += UInt64(processed)
            balance -= min(balance,UInt64(processed))
        }
    }
}

actor ConversationScanner {
    let root: URL
    let projects: URL
    private var cursors = [String: ConversationCursor]()
    private var claudeFiles: [URL] = []
    private var rolloutFiles: [URL] = []
    private var lastList = Date.distantPast

    init(home: URL = userHome, env: [String:String] = ProcessInfo.processInfo.environment) {
        root = env["CODEX_HOME"].map { URL(fileURLWithPath: $0) } ?? home.appendingPathComponent(".codex")
        let base = env["CLAUDE_CONFIG_DIR"].map { URL(fileURLWithPath: $0) } ?? home.appendingPathComponent(".claude")
        projects = base.appendingPathComponent("projects")
    }

    func scan(showNames: Bool, now: Date = Date()) -> ConversationChanges {
        var result = ConversationChanges()
        let fm = FileManager.default
        let since = now.addingTimeInterval(-30 * 86400)
        var files = Set<String>()
        func visit(_ file: URL, inside folder: String, model: String?, title: String?) {
            let url = file.resolvingSymlinksInPath()
            guard url.path.hasPrefix(folder), url.pathExtension == "jsonl",
                  let info = try? url.resourceValues(forKeys:[.fileSizeKey,.contentModificationDateKey,.isRegularFileKey]),
                  info.isRegularFile == true, let size = info.fileSize, let changed = info.contentModificationDate,
                  changed > since else { return }
            files.insert(url.path)
            let key = url.deletingPathExtension().lastPathComponent
            cursors[url.path, default: ConversationCursor()].read(url, size: UInt64(size), session: key, codexModel: model,
                                                                   title: title, showNames: showNames, into: &result)
        }

        let sessionFolder = root.appendingPathComponent("sessions").resolvingSymlinksInPath()
        let sessions = sessionFolder.path + "/"
        let db = (try? fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil))?
            .filter { $0.lastPathComponent.range(of: #"^state_[0-9]+\.sqlite$"#, options: .regularExpression) != nil }
            .max { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
        if let db {
            let fields = Set(rows(db, "PRAGMA table_info(threads)").map { $0[1] })
            let title = showNames && fields.contains("title") ? (fields.contains("name") ?
                "substr(COALESCE(NULLIF(name,''),title),1,181)" : "substr(title,1,181)") : "''"
            let threads = rows(db, """
                SELECT rollout_path,model,\(title) FROM threads WHERE archived=0 AND updated_at >= \(Int(since.timeIntervalSince1970))
                AND model IS NOT NULL AND model != 'codex-auto-review' AND source NOT LIKE '%subagent%' AND source NOT LIKE '%guardian%'
                ORDER BY updated_at DESC LIMIT 128
                """)
            for row in threads {
                guard let model = modelName(row[1]) else { continue }
                visit(URL(fileURLWithPath: row[0]), inside:sessions, model:model, title:row[2])
            }
        }
        if now.timeIntervalSince(lastList) >= 5 {
            lastList = now
            rolloutFiles.removeAll(keepingCapacity: true)
            if db == nil, let walk = fm.enumerator(at: sessionFolder, includingPropertiesForKeys: [.contentModificationDateKey],
                                                    options: [.skipsHiddenFiles, .skipsPackageDescendants]) {
                for case let log as URL in walk where log.lastPathComponent.hasPrefix("rollout-") && log.pathExtension == "jsonl" {
                    if let values = try? log.resourceValues(forKeys: [.contentModificationDateKey]),
                       let modified = values.contentModificationDate, modified >= since { rolloutFiles.append(log) }
                }
            }
            let dirs = (try? fm.contentsOfDirectory(at: projects, includingPropertiesForKeys: [.isSymbolicLinkKey])) ?? []
            claudeFiles.removeAll(keepingCapacity: true)
            for dir in dirs {
                guard let attr = try? dir.resourceValues(forKeys: [.isSymbolicLinkKey]), attr.isSymbolicLink == false,
                      let logs = try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: [.contentModificationDateKey]) else { continue }
                for log in logs where log.pathExtension == "jsonl" {
                    if let values = try? log.resourceValues(forKeys: [.contentModificationDateKey]),
                       let modified = values.contentModificationDate, modified >= since { claudeFiles.append(log) }
                }
            }
        }
        if db == nil {
            for file in rolloutFiles { visit(file, inside:sessions, model:"Codex", title:nil) }
        }
        let folder = projects.resolvingSymlinksInPath().path + "/"
        for file in claudeFiles { visit(file, inside:folder, model:nil, title:nil) }
        cursors = cursors.filter { files.contains($0.key) }
        for key in result.usage.keys { result.usage[key]?.removeAll { ($0.bill?.at ?? 0) < Int(since.timeIntervalSince1970) } }
        result.finished.removeAll { now.timeIntervalSince($0.at) > 90 }
        return result
    }
}

struct CompletionFilter {
    let launched: Date
    private var seen: [String: Date] = [:]
    init(launched: Date = Date()) { self.launched = launched }
    mutating func take(_ events: [TurnDone], now: Date = Date()) -> [TurnDone] {
        seen = seen.filter { now.timeIntervalSince($0.value) <= 180 }
        return events.sorted { $0.at < $1.at }.filter { e in
            guard e.at >= launched, now.timeIntervalSince(e.at) <= 90, e.at <= now.addingTimeInterval(5),
                  seen[e.key] == nil else { return false }
            seen[e.key] = now
            return true
        }
    }
}
