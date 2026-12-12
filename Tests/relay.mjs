import assert from "node:assert/strict"
import { execFileSync } from "node:child_process"
import { readFileSync } from "node:fs"
import vm from "node:vm"

const live = process.argv.includes("--live")
const fixture = JSON.parse(execFileSync(".build/relay-fixture", live ? ["--live"] : []))
const source = readFileSync(".build/QuotaRingsGo.js", "utf8")
const channel = fixture.link.split(".")[0]
let envelope = { message: fixture.message, event: "message", topic: "qrg_" + channel }
let joined = false
let downloads = 0, failures = [], duringRequest, failWrite = false
class Request {
  constructor(url) { this.url = url }
  async loadJSON() {
    assert.equal(this.method, "POST")
    assert.equal(this.onRedirect(), null)
    assert.equal(this.url, "https://ntfy.sh/qrg_join_" + channel)
    assert.equal(this.body, "join1." + fixture.challenge)
    this.response = { statusCode: 200 }
    joined = true
    return { message: this.body }
  }
  async loadString() {
    assert.equal(this.url, "https://ntfy.sh/qrg_" + channel + "/json?poll=1&since=latest")
    assert.equal(this.onRedirect(), null)
    assert.match(this.headers["Cache-Control"], /no-store/)
    downloads++
    if (duringRequest) { duringRequest(); duringRequest = null }
    const failure = failures.shift()
    if (failure === "network") throw Error("temporary")
    if (failure) { this.response = {statusCode:failure}; return "" }
    this.response = { statusCode: 200 }
    return JSON.stringify(envelope) + "\n"
  }
}
const entry = source.indexOf("await remoteMain();")
assert.ok(entry > 0)
const widget = vm.runInNewContext(source.slice(0, entry) + "\n;({connect,fetchSnapshot})", {
  FileManager: { local: () => ({ documentsDirectory() { return "" }, joinPath(_, name) { return name } }) },
  Data: { fromBase64String: value => ({ getBytes: () => Array.from(Buffer.from(value, "base64")) }) },
  Color: class {}, Timer: { schedule: (_, __, callback) => callback() }, Request,
})
const result = await widget.connect(fixture.link + "." + fixture.challenge)
assert.ok(joined && result.pairing === fixture.link)
assert.deepEqual(Array.from(result.first.rings, item => item.level), [.84, .96, .65, .73])
assert.ok(!JSON.stringify(result.first).includes("discard"))
const changed = Buffer.from(envelope.message.slice(5), "base64")
changed[18] ^= 1
envelope.message = "qrg1." + changed.toString("base64")
await assert.rejects(widget.fetchSnapshot(fixture.link))
envelope.message = fixture.message
envelope.topic = "wrong-topic"
await assert.rejects(widget.fetchSnapshot(fixture.link))
envelope.topic = "qrg_" + channel

// Exercise the actual URL launch, explicit consent, widget refresh and offline fallback.
const vault = new Map()
const disk = new Map()
const cacheName = "QuotaRingsGo-cache.json"
const historyName = "QuotaRingsGo-refresh.json"
const history = () => JSON.parse(disk.get(historyName))
let answer = -1, rendered, nowMs = Date.now()
const messages = []
async function run(incoming, selections, mode = "widget", scriptName = "QuotaRingsGo") {
  rendered = undefined
  const inApp = !!incoming || !!selections || mode === "link"
  // Keep Scriptable's transparent widget path and inspect what is handed to the bitmap renderer.
  const script = source.slice(0, entry) + "\nrender = (rings, caption) => ({rings,caption}); await remoteMain();"
  await vm.runInNewContext("(async () => {\n" + script + "\n})()", {
    Date: class extends Date { static now() { return nowMs } },
    config: { runsInApp: inApp, runsInWidget: !inApp },
    args: { queryParameters: { link: incoming, refresh: mode === "link" ? "1" : undefined },
      widgetAction: mode === "tap" ? {id:"refresh"} : null },
    Device: { systemVersion: () => "27.2" },
    Alert: class {
      options = []
      addAction(name) { this.options.push(name) }
      addDestructiveAction(name) { this.options.push(name) }
      addCancelAction() {}
      async presentAlert() { return answer }
      async presentSheet() {
        messages.push(this.message)
        const choice = selections.shift()
        assert.ok(this.options.includes(choice))
        return this.options.indexOf(choice)
      }
    },
    FileManager: { local: () => ({
      documentsDirectory() { return "" }, joinPath(_, filename) { return filename },
      fileExists: path => disk.has(path), readString: path => disk.get(path), remove: path => disk.delete(path),
      writeString(path, value) {
        if (failWrite && path === cacheName) throw Error("read-only")
        disk.set(path, value)
      },
    }) },
    Keychain: { contains: name => vault.has(name), get: name => vault.get(name),
      set: (name, value) => vault.set(name, value), remove: name => vault.delete(name) },
    Data: { fromBase64String: value => ({ getBytes: () => Array.from(Buffer.from(value, "base64")) }) },
    Color: class {}, Timer: { schedule: (_, __, callback) => callback() }, Request,
    LinearGradient: class {}, Font: { mediumSystemFont() {} },
    ListWidget: class {
      backgroundStyle = "default"
      setPadding() {}
      addSpacer() {}
      addStack() {
        const controls = { addImage: data => this.addImage(data) }
        if (mode !== "legacy") controls.setAction = (title, options) => { this.action = options.id }
        return controls
      }
      addImage({rings,caption}) {
        this.rings = rings
        this.caption = caption
        return { applyFittingContentMode() {}, centerAlignImage() {} }
      }
      async presentMedium() {}
    },
    Script: { setWidget(widget) { rendered = widget }, name: () => scriptName },
  })
  if (rendered) assert.equal(rendered.refreshAfterDate.getTime() - nowMs, 300_000)
}
const incoming = fixture.link + "." + fixture.challenge
joined = false
await run(incoming)
assert.ok(!joined && vault.size === 0 && !disk.size && !rendered)
answer = 0
await run(incoming)
assert.ok(joined && vault.size === 1 && !disk.get(cacheName).includes(fixture.link.split(".")[1]) && rendered)
await run()
assert.equal(rendered.rings.length, 4)
assert.equal(rendered.caption, "")
assert.equal(rendered.backgroundStyle, "transparent")
assert.equal(rendered.action, "refresh")
assert.equal(history().widget.result, "ok")
assert.equal(history().manual, undefined)
const previousCache = disk.get(cacheName)
await run(null, ["背景与磨砂", "恢复自动背景"])
assert.match(messages[0], /组件运行.*成功/)
assert.match(messages[0], /Mac 发送/)
assert.equal(vault.get("quota-rings.encrypted.v1"), fixture.link)
assert.equal(disk.get(cacheName), previousCache)
assert.equal(rendered.rings.length, 4)
const lastAuto = history().widget.started
nowMs += 60000
const count = downloads
await run(null, null, "tap")
assert.equal(history().manual.result, "ok")
await run()
assert.equal(downloads, count + 1, "one download for an interactive action and its redraw")
assert.equal(history().widget.started, lastAuto)
nowMs += 300000
failures = ["network"]
await run(null,null,"legacy")
assert.equal(downloads, count + 3)
assert.equal(rendered.url, "scriptable:///run/QuotaRingsGo?refresh=1")
assert.equal(history().widget.result,"ok")
// A duplicate import must reopen the selected copy, even when the original still exists.
await run(null, null, "legacy", "QuotaRingsGo 4")
assert.equal(rendered.url, "scriptable:///run/QuotaRingsGo%204?refresh=1")
await run(null, null, "link", "QuotaRingsGo 4")
assert.equal(rendered.rings.length, 4)
assert.equal(history().manual.result, "ok")
nowMs += 300000
const beforeLimit = downloads
failures = [429]
await run()
assert.equal(downloads, beforeLimit + 1)
assert.equal(history().widget.result, "limited")
assert.match(rendered.caption, /^离线缓存/)
failures = [429]
await run(null,null,"tap")
await run()
assert.equal(downloads, beforeLimit + 2)
assert.match(rendered.caption, /^离线缓存/)
nowMs += 300000
failWrite = true
await run()
assert.equal(history().widget.result, "storage")
assert.ok(rendered.rings.every(r => !r.offline))
failWrite = false
const newer = JSON.parse(previousCache)
newer.sent += 1
newer.rings[0].level = .45
duringRequest = () => disk.set(cacheName, JSON.stringify(newer))
await run()
assert.equal(rendered.rings[0].level, .45)
assert.equal(history().widget.result,"older")
assert.equal(JSON.parse(disk.get(cacheName)).sent,newer.sent)
disk.set(cacheName,previousCache)
envelope.message = "invalid"
await run()
assert.ok(rendered.rings.every(ring => ring.offline))
assert.match(rendered.caption, /^离线缓存/)
assert.equal(history().widget.result, "invalid")
assert.ok(!disk.get(historyName).includes(channel) && !disk.get(historyName).includes(fixture.link.split(".")[1]))
const lastCache = disk.get(cacheName)
duringRequest = () => vault.clear()
await run()
assert.equal(rendered, undefined)
assert.equal(disk.get(cacheName),lastCache)
vault.set("quota-rings.encrypted.v1",fixture.link)
await run(null, ["断开并清除手机读数"])
assert.equal(vault.size, 0)
assert.equal(disk.size, 0)
assert.match(rendered.caption, /请扫描/)
await run(null, ["背景与磨砂", "恢复自动背景"])
assert.equal(vault.size, 0)
assert.match(rendered.caption, /请扫描/)
console.log(live ? "Live ntfy test" : "Offline interoperability", "passed: handshake, CryptoKit to widget, four demo rings, tamper rejection.")
console.log("Refresh checks passed: action, legacy link, retry, limits, timing history, storage, concurrent refresh and disconnect.")
