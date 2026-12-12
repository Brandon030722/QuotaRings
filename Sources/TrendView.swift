import SwiftUI

struct TrendView: View {
    let points: [QuotaPoint]
    let name: String
    let balance: Balance?
    @State private var pointer: CGFloat?
    @State private var hours = 24
    private let green = Color(red: 0.31, green: 0.91, blue: 0.56)
    private let muted = Color.white.opacity(0.65)

    private static let clock: DateFormatter = {
        let format = DateFormatter()
        format.dateFormat = "HH:mm:ss"
        return format
    }()
    private static let dateTime: DateFormatter = {
        let format = DateFormatter()
        format.dateFormat = "MM/dd HH:mm"
        return format
    }()
    private var format: DateFormatter { hours > 24 ? Self.dateTime : Self.clock }

    private func text(_ n: Double) -> String {
        if let balance { return balance.symbol + String(format: "%.2f", n) }
        return String(format: "%.2f%%", n)
    }

    var body: some View {
        let visible = points.filter { $0.time >= Date().addingTimeInterval(-Double(hours * 3600)) }
        VStack(spacing: 8) {
            HStack(spacing: 5) {
                Text(balance?.currency ?? name).foregroundStyle(muted).lineLimit(1)
                Spacer()
                ForEach([1, 6, 24, 168, 720], id: \.self) { value in
                    Button {
                        hours = value
                        pointer = nil
                    } label: {
                        Text(value > 24 ? "\(value / 24)d" : "\(value)h").frame(width: 34, height: 21)
                            .background(.white.opacity(hours == value ? 0.15 : 0.001), in: Capsule())
                            .contentShape(Capsule())
                    }.buttonStyle(.plain).help("最近 \(value) 小时")
                }
            }
            if visible.count > 1, let first = visible.first, let last = visible.last {
                let selected = nearest(visible, first: first, last: last)
                HStack {
                    Text(format.string(from: selected.time)).foregroundStyle(muted)
                    Text(text(selected.remaining)).foregroundStyle(green).fontWeight(.semibold)
                    Spacer()
                    Text("\(visible.count) 次采样").foregroundStyle(muted)
                }.monospacedDigit()
                plot(visible, first: first, last: last, selected: selected)
                HStack {
                    Text(format.string(from: first.time))
                    Spacer()
                    Text(format.string(from: last.time))
                }.font(.system(size: 10.5)).foregroundStyle(muted).monospacedDigit()
            } else {
                Spacer()
                Image(systemName: "chart.xyaxis.line").font(.system(size: 21)).foregroundStyle(green)
                Text(visible.isEmpty ? "这段时间暂无读数" : "已记录第一个读数，等待下一次采样")
                    .foregroundStyle(muted)
                Spacer()
            }
        }
        .font(.system(size: 12))
        .frame(height: 154)
        .onChange(of: name) { _, _ in pointer = nil }
    }

    private func nearest(_ data: [QuotaPoint], first: QuotaPoint, last: QuotaPoint) -> QuotaPoint {
        guard let pointer else { return last }
        let target = first.time.addingTimeInterval(last.time.timeIntervalSince(first.time) * pointer)
        var lo = 0
        var hi = data.count - 1
        while lo < hi {
            let mid = lo + (hi - lo) / 2
            if data[mid].time < target { lo = mid + 1 }
            else { hi = mid }
        }
        if lo == 0 { return first }
        return target.timeIntervalSince(data[lo - 1].time) < data[lo].time.timeIntervalSince(target) ? data[lo - 1] : data[lo]
    }

    private func plot(_ data: [QuotaPoint], first: QuotaPoint, last: QuotaPoint, selected: QuotaPoint) -> some View {
        let low = (data.map(\.remaining).min() ?? 0) - 1
        let high = (data.map(\.remaining).max() ?? 100) + 1
        let floor = balance == nil ? max(0, low) : low
        let ceiling = balance == nil ? min(100, high) : high
        let span = max(0.001, last.time.timeIntervalSince(first.time))
        return GeometryReader { proxy in
            Canvas { context, size in
                let width = size.width - 10
                func position(_ point: QuotaPoint) -> CGPoint {
                    let x = 5 + width * point.time.timeIntervalSince(first.time) / span
                    let y = 6 + (size.height - 12) * (ceiling - point.remaining) / (ceiling - floor)
                    return CGPoint(x: x, y: y)
                }
                for y in [6, size.height / 2, size.height - 6] {
                    var axis = Path()
                    axis.move(to: CGPoint(x: 5, y: y))
                    axis.addLine(to: CGPoint(x: size.width - 5, y: y))
                    context.stroke(axis, with: .color(.white.opacity(0.12)), style: StrokeStyle(lineWidth: 0.8, dash: [3, 4]))
                }
                var line = Path()
                line.move(to: position(first))
                var previous = first
                for point in data.dropFirst() {
                    let next = position(point)
                    if point.time.timeIntervalSince(previous.time) > 300 {
                        line.move(to: next)
                    } else {
                        line.addLine(to: CGPoint(x: next.x, y: position(previous).y))
                        line.addLine(to: next)
                    }
                    previous = point
                }
                context.stroke(line, with: .color(green), style: StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round))
                if data.count <= 60 {
                    for point in data {
                        let pos = position(point)
                        context.fill(Path(ellipseIn: CGRect(x: pos.x - 1.6, y: pos.y - 1.6, width: 3.2, height: 3.2)), with: .color(green))
                    }
                }
                let pos = position(selected)
                var cursor = Path()
                cursor.move(to: CGPoint(x: pos.x, y: 0))
                cursor.addLine(to: CGPoint(x: pos.x, y: size.height))
                context.stroke(cursor, with: .color(.white.opacity(0.4)), lineWidth: 1)
                context.fill(Path(ellipseIn: CGRect(x: pos.x - 4, y: pos.y - 4, width: 8, height: 8)), with: .color(.white))
            }
            .contentShape(Rectangle())
            .onContinuousHover { phase in
                switch phase {
                case .active(let point): pointer = max(0, min(1, (point.x - 5) / max(1, proxy.size.width - 10)))
                case .ended: pointer = nil
                }
            }
            .gesture(DragGesture(minimumDistance: 0).onChanged { value in
                pointer = max(0, min(1, (value.location.x - 5) / max(1, proxy.size.width - 10)))
            })
            .accessibilityLabel("剩余额度变化")
            .accessibilityValue("\(format.string(from: selected.time))，\(text(selected.remaining))")
        }.frame(height: 69)
    }
}

struct DailyView: View {
    let days: [UsageDay]
    let open: (String) -> Void
    @State private var highlighted: String?
    private let accent = Color(red: 0.32, green: 0.91, blue: 0.59)

    var body: some View {
        let selected = days.first { $0.date == highlighted } ?? days.last
        let peak = max(1, days.map(\.tokens).max() ?? 1)
        VStack(alignment: .leading, spacing: 10) {
            if let selected {
                HStack {
                    Text(selected.date).foregroundStyle(.secondary)
                    Spacer()
                    Text("\(selected.tokens.formatted()) Token").foregroundStyle(accent).fontWeight(.medium)
                    if let requests = selected.requests { Text("· \(requests) 次").foregroundStyle(.secondary) }
                }.monospacedDigit()
                HStack(alignment: .bottom, spacing: days.count > 20 ? 2 : 4) {
                    ForEach(days, id: \.date) { day in
                        Button { open(day.date) } label: {
                            RoundedRectangle(cornerRadius: 3)
                                .fill(accent.opacity(day.date == selected.date ? 1 : 0.44))
                                .frame(height: max(2, 87 * CGFloat(day.tokens) / CGFloat(peak)))
                                .frame(maxWidth: .infinity, minHeight: 90, alignment: .bottom)
                                .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .onHover { over in if over { highlighted = day.date } }
                        .accessibilityLabel("\(day.date) · \(day.tokens) Token，查看模型明细")
                    }
                }.frame(height: 90)
                HStack {
                    Text(String(days.first?.date.suffix(5) ?? ""))
                    Spacer()
                    Text("\(days.count) 天有记录 · 点柱子查看模型")
                    Spacer()
                    Text(String(days.last?.date.suffix(5) ?? ""))
                }.foregroundStyle(.secondary).font(.system(size: 10.5))
            }
        }.frame(height: 154).font(.system(size: 12))
    }
}

struct ModelDayView: View {
    let day: UsageDay
    let detail: DayBreakdown
    private let accent = Color(red: 0.32, green: 0.91, blue: 0.59)

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text(day.loggedOnly ? "已记录" : "当日合计").foregroundStyle(.secondary)
                Spacer()
                Text("\(day.tokens.formatted()) Token").foregroundStyle(accent).fontWeight(.semibold)
                if let count = day.requests { Text("· \(count.formatted()) 次") }
            }
            if let price = day.reported {
                Text("当日花费 · " + price.text).fontWeight(.medium)
            } else if !detail.rows.isEmpty {
                Text(detail.spend.label(detail.requests, partial: day.loggedOnly || day.tokens != detail.tokens || day.requests.map { $0 != detail.requests } == true, compact: true))
                    .fontWeight(.medium).lineLimit(1).minimumScaleFactor(0.75)
            }
            if detail.rows.isEmpty {
                Spacer()
                Text(detail.status(for: day)).foregroundStyle(.secondary).frame(maxWidth: .infinity)
                Spacer()
            } else {
                HStack {
                    Text("模型")
                    Spacer()
                    Text("Token").frame(width: 95, alignment: .trailing)
                    Text("调用").frame(width: 56, alignment: .trailing)
                }.foregroundStyle(.secondary).font(.caption)
                ScrollView {
                    VStack(spacing: 8) {
                        ForEach(detail.rows, id: \.model) { row in
                            VStack(alignment: .leading, spacing: 5) {
                                HStack {
                                    Text(row.model).lineLimit(1).truncationMode(.middle).help(row.model)
                                    Spacer(minLength: 2)
                                    Text(row.tokens.formatted()).frame(width: 95, alignment: .trailing)
                                    Text("\(row.requests.formatted()) 次").frame(width: 56, alignment: .trailing)
                                }
                                Text(row.spend.label(row.requests)).font(.caption).foregroundStyle(.secondary)
                                GeometryReader { area in
                                    Capsule().fill(.white.opacity(0.09))
                                    Capsule().fill(accent.opacity(0.85))
                                        .frame(width: area.size.width * CGFloat(row.tokens) / CGFloat(max(1, detail.tokens)))
                                }.frame(height: 3)
                            }
                        }
                    }.padding(.bottom, 3)
                }
                Text(detail.status(for: day)).font(.caption)
                    .foregroundStyle(day.loggedOnly || detail.local || day.requests != detail.requests || day.tokens != detail.tokens
                                     ? Color.orange : accent)
            }
        }
        .font(.system(size: 12)).monospacedDigit().frame(height: 204)
    }
}
