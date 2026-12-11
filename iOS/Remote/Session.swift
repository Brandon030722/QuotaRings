import Foundation

enum SyncSession {
    static let fm = FileManager.default
    static let library = fm.homeDirectoryForCurrentUser.appendingPathComponent("Library")
    static let folder = library.appendingPathComponent("Application Support/QuotaRings/PhoneRelay")
    static let pairingFile = folder.appendingPathComponent("Link.json")
    static let lastUpdate = folder.appendingPathComponent("LastUpdate")
    static let failure = folder.appendingPathComponent("Failed")
    static let label = "local.quota-rings.phone-relay"
    static let agent = library.appendingPathComponent("LaunchAgents/\(label).plist")
    static let domain = "gui/\(getuid())"

    static func link() throws -> Link {
        let pair = try JSONDecoder().decode(Link.self, from: Data(contentsOf: pairingFile))
        guard pair.secret.count == 32, pair.channel.count == 32, pair.channel.allSatisfy(\.isHexDigit)
        else { throw SyncError.local }
        return pair
    }

    @discardableResult
    static func run(_ path: String, _ arguments: [String]) throws -> Data {
        let process = Process()
        let pipe = Pipe()
        process.executableURL = URL(fileURLWithPath: path)
        process.arguments = arguments
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        try process.run()
        let output = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else { throw SyncError.local }
        return output
    }

    static func read(from resources: URL) throws -> Snapshot {
        do {
            let script = resources.appendingPathComponent("Sync-iPhone.command")
            let data = try run("/bin/zsh", [script.path, "--preview"])
            return try Snapshot.read(data)
        } catch { throw SyncError.noReading }
    }

    static func recordSuccess() throws {
        try Data().write(to: lastUpdate, options: .atomic)
        try? fm.removeItem(at: failure)
    }

    static func send() async throws {
        let pair = try link()
        let data = try read(from: folder)
        guard try link().channel == pair.channel else { return }
        try await Transport.send(data, to: pair)
        if (try? link().channel) == pair.channel { try recordSuccess() }
    }

    static func prepare() throws {
        try fm.createDirectory(at: folder, withIntermediateDirectories: true,
                               attributes: [.posixPermissions: 0o700])
        try fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: folder.path)
        try fm.createDirectory(at: agent.deletingLastPathComponent(), withIntermediateDirectories: true)
        let resources = Bundle.main.resourceURL!
        for name in ["Snapshot.js", "Sync-iPhone.command", "QuotaSender"] {
            let file = folder.appendingPathComponent(name)
            try Data(contentsOf: resources.appendingPathComponent(name)).write(to: file, options: .atomic)
            try fm.setAttributes([.posixPermissions: name == "QuotaSender" ? 0o700 : 0o600], ofItemAtPath: file.path)
        }
    }

    static func start(_ pair: Link) async throws {
        guard !fm.fileExists(atPath: pairingFile.path) else { throw SyncError.local }
        let reading = try read(from: Bundle.main.resourceURL!)
        try prepare()
        try await Transport.send(reading, to: pair)
        let definition: [String: Any] = [
            "Label": label,
            "ProgramArguments": [folder.appendingPathComponent("QuotaSender").path],
            "StartInterval": 600,
            "RunAtLoad": true,
            "ProcessType": "Background",
        ]
        let plist = try PropertyListSerialization.data(fromPropertyList: definition, format: .xml, options: 0)
        do {
            try JSONEncoder().encode(pair).write(to: pairingFile, options: .atomic)
            try fm.setAttributes([.posixPermissions: 0o600], ofItemAtPath: pairingFile.path)
            try recordSuccess()
            try plist.write(to: agent, options: .atomic)
            try run("/bin/launchctl", ["bootstrap", domain, agent.path])
        } catch {
            try? fm.removeItem(at: pairingFile)
            try? fm.removeItem(at: agent)
            throw SyncError.local
        }
    }

    static func stop() throws {
        if fm.fileExists(atPath: pairingFile.path) { try fm.removeItem(at: pairingFile) }
        _ = try? run("/bin/launchctl", ["bootout", domain + "/" + label])
        for url in [agent, lastUpdate, failure] where fm.fileExists(atPath: url.path) {
            try fm.removeItem(at: url)
        }
    }
}
