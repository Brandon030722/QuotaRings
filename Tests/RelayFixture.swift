import Foundation

// This binary has no access to the desktop reader. Live mode only sends generated values.
@main enum RelayFixture {
    static func checkSchedule() throws {
        func fingerprint(_ level: Double, time: Int) throws -> Data {
            let ring = Snapshot.Ring(icon: "codex", level: level, time: time, reset: nil, amount: nil, unit: nil)
            return try Snapshot(version: 1, rings: Array(repeating: ring, count: 4), sent: time).fingerprint()
        }

        let start = Date(timeIntervalSince1970: 1_800_000_000)
        let first = try fingerprint(0.84, time: 1000)
        let same = try fingerprint(0.84, time: 1300)
        let changed = try fingerprint(0.83, time: 1300)
        let delivery = Delivery(fingerprint: first, sent: start, budget: nil)
        precondition(Delivery.interval == 300 && first == same && first != changed)
        precondition(!delivery.shouldSend(changed, at: start.addingTimeInterval(120)))
        precondition(delivery.shouldSend(changed, at: start.addingTimeInterval(300)))
        precondition(!delivery.shouldSend(same, at: start.addingTimeInterval(300)))
        precondition(delivery.shouldSend(same, at: start.addingTimeInterval(600)))

        let header = #""requests";r=100;t=60, "messages";r=7;t=1800"#
        let budget = Delivery.Budget(header: header, now: start)
        let limited = Delivery(fingerprint: first, sent: start, budget: budget)
        precondition(budget?.remaining == 7)
        precondition(!limited.shouldSend(changed, at: start.addingTimeInterval(300)))
        precondition(limited.shouldSend(changed, at: start.addingTimeInterval(900)))

        // Even with a changed reading every tick, preserve five messages for manual use.
        var last: Delivery?
        var count = 0
        for offset in stride(from: 0, to: 86400, by: Delivery.interval) {
            let now = start.addingTimeInterval(TimeInterval(offset))
            let next = Data(String(offset).utf8)
            if let last, !last.shouldSend(next, at: now) { continue }
            count += 1
            let header = "\"messages\";r=\(250 - count);t=\(86400 - offset)"
            last = Delivery(fingerprint: next, sent: now, budget: .init(header: header, now: now))
        }
        precondition((240...245).contains(count))
        let reserve = Delivery(fingerprint: first, sent: start, budget: .init(header: "\"messages\";r=5;t=700", now: start))
        precondition(!reserve.shouldSend(changed, at: start.addingTimeInterval(600)))
        precondition(reserve.shouldSend(changed, at: start.addingTimeInterval(700)))
    }

    static func main() async {
        do {
            try checkSchedule()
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
