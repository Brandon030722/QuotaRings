import Foundation

@main
enum Sender {
    static func main() async {
        guard FileManager.default.fileExists(atPath: SyncSession.agent.path) else { return }
        if let date = try? SyncSession.lastUpdate.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate,
           Date().timeIntervalSince(date) < 480 { return }
        do {
            try await SyncSession.send()
        } catch {
            if (try? SyncSession.link()) != nil {
                try? Data().write(to: SyncSession.failure, options: .atomic)
            }
            exit(1)
        }
    }
}
