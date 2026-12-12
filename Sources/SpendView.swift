import SwiftUI

private let mint = Color(red: 0.41, green: 0.92, blue: 0.65)

struct SpendPeriod {
    let details: DayBreakdown
    let title: String
    let totals: String
    let partial: Bool
    let hasRecords: Bool

    init(_ data: DetailData, range: Int) {
        let end = data.today
        let start = UsageDates.first(end, range)
        let days = data.daily.filter { $0.date >= start && $0.date <= end }
        let groups = data.breakdowns.filter { $0.key >= start && $0.key <= end }
        details = DayBreakdown.merge(Array(groups.values))
        var sum = Spend()
        var missing = false, incomplete = false
        for day in days {
            let group = groups[day.date] ?? DayBreakdown()
            let gaps = day.loggedOnly || day.tokens != group.tokens || day.requests.map { $0 != group.requests } == true ||
                group.requests > group.spend.priced
            incomplete = incomplete || gaps
            if let amount = day.reported {
                sum.add(amount)
            } else {
                missing = missing || gaps
                sum.merge(group.spend)
            }
        }
        partial = incomplete
        hasRecords = !days.isEmpty
        title = days.isEmpty ? "暂无用量" : sum.label(sum.priced, partial: missing, compact: true)
        totals = sum.label(sum.priced, partial: missing)
    }
}

struct SpendStrip: View {
    let data: DetailData
    let open: () -> Void
    @State private var hover = false

    var body: some View {
        let summary = SpendPeriod(data, range: 1)
        Button(action: open) {
            HStack(spacing: 7) {
                Image(systemName: "chart.bar.xaxis").foregroundStyle(mint)
                Text("今日花费").fontWeight(.medium)
                Spacer(minLength: 0)
                Text(summary.title).foregroundStyle(summary.hasRecords ? Color.white : .white.opacity(0.65))
                    .monospacedDigit().lineLimit(1).minimumScaleFactor(0.75)
                Image(systemName: "chevron.right").font(.system(size: 10, weight: .semibold)).foregroundStyle(.secondary)
            }.font(.system(size: 12)).padding(.horizontal, 11).frame(height: 34)
                .background(.white.opacity(hover ? 0.135 : 0.073), in: RoundedRectangle(cornerRadius: 11))
                .contentShape(Rectangle())
        }.buttonStyle(.plain).help("查看各模型的用量、花费和单价").onHover { hover = $0 }
    }
}

struct SpendView: View {
    let data: DetailData
    @Binding var range: Int
    let edit: (String) -> Void

    private var explanation: String {
        if data.source.isGateway { return "网关只提供汇总时，无法逐个模型分摊。" }
        if data.source == .deepseek || data.source == .openRouter { return "余额无法推算单个模型的花费。可查看带调用明细的网关。" }
        return "有本机 Token 记录后显示花费。订阅额度百分比无法换算金额。"
    }

    var body: some View {
        let summary = SpendPeriod(data, range: range)
        VStack(alignment: .leading, spacing: 7) {
            Picker("统计周期", selection: $range) {
                Text("今天").tag(1)
                Text("近 7 天").tag(7)
                Text("近 30 天").tag(30)
            }.labelsHidden().pickerStyle(.segmented).frame(maxWidth: .infinity)
            ScrollView {
                VStack(alignment: .leading, spacing: 6) {
                    Text(summary.hasRecords ? summary.totals : "本期暂无用量")
                        .font(.system(size: 16, weight: .semibold, design: .rounded)).foregroundStyle(mint)
                        .frame(maxWidth: .infinity, alignment: .leading).fixedSize(horizontal: false, vertical: true)
                    if summary.details.rows.isEmpty {
                        Text(explanation).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                        if let recent = data.activity {
                            Button("设置 " + recent.model + " 单价") { edit(recent.model) }.buttonStyle(.bordered)
                        }
                    } else {
                        if summary.partial {
                            Text("明细不全或有模型待计价，金额可能与汇总不同。").foregroundStyle(.orange)
                                .font(.caption).fixedSize(horizontal: false, vertical: true)
                        }
                        ForEach(summary.details.rows, id: \.model) { row in
                            SpendRow(row: row, customized: data.customRates[row.model.lowercased()] != nil) { edit(row.model) }
                        }
                    }
                }.padding(.trailing, 4).padding(.bottom, 4)
            }.id(range)
            Text("估算仅作参考 · 同一调用在不同圆环可能重复出现")
                .font(.system(size: 10.5)).foregroundStyle(.secondary).lineLimit(1).minimumScaleFactor(0.8)
        }.frame(height: 204).font(.system(size: 12))
    }
}

private struct SpendRow: View {
    let row: ModelUsage
    let customized: Bool
    let edit: () -> Void
    @State private var expand = false

    var body: some View {
        VStack(alignment: .leading, spacing: 3) {
            Divider()
            HStack(spacing: 6) {
                Button { expand.toggle() } label: {
                    HStack(spacing: 5) {
                        Image(systemName: expand ? "chevron.down" : "chevron.right").font(.caption2)
                        Text(row.model).fontWeight(.semibold).lineLimit(1).truncationMode(.middle)
                    }.contentShape(Rectangle())
                }.buttonStyle(.plain).help(row.model + " · 查看 Token 明细")
                Spacer(minLength: 2)
                Button(customized ? "编辑单价" : "设单价", action: edit)
                    .buttonStyle(.bordered).controlSize(.small).accessibilityLabel("设置 " + row.model + " 单价")
            }
            let amount = Text(row.spend.label(row.requests)).foregroundStyle(row.spend.priced > 0 ? .white : .orange)
                .monospacedDigit()
            let usage = Text("\(row.tokens.formatted()) Token · \(row.requests.formatted()) 次调用")
                .font(.caption).foregroundStyle(.secondary)
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 8) {
                    amount.fixedSize()
                    Spacer(minLength: 0)
                    usage.fixedSize()
                }
                VStack(alignment: .leading, spacing: 2) {
                    amount.fixedSize(horizontal: false, vertical: true)
                    usage
                }
            }
            if expand {
                if let p = row.spend.parts {
                    Text("普通输入 \(p.input.formatted()) · 输出 \(p.output.formatted())\n缓存读取 \(p.cached.formatted()) · 写入 \(p.written.formatted())")
                        .font(.caption).monospacedDigit().fixedSize(horizontal: false, vertical: true)
                }
                if row.spend.splitCount != row.requests {
                    Text("部分记录仅有总量。四项单价填成相同值可按总量估算。")
                        .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                }
            }
        }
    }
}

struct RateEditor: View {
    let name: String
    let custom: ModelRate?
    let save: (ModelRate?) -> Void
    @State private var unit: String
    @State private var fields: [String]
    private let names = ["输入", "输出", "缓存读", "缓存写"]
    init(name: String, custom: ModelRate?, save: @escaping (ModelRate?) -> Void) {
        self.name = name
        self.custom = custom
        self.save = save
        let rate = custom ?? ModelRate.catalog[ModelRate.canonical(name)]
        _unit = State(initialValue: rate?.currency ?? "USD")
        _fields = State(initialValue: [rate?.input, rate?.output, rate?.cached, rate?.written].map { n in
            n.map { String(format: "%.10g", $0) } ?? ""
        })
    }
    private var value: ModelRate? {
        let clean = fields.map { $0.trimmingCharacters(in: .whitespaces).replacingOccurrences(of: "，", with: ".") }
        guard let input = Double(clean[0]), let output = Double(clean[1]),
              let read = clean[2].isEmpty ? input : Double(clean[2]),
              let write = clean[3].isEmpty ? input : Double(clean[3]) else { return nil }
        let rate = ModelRate(currency: unit, input: input, output: output, cached: read, written: write)
        return rate.valid ? rate : nil
    }
    private func field(_ i: Int) -> some View {
        HStack(spacing: 4) {
            Text(names[i]).frame(width: 40, alignment: .leading).foregroundStyle(.secondary)
            TextField(i < 2 ? "必填" : "同输入", text: $fields[i])
                .textFieldStyle(.roundedBorder).accessibilityLabel(names[i] + "单价")
        }
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            Text(name).fontWeight(.semibold).lineLimit(1).truncationMode(.middle).help(name)
            HStack {
                Text("每 100 万 Token")
                Spacer()
                Picker("币种", selection: $unit) {
                    Text("USD").tag("USD")
                    Text("CNY").tag("CNY")
                }.labelsHidden().pickerStyle(.segmented).frame(width: 126)
            }
            HStack(spacing: 12) { field(0); field(1) }
            HStack(spacing: 12) { field(2); field(3) }
            Text(value == nil ? "请输入 0 到 1000 万之间的单价。缓存项可留空。" : "按固定单价重算同名模型。实扣和网关金额保留。")
                .font(.caption).foregroundStyle(value == nil ? Color.orange : .white.opacity(0.72))
                .lineLimit(2).fixedSize(horizontal: false, vertical: true)
            HStack {
                Button("恢复默认") { save(nil) }.disabled(custom == nil)
                Spacer()
                Button("保存单价") { if let value { save(value) } }
                    .buttonStyle(.borderedProminent).tint(.blue).disabled(value == nil).keyboardShortcut(.defaultAction)
            }
        }.font(.system(size: 12)).frame(height: 204)
    }
}
