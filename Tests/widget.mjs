// Offline Scriptable contract checks. This runs the shipped script with in-memory adapters.
import assert from "node:assert/strict"
import { readFileSync } from "node:fs"
import vm from "node:vm"

const source = readFileSync(new URL("../iOS/QuotaRings.js", import.meta.url), "utf8")
const nowMs = Date.now()
const time = Math.floor(nowMs / 1000)
const sample = ["codex", "gemini", "partner", "gateway"].map((icon, i) =>
  ({ icon, time, level: [.84, .96, .65, .73][i] }))
let cloud = { version: 1, rings: sample }
const shared = new Map()
const sharedFolder = "fixture/QuotaRingsSync"
let created = false
const paths = {
  documentsDirectory: () => "fixture",
  joinPath: (folder, name) => folder + "/" + name,
}
const drive = {
  ...paths,
  fileExists(path) {
    if (path === sharedFolder) return created
    if (path === "fixture/QuotaRings.json") return !!cloud
    return shared.has(path)
  },
  createDirectory(path) { assert.equal(path, sharedFolder); created = true },
  listContents(path) {
    assert.equal(path, sharedFolder)
    return Array.from(shared.keys(), key => key.slice(path.length + 1))
  },
  async downloadFileFromiCloud(path) { assert.ok(this.fileExists(path)) },
  readString(path) {
    return path === "fixture/QuotaRings.json" ? JSON.stringify(cloud) : shared.get(path)
  },
  writeString(path, data) {
    assert.equal(path, sharedFolder + "/Pairing.txt")
    shared.set(path, data)
  },
}
let cache, credential, response, widget, glass
let version = "26.0", selectedPhoto, actions, photoRequests = 0
const menus = []
let requests = 0
const files = {
  ...paths,
  readString: () => cache,
  writeString: (_, data) => { cache = data },
  fileExists: path => path === "fixture/QuotaRings-glass.png" && !!glass,
  readImage: () => glass,
  writeImage(path, image) {
    assert.equal(path, "fixture/QuotaRings-glass.png")
    assert.ok(image.size.width <= 52 && image.size.height <= 25)
    glass = image
  },
  remove(path) { assert.equal(path, "fixture/QuotaRings-glass.png"); glass = undefined },
}
class Coordinates {
  constructor(x, y, ...rest) {
    assert.ok([x, y, ...rest].every(Number.isFinite))
    this.x = x
    this.y = y
    this.width = rest[0] ?? x
    this.height = rest[1] ?? y
  }
}
class Context {
  texts = []
  tracks = []
  fills = []
  setTextAlignedCenter() {}
  setLineWidth(width) { this.width = width }
  setStrokeColor(color) { this.stroke = color }
  setTextColor() {}
  setFont(font) { this.font = font }
  setFillColor(color) { this.fill = color }
  strokeEllipse(rect) { this.tracks.push({ rect, color: this.stroke, width: this.width }) }
  drawImageInRect(image, rect) { this.input = { image, rect } }
  fillRect(rect) { this.fills.push({ rect, color: this.fill }) }
  fillEllipse() {}
  strokePath() {}
  addPath() {}
  fillPath() {}
  drawTextInRect(value, rect) { this.texts.push({ value, rect, size: this.font }) }
  getImage() { return this }
}
class ListWidget {
  backgroundStyle = "default"
  async presentMedium() {}
  setPadding(...values) { this.padding = values }
  addSpacer() {}
  addImage(image) {
    this.image = image
    this.labels = image.texts.filter(t => t.size !== 10).map(t => t.value)
    this.caption = image.texts.find(t => t.size === 10)?.value
    return { applyFittingContentMode() {}, centerAlignImage() {} }
  }
}
class Request {
  constructor(url) { this.url = url }
  async loadJSON() {
    requests++
    assert.equal(this.url, "https://example.invalid/api/stats")
    assert.equal(this.method, "GET")
    assert.equal(this.onRedirect({}), null)
    assert.equal(this.headers.Authorization, "Bearer fixture")
    this.response = { statusCode: 200 }
    return response
  }
}
async function run(action) {
  widget = undefined
  actions = Array.isArray(action) ? [...action] : [action]
  await vm.runInNewContext("(async () => {\n" + source + "\n})()", {
    Date: class extends Date { static now() { return nowMs } },
    config: { runsInApp: !!action },
    Device: { systemVersion: () => version },
    Photos: { async fromLibrary() { photoRequests++; return selectedPhoto } },
    Alert: class {
      options = []
      addAction(title) { this.options.push(title) }
      addDestructiveAction(title) { this.options.push(title) }
      addCancelAction() {}
      async presentSheet() {
        menus.push(this.message)
        const choice = actions.shift()
        if (choice === -1) return -1
        assert.ok(this.options.includes(choice), choice)
        return this.options.indexOf(choice)
      }
      async presentAlert() { return 0 }
    },
    Script: { setWidget(value) { widget = value }, complete() {} },
    FileManager: { local: () => files, iCloud: () => drive },
    Keychain: { contains: () => !!credential, get: () => JSON.stringify(credential) },
    Request, ListWidget, DrawContext: Context, Rect: Coordinates, Size: Coordinates, Point: Coordinates,
    Color: class { constructor(hex, alpha = 1) { Object.assign(this, {hex, alpha}) } },
    Path: class { move() {} addLine() {} addCurve() {} closeSubpath() {} },
    Font: { mediumSystemFont: size => size },
  })
  if (!widget) return null
  assert.equal(widget.refreshAfterDate.getTime() - nowMs, 300_000)
  assert.ok(!cache.includes("fixture") && !cache.includes("example.invalid"))
  return Array.from(widget.labels)
}
const labels = ["84%", "96%", "65%", "73%"]
assert.deepEqual(await run(), labels)
assert.equal(widget.caption, undefined)
assert.deepEqual(widget.padding, [0, 5, 0, 5])
assert.equal(widget.backgroundImage.size.width, 350)
assert.equal(widget.backgroundImage.size.height, 164)
assert.equal(widget.image.size.width, 324)
assert.equal(widget.image.size.height, 132)
assert.equal(widget.image.tracks.length, 4)
widget.image.tracks.forEach(({rect, color, width}, i) => {
  assert.equal(rect.x + 13 + rect.width / 2, 52 + 82 * i)
  assert.equal(rect.y + 16 + rect.height / 2, 64)
  assert.equal(rect.width + width, 65)
  assert.equal(width, 6)
  assert.equal(color.alpha, .125)
  assert.equal(widget.image.texts[i].size, 22)
})
assert.deepEqual(await run("刷新并预览"), labels)
assert.match(menus.at(-1), /最近更新/)
version = "27.1"
await run()
assert.equal(widget.backgroundStyle, "default")
version = "27.2"
await run()
assert.equal(widget.backgroundStyle, "transparent")
assert.equal(widget.backgroundImage, undefined)
assert.equal(photoRequests, 0)
selectedPhoto = { size: { width:1206, height:2622 } }
const photoMenu = ["背景与磨砂", "从相册选择壁纸"]
for (const [i, strength] of ["轻磨砂 · 更通透", "标准磨砂", "浓磨砂 · 更深色"].entries()) {
  assert.deepEqual(await run([...photoMenu, ["顶部", "中间", "底部"][i], strength]), labels)
  assert.equal(glass.size.width, [52,32,18][i])
  assert.equal(glass.fills.at(-1).color.alpha, [.48,.66,.78][i])
  assert.equal(glass.input.rect.y, -(90 + i * 201) * (glass.size.height / 164))
  assert.equal(widget.backgroundStyle, "default")
}
const existing = glass
assert.equal(await run([...photoMenu, -1]), null)
assert.equal(glass, existing)
selectedPhoto = { size: { width:1050, height:492 } }
assert.deepEqual(await run([...photoMenu, "标准磨砂"]), labels)
assert.equal(glass.size.width, 32)
await run(["背景与磨砂", "使用深色磨砂"])
assert.equal(glass.size.width, 10)
await run(["背景与磨砂", "恢复自动背景"])
assert.equal(glass, undefined)
assert.equal(widget.backgroundStyle, "transparent")
version = "26.0"
console.log("iPhone geometry, fresh layout, cached time, wallpaper selection, three glass levels and reset passed.")
cloud = null
assert.deepEqual(await run(), labels)
assert.equal(requests, 0)
credential = { address: "http://example.invalid", key: "fixture" }
assert.deepEqual(await run(), labels.slice(0, 3))
assert.equal(requests, 0)
credential.address = "https://example.invalid"
response = { current_user: { daily_limit: 100, daily_credit_limit: 5 }, today_used_tokens: 10, today_credit: 3 }
assert.deepEqual(await run(), [...labels.slice(0, 3), "40%"])
const stale = JSON.parse(cache)
stale.direct.time -= 3600
cache = JSON.stringify(stale)
response.today_credit = null
assert.deepEqual(await run(), [...labels.slice(0, 3), "40%"])
assert.match(widget.caption, /上次读数/)
assert.equal(requests, 2)
credential = null
cloud = { version: 1, rings: [
  { icon: "deepseek", time, amount: 9.6, unit: "CNY", level: 1 },
  { icon: "openRouter", time, level: .001 },
  { icon: "claude", time, level: 0, reset: time - 1 },
  { icon: "gateway", time, level: .999 },
] }
assert.deepEqual(await run(), ["¥9.60", "<1%", "待更新", ">99%"])
console.log("Scriptable fixtures passed: four rings, offline cache, HTTPS gateway, units and reset.")
assert.deepEqual(await run("跨账号同步四环"), [])
const pairing = shared.get(sharedFolder + "/Pairing.txt")
assert.match(pairing, /^\d{6}$/)
assert.equal(JSON.parse(cache).pairing, pairing)
assert.match(widget.caption, /等待 Mac/)
shared.set(sharedFolder + "/QuotaRings.json", JSON.stringify({ version: 1, rings: sample }))
assert.deepEqual(await run(), labels)
assert.deepEqual(await run("查看跨账号配对"), labels)
assert.equal(shared.get(sharedFolder + "/Pairing.txt"), pairing)
shared.set(sharedFolder + "/Pairing.txt", pairing === "123456" ? "234567" : "123456")
shared.set(sharedFolder + "/QuotaRings.json", JSON.stringify(cloud))
assert.deepEqual(await run(), labels)
assert.match(widget.caption, /共享未连接/)
assert.deepEqual(await run("切回同一 iCloud 账户"), ["¥9.60", "<1%", "待更新", ">99%"])
assert.equal(requests, 2)
console.log("Cross-account mode passed: folder setup, pairing, isolated cache, mismatch and reset.")
