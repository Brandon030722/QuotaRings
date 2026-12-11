// JavaScript for Automation on macOS. Only the fields constructed in this file leave the Mac.
ObjC.import("Foundation")

function run() {
  const input = $.NSFileHandle.fileHandleWithStandardInput.readDataToEndOfFile
  const text = ObjC.unwrap($.NSString.alloc.initWithDataEncoding(input, $.NSUTF8StringEncoding))
  const rows = JSON.parse(text || "[]")
  const prefs = $.NSUserDefaults.alloc.initWithSuiteName("local.quota-rings")
  const order = ObjC.deepUnwrap(prefs.objectForKey("slots"))
  let slots = ["codex", "gemini", "partner", "deepseek"]
  if (Array.isArray(order) && order.length === 4) {
    slots = order
  } else {
    for (const row of rows) {
      if (slots.indexOf(row.source) !== -1) continue
      for (let i = slots.length - 1; i >= 0; i--) {
        if (!rows.some(r => r.source === slots[i])) { slots[i] = row.source; break }
      }
    }
  }
  const rings = slots.map(id => {
    const known = ["codex", "gemini", "partner", "claude", "deepseek", "openRouter"]
    const icon = known.indexOf(id) >= 0 ? id : "gateway"
    const row = rows.find(r => r.source === id)
    if (!row) return { icon }
    const snapshot = JSON.parse(row.snapshot)
    const time = Math.floor(row.stamp)
    const money = (snapshot.balances || [])[0]
    if (money && (money.currency === "USD" || money.currency === "CNY")) {
      const available = money.available !== false && money.amount > 0
      const level = available ? (money.total > 0 ? Math.min(1, money.amount / money.total) : 1) : 0
      return { icon, time, amount: Number(money.amount), unit: money.currency, level }
    }
    const meters = snapshot.meters || []
    const preference = ObjC.unwrap(prefs.stringForKey("window." + id))
    const meter = meters.find(m => m.name === preference) || meters.sort((a, b) => a.percent - b.percent)[0]
    if (!meter) return { icon }
    // Foundation's default Codable representation counts seconds from 2001.
    const reset = typeof meter.reset === "number" ? Math.floor(meter.reset + 978307200) : null
    return { icon, time, level: Number(meter.percent) / 100, reset }
  })
  return JSON.stringify({ version: 1, rings })
}
