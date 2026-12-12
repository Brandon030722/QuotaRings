// Variables used by Scriptable.
// icon-color: green; icon-glyph: battery-three-quarters;
// Quota Rings — medium home-screen widget. Run in Scriptable for setup.
const fm = FileManager.local()
const cache = fm.joinPath(fm.documentsDirectory(), "QuotaRings-local.json")
const sharedFolder = "QuotaRingsSync"
const markerName = "Pairing.txt"
const credentialKey = "quota-rings.direct.v1"
const now = () => Math.floor(Date.now() / 1000)
const white = new Color("#ffffff", 0.96)
const blossom = "M508.749 317.399C516.777 287.314 508.991 253.884 485.389 230.282C461.788 206.681 428.36 198.895 398.273 206.923C376.231 184.928 343.39 174.956 311.148 183.596C278.906 192.234 255.45 217.292 247.36 247.361C217.291 255.451 192.233 278.91 183.595 311.149C174.957 343.391 184.927 376.232 206.924 398.274C198.896 428.359 206.683 461.789 230.284 485.391C253.885 508.992 287.313 516.779 317.401 508.75C339.442 530.745 372.286 540.717 404.525 532.079C436.767 523.441 460.223 498.384 468.313 468.315C498.383 460.224 523.44 436.766 532.078 404.526C540.716 372.285 530.747 339.443 508.749 317.402V317.399ZM470.899 244.776C486.892 260.77 493.488 282.601 490.687 303.412L415.577 260.046C412.411 258.218 408.509 258.218 405.345 260.046L317.401 310.82V277.526C317.401 275.191 318.652 273.005 320.676 271.837L387.644 233.174C414.178 218.353 448.346 222.223 470.901 244.776H470.899ZM357.837 311.144L398.275 334.491V381.185L357.837 404.532L317.398 381.185V334.491L357.837 311.144ZM264.776 269.693C265.207 239.305 285.644 211.649 316.453 203.393C338.3 197.54 360.505 202.744 377.127 215.573L302.014 258.937C298.848 260.764 296.898 264.144 296.898 267.798V369.346L268.065 352.699C266.043 351.531 264.776 349.353 264.776 347.017V269.691V269.693ZM203.391 316.454C209.244 294.608 224.854 277.978 244.276 269.999V356.73C244.276 360.384 246.226 363.763 249.392 365.591L337.337 416.365L308.503 433.013C306.481 434.181 303.961 434.188 301.939 433.02L234.971 394.357C208.868 378.789 195.138 347.261 203.391 316.454ZM244.775 470.9C228.781 454.906 222.186 433.075 224.986 412.264L300.096 455.63C303.263 457.457 307.164 457.457 310.328 455.63L398.273 404.856V438.149C398.273 440.485 397.022 442.671 394.997 443.839L328.029 482.502C301.495 497.322 267.327 493.452 244.772 470.9H244.775ZM450.897 445.982C450.466 476.371 430.029 504.027 399.22 512.283C377.373 518.136 355.168 512.932 338.547 500.102L413.659 456.738C416.826 454.911 418.775 451.532 418.775 447.877V346.329L447.609 362.977C449.631 364.145 450.897 366.323 450.897 368.659V445.985V445.982ZM512.282 399.221C506.429 421.068 490.819 437.697 471.397 445.676V358.946C471.397 355.292 469.448 351.912 466.281 350.085L378.336 299.311L407.17 282.663C409.192 281.495 411.712 281.487 413.734 282.655L480.702 321.318C506.805 336.887 520.536 368.415 512.282 399.221Z"

function readCache() {
  try {
    const data = JSON.parse(fm.readString(cache))
    if (Array.isArray(data.rings) && data.rings.length === 4) return data
  } catch (_) {}
  return { rings: [{}, {}, {}, {}] }
}

async function folderCode(cloud, folder) {
  const marker = cloud.joinPath(folder, markerName)
  await cloud.downloadFileFromiCloud(marker)
  const code = cloud.readString(marker).trim()
  if (!/^[0-9]{6}$/.test(code)) throw Error("Invalid pairing file")
  return code
}

async function desktop(pairing) {
  const cloud = FileManager.iCloud()
  let folder = cloud.documentsDirectory()
  if (pairing) {
    folder = cloud.joinPath(folder, sharedFolder)
    if (await folderCode(cloud, folder) !== pairing) return null
  }
  const file = cloud.joinPath(folder, "QuotaRings.json")
  if (!cloud.fileExists(file)) return null
  await cloud.downloadFileFromiCloud(file)
  const snapshot = JSON.parse(cloud.readString(file))
  if (snapshot.version !== 1 || !Array.isArray(snapshot.rings) || snapshot.rings.length !== 4) return null
  return snapshot.rings
}

async function fetchGateway(settings) {
  if (!/^https:\/\/[a-z0-9.-]+(:[0-9]+)?(\/[a-z0-9_.~-]+)*$/i.test(settings.address) ||
      !settings.key || /\s/.test(settings.key)) throw Error("Invalid gateway")
  const request = new Request(settings.address + "/api/stats")
  request.method = "GET"
  request.timeoutInterval = 6
  request.headers = { Accept: "application/json", Authorization: "Bearer " + settings.key }
  request.onRedirect = () => null
  const obj = await request.loadJSON()
  if (request.response.statusCode !== 200 || !obj || obj.is_logged_in === false ||
      !obj.current_user || [true, 1, "1"].includes(obj.current_user.is_disabled)) throw Error("Not available")
  const remaining = []
  const numeric = value => (typeof value === "number" ||
    (typeof value === "string" && value.trim() !== "")) && Number.isFinite(Number(value))
  for (const [cap, key] of [["daily_limit", "today_used_tokens"], ["daily_credit_limit", "today_credit"]]) {
    const total = obj.current_user[cap]
    if (total == null || (numeric(total) && Number(total) === 0)) continue
    const raw = obj[key] == null ? obj.current_user[key] : obj[key]
    if (!numeric(total) || Number(total) < 0 || !numeric(raw) || Number(raw) < 0) throw Error("Invalid quota")
    remaining.push(Math.max(0, 1 - Number(raw) / Number(total)))
  }
  if (!remaining.length) throw Error("No quota")
  let reset = null
  if (obj.timezone === "Asia/Shanghai" && /^\d{4}-\d\d-\d\d$/.test(obj.current_date)) {
    const start = Date.parse(obj.current_date + "T00:00:00+08:00")
    if (Number.isFinite(start)) reset = start / 1000 + 86400
  }
  return { icon: "gateway", time: now(), level: Math.min(...remaining), reset }
}

async function pairFolder() {
  const prompt = new Alert()
  try {
    const cloud = FileManager.iCloud()
    const folder = cloud.joinPath(cloud.documentsDirectory(), sharedFolder)
    if (!cloud.fileExists(folder)) cloud.createDirectory(folder, true)
    const files = cloud.listContents(folder)
    if (files.some(name => ![markerName, "QuotaRings.json", ".DS_Store"].includes(name)))
      throw Error("Unrelated files")
    let code
    if (files.includes(markerName)) {
      code = await folderCode(cloud, folder)
    } else {
      if (files.includes("QuotaRings.json")) throw Error("Unpaired data")
      // This code checks that the two devices selected the same folder. iCloud controls access.
      code = String(100000 + Math.floor(Math.random() * 900000))
      cloud.writeString(cloud.joinPath(folder, markerName), code)
    }
    const store = readCache()
    if (store.pairing !== code) store.rings = [{}, {}, {}, {}]
    store.pairing = code
    fm.writeString(cache, JSON.stringify(store))
    prompt.title = "配对码  " + code
    prompt.message = "在「文件 → iCloud 云盘 → Scriptable」长按 QuotaRingsSync，点「共享」，在名称下的菜单选「共享链接」或「协作」。只邀请 Mac 的 Apple 账户，允许更改。Mac 接受后运行同步工具，选 3。"
    prompt.addAction("知道了")
    await prompt.presentAlert()
    return true
  } catch (_) {
    prompt.title = "无法准备共享文件夹"
    prompt.message = "请打开 Scriptable 的 iCloud 云盘权限，检查 QuotaRingsSync 中是否有其他文件。可先将已有文件夹改名再重试。"
    prompt.addAction("知道了")
    await prompt.presentAlert()
    return false
  }
}

async function setup() {
  const store = readCache()
  const menu = new Alert()
  menu.title = "Quota Rings"
  menu.message = store.pairing ? "跨账号同步 · 配对码 " + store.pairing : "从 Mac 同步四个圆环，或用手机直查网关。"
  menu.addAction("刷新并预览")
  menu.addAction(store.pairing ? "查看跨账号配对" : "跨账号同步四环")
  menu.addAction("设置第四环直查")
  if (store.pairing) menu.addAction("切回同一 iCloud 账户")
  if (Keychain.contains(credentialKey)) menu.addDestructiveAction("取消直查，恢复 Mac 第四环")
  menu.addCancelAction("取消")
  const selected = await menu.presentSheet()
  if (selected === 1) return await pairFolder()
  if (selected === 3 && store.pairing) {
    delete store.pairing
    store.rings = [{}, {}, {}, {}]
    fm.writeString(cache, JSON.stringify(store))
    return true
  }
  if (selected === (store.pairing ? 4 : 3)) {
    Keychain.remove(credentialKey)
    delete store.direct
    fm.writeString(cache, JSON.stringify(store))
  }
  if (selected !== 2) return selected !== -1
  const form = new Alert()
  form.title = "直查每日额度"
  form.message = "只访问指定 HTTPS 地址下的 /api/stats。凭据保存至 Scriptable 钥匙串。"
  form.addTextField("https://gateway.example")
  form.addSecureTextField("API 密钥")
  form.addAction("测试并保存")
  form.addCancelAction("取消")
  if (await form.presentAlert() === -1) return false
  const settings = {
    address: form.textFieldValue(0).trim().replace(/\/+$/, "").replace(/\/v1$/, ""),
    key: form.textFieldValue(1).trim()
  }
  try {
    const result = await fetchGateway(settings)
    Keychain.set(credentialKey, JSON.stringify(settings))
    store.direct = result
    fm.writeString(cache, JSON.stringify(store))
  } catch (_) {
    const alert = new Alert()
    alert.title = "连接失败"
    alert.message = "请检查 HTTPS 地址、密钥与 /api/stats 的每日额度字段。"
    alert.addAction("知道了")
    await alert.presentAlert()
    return false
  }
  return true
}

function stroke(ctx, points, color, weight) {
  const path = new Path()
  path.move(points[0])
  for (const p of points.slice(1)) path.addLine(p)
  ctx.setStrokeColor(color)
  ctx.setLineWidth(weight)
  ctx.addPath(path)
  ctx.strokePath()
}

function disc(ctx, p, r, color) {
  ctx.setFillColor(color)
  ctx.fillEllipse(new Rect(p.x - r, p.y - r, r * 2, r * 2))
}

function logo(ctx, icon, cx, cy) {
  const at = (x, y) => new Point(cx + x, cy + y)
  const path = new Path()
  ctx.setFillColor(white)
  if (icon === "codex") {
    // The bundled OpenAI blossom only uses absolute M, L, H, V, C and Z segments.
    const parts = blossom.match(/[MLHVCZ]|-?\d+(?:\.\d+)?/g)
    let i = 0, x = 0, y = 0
    const coord = () => (Number(parts[i++]) - 358) * 64.5 / 716
    const point = () => at(x = coord(), y = coord())
    while (i < parts.length) {
      const command = parts[i++]
      if (command === "M") path.move(point())
      else if (command === "L") path.addLine(point())
      else if (command === "H") path.addLine(at(x = coord(), y))
      else if (command === "V") path.addLine(at(x, y = coord()))
      else if (command === "C") {
        const a = point(), b = point()
        path.addCurve(point(), a, b)
      } else if (command === "Z") path.closeSubpath()
    }
  } else if (icon === "gemini") {
    path.move(at(0, -14))
    path.addCurve(at(14, 0), at(2, -5), at(5, -2))
    path.addCurve(at(0, 14), at(5, 2), at(2, 5))
    path.addCurve(at(-14, 0), at(-2, 5), at(-5, 2))
    path.addCurve(at(0, -14), at(-5, -2), at(-2, -5))
  } else if (icon === "claude" || icon === "partner") {
    for (let i = 0; i < 12; i++) {
      const angle = i * Math.PI / 6 + (i % 3 === 0 ? 0.16 : 0.02)
      const r = i % 2 === 0 ? 12.2 : 10.8
      const end = at(r * Math.sin(angle), -r * Math.cos(angle))
      stroke(ctx, [at(0, 0), end], white, 2.8)
      disc(ctx, end, 1.4, white)
    }
    return
  } else if (icon === "deepseek") {
    for (const y of [-6, 0, 6])
      stroke(ctx, Array.from({ length: 25 }, (_, i) => at(i - 12, y + Math.sin(i * Math.PI / 6) * 2)), white, 2.6)
    return
  } else if (icon === "openRouter") {
    for (const y of [-8, 8]) {
      stroke(ctx, [at(-12, 0), at(-4, 0), at(4, y), at(12, y)], white, 2.7)
      stroke(ctx, [at(8, y - 4), at(12, y), at(8, y + 4)], white, 2.7)
    }
    return
  } else {
    const nodes = [at(0, -9), at(-9.3, 7), at(9.3, 7)]
    stroke(ctx, nodes.concat(nodes[0]), white, 2.55)
    for (const node of nodes) disc(ctx, node, 4.2, white)
    return
  }
  ctx.addPath(path)
  ctx.fillPath()
}

function render(rings) {
  const ctx = new DrawContext()
  ctx.size = new Size(428, 112)
  ctx.opaque = false
  ctx.respectScreenScale = true
  ctx.setTextAlignedCenter()
  for (let i = 0; i < 4; i++) {
    const x = 61 + i * 102, y = 40
    const ring = rings[i] || {}
    const radius = 26.55
    ctx.setStrokeColor(new Color("#ffffff", 0.15))
    ctx.setLineWidth(5.85)
    ctx.strokeEllipse(new Rect(x - radius, y - radius, radius * 2, radius * 2))
    if (!Number.isFinite(ring.level) || !ring.time) continue
    const n = Math.min(1, Math.max(0, ring.level))
    const expired = ring.reset && ring.reset <= now()
    const stale = now() - ring.time > 1200 || expired || ring.offline
    const accent = new Color(n > .2 ? "#3BDB63" : n > .1 ? "#FFCC00" : "#FF453A", stale ? .45 : 1)
    if (n > 0) {
      const count = Math.ceil(n * 140)
      const arc = Array.from({ length: count + 1 }, (_, k) => {
        const angle = k / count * n * 2 * Math.PI
        return new Point(x + radius * Math.sin(angle), y - radius * Math.cos(angle))
      })
      stroke(ctx, arc, accent, 5.85)
      disc(ctx, arc[0], 2.925, accent)
      disc(ctx, arc[count], 2.925, accent)
    }
    logo(ctx, ring.icon, x, y)
    let text = n > .99 && n < 1 ? ">99%" : n > 0 && n < .01 ? "<1%" : Math.round(n * 100) + "%"
    if (Number.isFinite(ring.amount)) {
      const amount = ring.amount
      const symbol = ring.unit === "CNY" ? "¥" : "$"
      text = symbol + amount.toFixed(2)
      if (text.length > 7) text = symbol + (Math.abs(amount) < 10000 ? amount.toFixed(0) : (amount / 1000).toFixed(1) + "k")
    }
    if (expired) text = "待更新"
    ctx.setTextColor(stale ? new Color("#ffffff", .62) : white)
    ctx.setFont(Font.semiboldRoundedSystemFont(text.length > 7 ? 13 : 17))
    ctx.drawTextInRect(text, new Rect(x - 49, 78, 98, 28))
  }
  return ctx.getImage()
}

async function main() {
  if (config.runsInApp && !(await setup())) return
  const cacheData = readCache()
  let sharedOffline = !!cacheData.pairing
  try {
    const rings = await desktop(cacheData.pairing)
    if (rings) {
      cacheData.rings = rings
      sharedOffline = false
    }
  } catch (_) { /* The last local snapshot remains available offline. */ }
  const shown = cacheData.rings.map(ring => sharedOffline ? Object.assign({}, ring, { offline: true }) : ring)
  if (Keychain.contains(credentialKey)) {
    try {
      const settings = JSON.parse(Keychain.get(credentialKey))
      if (!cacheData.direct || now() - cacheData.direct.time > 5)
        cacheData.direct = await fetchGateway(settings)
      shown[3] = cacheData.direct
    } catch (_) {
      shown[3] = Object.assign({}, cacheData.direct || {}, { offline: true })
    }
  }
  fm.writeString(cache, JSON.stringify(cacheData))
  const prompt = cacheData.pairing ? "等待 Mac 写入共享文件夹" : "请在 Mac 开启同步，或在 Scriptable 里设置网关"
  await showWidget(shown, prompt, sharedOffline ? "共享未连接" : "")
}

async function showWidget(shown, placeholder, warning) {
  const widget = new ListWidget()
  const gradient = new LinearGradient()
  gradient.colors = [new Color("#77797C"), new Color("#5D6063"), new Color("#6A6D70")]
  gradient.locations = [0, .62, 1]
  widget.backgroundGradient = gradient
  widget.setPadding(8, 5, 8, 5)
  widget.addSpacer()
  const image = widget.addImage(render(shown))
  image.applyFittingContentMode()
  image.centerAlignImage()
  const samples = shown.filter(r => r && r.time)
  let message = placeholder
  if (samples.length) {
    const latest = new Date(Math.max(...samples.map(r => r.time)) * 1000)
    const time = [latest.getHours(), latest.getMinutes()].map(v => ("0" + v).slice(-2)).join(":")
    const stale = samples.some(r => r.offline || now() - r.time > 1200 || (r.reset && r.reset < now()))
    message = (stale ? "含上次读数  ·  " : "最近更新  ") + time
    if (warning) message = warning + "  ·  " + time
  }
  const caption = widget.addText(message)
  caption.centerAlignText()
  caption.font = Font.mediumSystemFont(10)
  caption.textColor = new Color("#ffffff", .75)
  widget.addSpacer()
  // Scriptable passes this earliest refresh time to iOS, which decides when to run.
  widget.refreshAfterDate = new Date(Date.now() + 5 * 60 * 1000)
  Script.setWidget(widget)
  if (config.runsInApp) await widget.presentMedium()
}

await main()
Script.complete()
