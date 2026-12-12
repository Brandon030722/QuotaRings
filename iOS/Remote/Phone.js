// Built together with the desktop widget's drawing functions and the bundled cipher.
import { chacha20poly1305 } from "@noble/ciphers/chacha.js"

const syncKey = "quota-rings.encrypted.v1"
const localFile = fm.joinPath(fm.documentsDirectory(), "QuotaRingsGo-cache.json")
const noRings = [{}, {}, {}, {}]

async function fetchSnapshot(pairing) {
  if (!/^[0-9a-f]{32}\.[0-9a-f]{64}$/.test(pairing)) throw Error("Invalid pairing")
  const [channel, hexKey] = pairing.split(".")
  const request = new Request("https://ntfy.sh/qrg_" + channel + "/json?poll=1&since=latest")
  request.timeoutInterval = 8
  request.headers = { "Cache-Control": "no-cache" }
  request.onRedirect = () => null
  const body = await request.loadString()
  if (request.response.statusCode !== 200 || !body || body.length > 8192) throw Error("No data")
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
    if (saved.channel === pairing.split(".")[0] && saved.rings.length === 4) return saved
  } catch (_) {}
  return null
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
  fm.writeString(localFile, JSON.stringify(result.first))
  await showWidget(result.first.rings, "等待 Mac 读数", "")
}

async function remoteMain() {
  const linked = Keychain.contains(syncKey)
  if (config.runsInApp) {
    const incoming = args.queryParameters && args.queryParameters.link
    if (incoming) return await confirmPair(incoming)
    const menu = new Alert()
    menu.title = "Quota Rings Go"
    const saved = linked && savedSnapshot(Keychain.get(syncKey))
    menu.message = linked ? readingStatus(saved ? saved.rings : noRings, "等待 Mac 更新", "", true)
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
  let data = savedSnapshot(pairing)
  let warning = ""
  try {
    const update = await fetchSnapshot(pairing)
    if (data && data.sent > update.sent) throw Error("Outdated message")
    if (!Keychain.contains(syncKey) || Keychain.get(syncKey) !== pairing) return
    data = update
    fm.writeString(localFile, JSON.stringify(data))
  } catch (_) {
    warning = "离线缓存"
  }
  const rings = data ? data.rings : noRings
  if (warning) for (const ring of rings) ring.offline = true
  await showWidget(rings, "等待 Mac 更新", warning)
}

await remoteMain()
Script.complete()
