// Built together with the desktop widget's drawing functions and the bundled cipher.
import { chacha20poly1305 } from "@noble/ciphers/chacha.js"

const syncKey = "quota-rings.encrypted.v1"
const localFile = fm.joinPath(fm.documentsDirectory(), "QuotaRingsGo-cache.json")
const refreshFile = fm.joinPath(fm.documentsDirectory(), "QuotaRingsGo-refresh.json")
const noRings = [{}, {}, {}, {}]

async function fetchSnapshot(pairing, timeout = 8) {
  if (!/^[0-9a-f]{32}\.[0-9a-f]{64}$/.test(pairing)) throw Error("Invalid pairing")
  const [channel, hexKey] = pairing.split(".")
  const request = new Request("https://ntfy.sh/qrg_" + channel + "/json?poll=1&since=latest")
  request.timeoutInterval = timeout
  request.headers = { "Cache-Control": "no-cache, no-store", Pragma: "no-cache" }
  request.onRedirect = () => null
  let body
  try { body = await request.loadString() }
  catch (_) { throw Error(request.response?.statusCode === 429 ? "limited" : "network") }
  const status = request.response.statusCode
  if (status === 429) throw Error("limited")
  if (status >= 500) throw Error("network")
  if (status !== 200 || !body) throw Error("missing")
  if (body.length > 8192) throw Error("Bad envelope")
  const envelope = JSON.parse(body.trim())
  if (envelope.event !== "message" || envelope.topic !== "qrg_" + channel ||
      !/^qrg1\.[A-Za-z0-9+/]{38,3990}={0,2}$/.test(envelope.message)) throw Error("Bad envelope")
  const sealed = new Uint8Array(Data.fromBase64String(envelope.message.slice(5)).getBytes())
  const key = new Uint8Array(hexKey.match(/../g).map(piece => parseInt(piece, 16)))
  const plain = chacha20poly1305(key, sealed.slice(0, 12)).decrypt(sealed.slice(12))
  const data = JSON.parse(String.fromCharCode(...plain))
  if (data.version !== 1 || !Number.isSafeInteger(data.sent) || data.sent > now() + 300 ||
      !Array.isArray(data.rings) || data.rings.length !== 4) throw Error("Bad snapshot")
  return { channel, sent: data.sent, rings: data.rings }
}

function savedSnapshot(pairing) {
  try {
    const saved = JSON.parse(fm.readString(localFile))
    if (saved.channel === pairing.split(".")[0] && Number.isSafeInteger(saved.sent) &&
        Array.isArray(saved.rings) && saved.rings.length === 4) return saved
  } catch (_) {}
  return null
}

// This local record contains only times and fixed status codes. Never persist a request or error string.
function refreshHistory() {
  try {
    const history = JSON.parse(fm.readString(refreshFile))
    if (history && typeof history === "object") return history
  } catch (_) {}
  return {}
}

function recordCheck(kind, started, result) {
  const history = refreshHistory()
  if (history[kind]?.started > started) return
  const previous = history[kind]?.success
  history[kind] = { started, result, success: result === "ok" ? now() : previous }
  try { fm.writeString(refreshFile, JSON.stringify(history)) } catch (_) {}
}

function refreshSummary(snapshot) {
  const { widget, manual } = refreshHistory()
  function stamp(value) {
    if (!Number.isFinite(value)) return "暂无记录"
    const d = new Date(value * 1000)
    const clock = [d.getHours(), d.getMinutes(), d.getSeconds()].map(n => ("0" + n).slice(-2)).join(":")
    return d.toDateString() === new Date().toDateString() ? clock : (d.getMonth() + 1) + "/" + d.getDate() + " " + clock
  }
  const meaning = {
    pending: "未完成", ok: "成功", network: "网络失败", limited: "中转限流",
    missing: "暂无数据", invalid: "校验失败", older: "旧数据已忽略", storage: "缓存写入失败",
  }
  function line(title, check) {
    return title + "  " + stamp(check?.started) + (check ? " · " + (meaning[check.result] || "未知") : "")
  }
  const lines = [line("组件运行", widget)]
  if (widget?.success && widget.result !== "ok") lines.push("上次组件成功  " + stamp(widget.success))
  lines.push("Mac 发送  " + stamp(snapshot?.sent))
  if (manual) lines.push(line("手动刷新", manual))
  if (!widget) lines.push("尚无组件运行记录，请确认主屏幕选中了本脚本")
  else if (now() - widget.started > 3600) lines.push("组件已超过一小时没有新记录，请检查低电量模式")
  return lines.join("\n")
}

async function refreshPhone(pairing, kind) {
  const started = now()
  recordCheck(kind, started, "pending")
  let update, result = "ok"
  try {
    // Retry a brief connection hiccup once within the original eight-second widget budget.
    try { update = await fetchSnapshot(pairing, kind === "widget" ? 4 : 8) }
    catch (error) {
      if (kind !== "widget" || error.message !== "network" || now() - started > 4) throw error
      update = await fetchSnapshot(pairing, 3)
    }
  } catch (error) {
    result = ["network", "limited", "missing"].includes(error.message) ? error.message : "invalid"
  }
  // A manual refresh or pairing change may have finished during this request.
  if (!Keychain.contains(syncKey) || Keychain.get(syncKey) !== pairing) return null
  let data = savedSnapshot(pairing)
  if (update && data && data.sent > update.sent) result = "older"
  else if (update) {
    data = update
    try { fm.writeString(localFile, JSON.stringify(data)) } catch (_) { result = "storage" }
  }
  recordCheck(kind, started, result)
  return { data, result }
}

async function connect(link) {
  if (!/^[0-9a-f]{32}\.[0-9a-f]{64}(\.[0-9a-f]{32})?$/.test(link)) throw Error("Invalid link")
  const [channel, key, challenge] = link.split(".")
  const pairing = channel + "." + key
  if (challenge) {
    const join = new Request("https://ntfy.sh/qrg_join_" + channel)
    join.method = "POST"
    join.headers = { "Content-Type": "text/plain", Firebase: "no" }
    join.body = "join1." + challenge
    join.onRedirect = () => null
    join.timeoutInterval = 8
    const reply = await join.loadJSON()
    if (join.response.statusCode !== 200 || reply.message !== join.body) throw Error("Pairing failed")
  }
  for (let i = 0; i < 6; ++i) {
    if (challenge) await new Promise(resolve => Timer.schedule(2000, false, resolve))
    try {
      const first = await fetchSnapshot(pairing)
      return { pairing, first }
    } catch (error) {
      if (!challenge || i === 5) throw error
    }
  }
}

async function confirmPair(link) {
  const confirmation = new Alert()
  confirmation.title = "连接这台 Mac？"
  confirmation.message = "新版 Mac 每 5 分钟检查一次，读数变化时加密发送到 ntfy.sh，无变化时定期补发。小组件由 iOS 安排刷新。首次连接请保持两端窗口打开。"
  confirmation.addAction("连接")
  confirmation.addCancelAction("取消")
  if (await confirmation.presentAlert() !== 0) return
  let result
  try {
    result = await connect(link)
  } catch (_) {
    const alert = new Alert()
    alert.title = "未能完成配对"
    alert.message = "请确认两台设备可访问 ntfy.sh。等 Mac 显示已同步后重新扫码，或重新生成配对码。"
    alert.addAction("知道了")
    await alert.presentAlert()
    return
  }
  Keychain.set(syncKey, result.pairing)
  if (fm.fileExists(refreshFile)) fm.remove(refreshFile)
  fm.writeString(localFile, JSON.stringify(result.first))
  await showWidget(result.first.rings, "等待 Mac 读数", "")
}

async function remoteMain() {
  const linked = Keychain.contains(syncKey)
  const query = args.queryParameters || {}
  if (config.runsInApp && query.link) return await confirmPair(query.link)
  if (config.runsInApp && !(linked && query.refresh === "1")) {
    const menu = new Alert()
    menu.title = "Quota Rings Go"
    const saved = linked && savedSnapshot(Keychain.get(syncKey))
    menu.message = linked ? refreshSummary(saved)
      : "请用 iPhone 相机扫描 Mac 上的配对二维码，然后点屏幕上的 Scriptable 链接。"
    if (linked) menu.addAction("刷新并预览")
    menu.addAction("粘贴配对链接")
    menu.addAction("背景与磨砂")
    if (linked) menu.addDestructiveAction("断开并清除手机读数")
    menu.addCancelAction("关闭")
    const action = await menu.presentSheet()
    if (action < 0) return
    if (action === (linked ? 2 : 1)) {
      if (await editGlass()) await showWidget(saved ? saved.rings : noRings, linked ? "等待 Mac 更新" : "请扫描 Mac 上的配对码", "")
      return
    }
    if (linked && action === 3) {
      Keychain.remove(syncKey)
      if (fm.fileExists(localFile)) fm.remove(localFile)
      if (fm.fileExists(refreshFile)) fm.remove(refreshFile)
      return await showWidget(noRings, "请扫描 Mac 上的配对码", "")
    }
    if (!linked || action === 1) {
      const form = new Alert()
      form.title = "配对链接"
      form.addSecureTextField("粘贴 Mac 上复制的配对链接")
      form.addAction("继续")
      form.addCancelAction("取消")
      if (await form.presentAlert() !== 0) return
      const pairing = form.textFieldValue(0).trim().replace(/^scriptable:\/\/\/run\/QuotaRingsGo\?link=/, "")
      return await confirmPair(pairing)
    }
  }
  if (!linked) return await showWidget(noRings, "请扫描 Mac 上的配对码", "")
  const pairing = Keychain.get(syncKey)
  const tapped = args.widgetAction?.id === "refresh"
  const automatic = config.runsInWidget && !tapped
  // The interactive action is followed by a render. Reuse its freshly verified result.
  const lastManual = automatic && refreshHistory().manual
  const age = now() - lastManual?.started
  const recent = age >= 0 && age < 15 && (lastManual.result === "ok" || lastManual.result === "limited")
  const checked = recent ? { data: savedSnapshot(pairing), result: lastManual.result }
    : await refreshPhone(pairing, automatic ? "widget" : "manual")
  if (!checked) return
  const { data, result } = checked
  const cached = result !== "ok" && result !== "storage" && result !== "older"
  const warning = cached ? "离线缓存" : result === "storage" ? "缓存未保存" : ""
  const rings = data ? data.rings : noRings
  const shown = cached ? rings.map(r => ({ ...r, offline: true })) : rings
  await showWidget(shown, "等待 Mac 更新", warning, true)
}

await remoteMain()
Script.complete()
