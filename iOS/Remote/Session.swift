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

    static let relayProfile = Result { try SignedRelay.load(root: folder.deletingLastPathComponent()) }

    private static func publish(_ data: Snapshot, _ pair: Link) async throws -> Delivery {
        if let relay = try relayProfile.get() { return try await relay.send(data, to: pair) }
        return try await Transport.send(data, to: pair)
    }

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

    static func recordSuccess(_ delivery: Delivery) throws {
        try JSONEncoder().encode(delivery).write(to: lastUpdate, options: .atomic)
        try? fm.removeItem(at: failure)
    }

    static func send(automatic: Bool = false) async throws {
        // The desktop refresh button and launchd sender run in separate processes.
        let descriptor = open(folder.path, O_RDONLY)
        guard descriptor >= 0 else { throw SyncError.local }
        defer { close(descriptor) }
        guard flock(descriptor, LOCK_EX | LOCK_NB) == 0 else {
            if automatic { return }
            throw SyncError.busy
        }
        let pair = try link()
        let data = try read(from: folder)
        if automatic, try relayProfile.get() == nil, let previous = try? JSONDecoder().decode(Delivery.self, from: Data(contentsOf: lastUpdate)),
           !previous.shouldSend(try data.fingerprint(), at: Date()) { return }
        guard try link().channel == pair.channel else { return }
        let delivery = try await publish(data, pair)
        if (try? link().channel) == pair.channel { try recordSuccess(delivery) }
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

    static func agentDefinition() throws -> Data {
        let definition: [String: Any] = [
            "Label": label,
            "ProgramArguments": [folder.appendingPathComponent("QuotaSender").path],
            "StartInterval": Delivery.interval,
            "RunAtLoad": true,
            "ProcessType": "Background",
        ]
        return try PropertyListSerialization.data(fromPropertyList: definition, format: .xml, options: 0)
    }

    // Migrate only an existing Quota Rings relay. Never enable a disabled job or create a pairing.
    static func migrateRelay() throws {
        guard fm.fileExists(atPath: agent.path), fm.fileExists(atPath: pairingFile.path) else { return }
        let previous = try Data(contentsOf: agent)
        guard var plist = try PropertyListSerialization.propertyList(from: previous, format: nil) as? [String: Any],
              plist["Label"] as? String == label,
              plist["ProgramArguments"] as? [String] == [folder.appendingPathComponent("QuotaSender").path],
              plist["Disabled"] as? Bool != true,
              let interval = plist["StartInterval"] as? Int else { return }
        let relay = try relayProfile.get()
        guard interval == 600 || (relay != nil && interval == Delivery.interval) else { return }
        let service = domain + "/" + label
        guard (try? run("/bin/launchctl", ["print", service])) != nil else { return }
        _ = try link()
        plist["StartInterval"] = Delivery.interval
        let replacement = try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
        let sender = folder.appendingPathComponent("QuotaSender")
        let previousSender = try Data(contentsOf: sender)
        let newSender = try Data(contentsOf: Bundle.main.resourceURL!.appendingPathComponent("QuotaSender"))
        if interval == Delivery.interval && previousSender == newSender { return }
        func replaceSender(_ data: Data) throws {
            try data.write(to: sender, options: .atomic)
            try fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: sender.path)
        }
        try run("/bin/launchctl", ["bootout", service])
        do {
            try replaceSender(newSender)
            try replacement.write(to: agent, options: .atomic)
            try run("/bin/launchctl", ["bootstrap", domain, agent.path])
        } catch {
            try replaceSender(previousSender)
            try previous.write(to: agent, options: .atomic)
            try run("/bin/launchctl", ["bootstrap", domain, agent.path])
            throw error
        }
    }

    static func start(_ pair: Link) async throws {
        guard !fm.fileExists(atPath: pairingFile.path) else { throw SyncError.local }
        let reading = try read(from: Bundle.main.resourceURL!)
        let plist = try agentDefinition()
        try prepare()
        let delivery = try await publish(reading, pair)
        do {
            try JSONEncoder().encode(pair).write(to: pairingFile, options: .atomic)
            try fm.setAttributes([.posixPermissions: 0o600], ofItemAtPath: pairingFile.path)
            try recordSuccess(delivery)
            try plist.write(to: agent, options: .atomic)
            try run("/bin/launchctl", ["bootstrap", domain, agent.path])
        } catch {
            try? fm.removeItem(at: pairingFile)
            try? fm.removeItem(at: agent)
            if let relay = try? relayProfile.get() { try? await relay.clear(pair) }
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
