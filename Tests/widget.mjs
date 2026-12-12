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
let cache, credential, response, widget
let requests = 0
const files = {
  ...paths,
  readString: () => cache,
  writeString: (_, data) => { cache = data },
}
class Coordinates {
  constructor(x, y, ...rest) {
    assert.ok([x, y, ...rest].every(Number.isFinite))
    this.x = x
    this.y = y
  }
}
class Context {
  texts = []
  setTextAlignedCenter() {}
  setLineWidth() {}
  setStrokeColor() {}
  setTextColor() {}
  setFont() {}
  setFillColor() {}
  strokeEllipse() {}
  fillEllipse() {}
  strokePath() {}
  addPath() {}
  fillPath() {}
  drawTextInRect(value) { this.texts.push(value) }
  getImage() { return this.texts }
}
class ListWidget {
  async presentMedium() {}
  setPadding() {}
  addSpacer() {}
  addImage(labels) {
    this.labels = labels
    return { applyFittingContentMode() {}, centerAlignImage() {} }
  }
  addText(message) {
    this.caption = message
    return { centerAlignText() {} }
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
  await vm.runInNewContext("(async () => {\n" + source + "\n})()", {
    Date: class extends Date { static now() { return nowMs } },
    config: { runsInApp: !!action },
    Alert: class {
      options = []
      addAction(title) { this.options.push(title) }
      addCancelAction() {}
      async presentSheet() {
        assert.ok(this.options.includes(action))
        return this.options.indexOf(action)
      }
      async presentAlert() { return 0 }
    },
    Script: { setWidget(value) { widget = value }, complete() {} },
    FileManager: { local: () => files, iCloud: () => drive },
    Keychain: { contains: () => !!credential, get: () => JSON.stringify(credential) },
    Request, ListWidget, DrawContext: Context, Rect: Coordinates, Size: Coordinates, Point: Coordinates,
    Color: class {}, LinearGradient: class {},
    Path: class { move() {} addLine() {} addCurve() {} closeSubpath() {} },
    Font: { mediumSystemFont() {}, semiboldRoundedSystemFont() {} },
  })
  assert.equal(widget.refreshAfterDate.getTime() - nowMs, 300_000)
  assert.ok(!cache.includes("fixture") && !cache.includes("example.invalid"))
  return Array.from(widget.labels)
}
const labels = ["84%", "96%", "65%", "73%"]
assert.deepEqual(await run(), labels)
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
