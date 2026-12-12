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
let answer = -1, cache, rendered
const messages = []
async function run(incoming, selections) {
  rendered = undefined
  const nowMs = Date.now()
  // Keep Scriptable's transparent widget path and inspect what is handed to the bitmap renderer.
  const script = source.slice(0, entry) + "\nrender = (rings, caption) => ({rings,caption}); await remoteMain();"
  await vm.runInNewContext("(async () => {\n" + script + "\n})()", {
    Date: class extends Date { static now() { return nowMs } },
    config: { runsInApp: !!incoming || !!selections }, args: { queryParameters: { link: incoming } },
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
      fileExists: () => false, readString: () => cache, writeString: (_, value) => { cache = value },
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
      addImage({rings,caption}) {
        this.rings = rings
        this.caption = caption
        return { applyFittingContentMode() {}, centerAlignImage() {} }
      }
      async presentMedium() {}
    },
    Script: { setWidget(widget) { rendered = widget } },
  })
  if (rendered) assert.equal(rendered.refreshAfterDate.getTime() - nowMs, 300_000)
}
const incoming = fixture.link + "." + fixture.challenge
joined = false
await run(incoming)
assert.ok(!joined && vault.size === 0 && !cache && !rendered)
answer = 0
await run(incoming)
assert.ok(joined && vault.size === 1 && !cache.includes(fixture.link.split(".")[1]) && rendered)
await run()
assert.equal(rendered.rings.length, 4)
assert.equal(rendered.caption, "")
assert.equal(rendered.backgroundStyle, "transparent")
const previousCache = cache
await run(null, ["背景与磨砂", "恢复自动背景"])
assert.match(messages[0], /最近更新/)
assert.equal(vault.get("quota-rings.encrypted.v1"), fixture.link)
assert.equal(cache, previousCache)
assert.equal(rendered.rings.length, 4)
envelope.message = "invalid"
await run()
assert.ok(rendered.rings.every(ring => ring.offline))
assert.match(rendered.caption, /^离线缓存/)
await run(null, ["断开并清除手机读数"])
assert.equal(vault.size, 0)
assert.match(rendered.caption, /请扫描/)
await run(null, ["背景与磨砂", "恢复自动背景"])
assert.equal(vault.size, 0)
assert.match(rendered.caption, /请扫描/)
console.log(live ? "Live ntfy test" : "Offline interoperability", "passed: handshake, CryptoKit to widget, four demo rings, tamper rejection.")
