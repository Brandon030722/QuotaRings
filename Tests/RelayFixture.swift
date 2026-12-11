import Foundation

// This binary has no access to the desktop reader. Live mode only sends generated values.
@main enum RelayFixture {
    static func main() async {
        do {
            let link = Link()
            let challenge = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
            let now = Int(Date().timeIntervalSince1970)
            let raw = """
            {"version":1,"private":"discard","rings":[
              {"icon":"codex","level":0.84,"time":\(now),"model":"discard"},
              {"icon":"gemini","level":0.96,"time":\(now)},
              {"icon":"partner","level":0.65,"time":\(now)},
              {"icon":"gateway","level":0.73,"time":\(now)}]}
            """
            let sample = try Snapshot.read(Data(raw.utf8))
            let sanitized = try JSONEncoder().encode(sample)
            precondition(!String(decoding: sanitized, as: UTF8.self).contains("discard"))
            var message = try sample.encrypted(using: link)
            if CommandLine.arguments.contains("--live") {
                var request = URLRequest(url: link.joinAddress, timeoutInterval: 10)
                request.httpMethod = "POST"
                request.httpBody = Data(("join1." + challenge).utf8)
                request.setValue("text/plain", forHTTPHeaderField: "Content-Type")
                request.setValue("no", forHTTPHeaderField: "Firebase")
                let (_, response) = try await URLSession.shared.data(for: request)
                guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw SyncError.server }
                guard try await Transport.joined(link, challenge: challenge),
                      try await !Transport.joined(link, challenge: String(challenge.reversed())) else {
                    throw SyncError.server
                }
                try await Transport.send(sample, to: link)
                guard let result = try await Transport.latest(at: link.address),
                      let received = result["message"] as? String else { throw SyncError.server }
                message = received
            }
            let key = String(link.pairing.split(separator: "=").last!)
            let fixture = ["link": key, "challenge": challenge, "message": message]
            FileHandle.standardOutput.write(try JSONEncoder().encode(fixture))
        } catch {
            FileHandle.standardError.write(Data("Synthetic relay check failed: \(error.localizedDescription)\n".utf8))
            exit(1)
        }
    }
}
