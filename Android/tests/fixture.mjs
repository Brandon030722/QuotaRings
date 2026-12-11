// Only the test APK includes this disposable, fully offline snapshot.
import { randomBytes, createCipheriv } from "node:crypto"
const channel = randomBytes(16).toString("hex")
const secret = randomBytes(32)
const nonce = randomBytes(12)
const sent = Math.floor(Date.now() / 1000)
const levels = [.84, .96, .65, .73]
const rings = ["codex", "gemini", "partner", "gateway"].map((icon, i) => ({
  icon, time: sent, level: levels[i]
}))
const cipher = createCipheriv("chacha20-poly1305", secret, nonce, { authTagLength: 16 })
const body = cipher.update(JSON.stringify({ version: 1, sent, rings }))
const packet = Buffer.concat([nonce, body, cipher.final(), cipher.getAuthTag()])
process.stdout.write(JSON.stringify({
  link: channel + "." + secret.toString("hex"),
  challenge: randomBytes(16).toString("hex"),
  envelope: { topic: "qrg_" + channel, event: "message", message: "qrg1." + packet.toString("base64") }
}))
