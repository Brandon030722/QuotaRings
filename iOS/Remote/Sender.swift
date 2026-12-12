import Foundation

@main
enum Sender {
    static func main() async {
        guard FileManager.default.fileExists(atPath: SyncSession.agent.path) else { return }
        do {
            try await SyncSession.send(automatic: true)
        } catch {
            if (try? SyncSession.link()) != nil {
                try? Data().write(to: SyncSession.failure, options: .atomic)
            }
            exit(1)
        }
    }
}
