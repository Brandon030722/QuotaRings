import Foundation

enum ClaudeBridge {
    static let settings = userHome.appendingPathComponent(".claude/settings.json")

    static var command: String {
        let executable = Bundle.main.executableURL!.path.replacingOccurrences(of: "'", with: "'\\''")
        return "'\(executable)' --claude-status"
    }

    static var connected: Bool {
        guard let bytes = try? Data(contentsOf: settings), let object = json(bytes),
              let line = object["statusLine"] as? Object else { return false }
        return line["command"] as? String == command
    }

    static func configure(enabled: Bool) throws {
        let exists = FileManager.default.fileExists(atPath: settings.path)
        let old = exists ? try Data(contentsOf: settings) : Data("{}".utf8)
        guard var object = json(old) else { throw ReadError.invalid }
        if let current = object["statusLine"] {
            guard (current as? Object)?["command"] as? String == command else { throw ReadError.occupied }
        }
        if enabled {
            object["statusLine"] = ["type": "command", "command": command]
        } else {
            object.removeValue(forKey: "statusLine")
        }
        let dir = settings.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let updated = try JSONSerialization.data(withJSONObject: object, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes])
        if exists {
            let attributes = try FileManager.default.attributesOfItem(atPath: settings.path)
            guard attributes[.type] as? FileAttributeType == .typeRegular,
                  try Data(contentsOf: settings) == old else { throw ReadError.invalid }
        } else if FileManager.default.fileExists(atPath: settings.path) { throw ReadError.invalid }
        try updated.write(to: settings, options: .atomic)
        try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: settings.path)
        if !enabled { try? FileManager.default.removeItem(at: claudeSnapshot) }
    }

    static func filtered(_ input: Object) -> Object {
        let model = input["model"] as? Object ?? [:]
        var safe = Object()
        if let label = modelName(model["display_name"]) ?? modelName(model["id"]) {
            safe["model"] = ["display_name": label]
        }
        var meters = Object()
        let limits = input["rate_limits"] as? Object ?? [:]
        for key in ["five_hour", "seven_day"] {
            guard let item = limits[key] as? Object, let used = number(item["used_percentage"]),
                  (0...100).contains(used) else { continue }
            var entry = ["used_percentage": used]
            entry["resets_at"] = number(item["resets_at"])
            meters[key] = entry
        }
        safe["rate_limits"] = meters
        return safe
    }

    static func receive() throws {
        let bytes = FileHandle.standardInput.readDataToEndOfFile()
        guard let value = json(bytes) else { throw ReadError.invalid }
        let safe = filtered(value)
        try FileManager.default.createDirectory(at: support, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        try JSONSerialization.data(withJSONObject: safe).write(to: claudeSnapshot, options: .atomic)
        try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: claudeSnapshot.path)
        let (reading, activity) = Decode.claude(safe)
        let summary = reading?.meters.map { "\($0.name) 剩余 \($0.text)" } ?? []
        print(([activity?.model ?? "Claude Code"] + summary).joined(separator: " · "))
    }
}
