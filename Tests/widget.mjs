// Offline Scriptable contract checks. This runs the shipped script with in-memory adapters.
import assert from "node:assert/strict"
import { readFileSync } from "node:fs"
import vm from "node:vm"

const source = readFileSync(new URL("../iOS/QuotaRings.js", import.meta.url), "utf8")
const time = Math.floor(Date.now() / 1000)
const sample = ["codex", "gemini", "partner", "gateway"].map((icon, i) =>
  ({ icon, time, level: [.84, .96, .65, .73][i] }))
let cloud = { version: 1, rings: sample }
let cache, credential, response, widget
let requests = 0
const files = {
  documentsDirectory: () => "fixture",
  joinPath: (folder, name) => folder + "/" + name,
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
async function run() {
  widget = undefined
  await vm.runInNewContext("(async () => {\n" + source + "\n})()", {
    config: { runsInApp: false },
    Script: { setWidget(value) { widget = value }, complete() {} },
    FileManager: { local: () => files, iCloud: () => ({
      ...files, fileExists: () => !!cloud, downloadFileFromiCloud: async () => {},
      readString: () => JSON.stringify(cloud),
    }) },
    Keychain: { contains: () => !!credential, get: () => JSON.stringify(credential) },
    Request, ListWidget, DrawContext: Context, Rect: Coordinates, Size: Coordinates, Point: Coordinates,
    Color: class {}, LinearGradient: class {},
    Path: class { move() {} addLine() {} addCurve() {} closeSubpath() {} },
    Font: { mediumSystemFont() {}, semiboldRoundedSystemFont() {} },
  })
  assert.ok(widget.refreshAfterDate.getTime() >= (time + 900) * 1000)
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
