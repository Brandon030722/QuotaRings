import AppKit

@main
struct QuotaRings {
    @MainActor static func main() {
        if CommandLine.arguments.contains("--claude-status") {
            do { try ClaudeBridge.receive() }
            catch { exit(1) }
            return
        }
        signal(SIGPIPE, SIG_IGN)
        let application = NSApplication.shared
        let delegate = App()
        application.delegate = delegate
        withExtendedLifetime(delegate) { application.run() }
    }
}
