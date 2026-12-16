// Offline integration check. All edits, including negative cases, use a temporary copy.
import assert from "node:assert/strict"
import { spawnSync } from "node:child_process"
import { createHash } from "node:crypto"
import {
  appendFileSync, copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync,
  readdirSync, rmSync, symlinkSync, writeFileSync,
} from "node:fs"
import { tmpdir } from "node:os"
import { join, resolve } from "node:path"

const tag = "v1.6.12"
const source = resolve(".build", tag)
const tool = resolve("Tools/build-site.mjs")
const root = mkdtempSync(join(tmpdir(), "quota-site-test-"))
const release = join(root, ".build", tag)
const web = join(root, "Website")
const site = join(root, ".build", "site")
const names = [
  "QuotaRings-macOS.zip", "QuotaRings-macOS.zip.sig", "QuotaRings-Windows.exe", "QuotaRings-Windows.exe.sig",
  "QuotaRings-Android.apk", "QuotaRings-iOS.zip", "QuotaRingsGo.js", "SHA256SUMS.txt",
]
const read = (...parts) => readFileSync(join(...parts))
const sha256 = data => createHash("sha256").update(data).digest("hex")
function build(reason) {
  const run = spawnSync(process.execPath, [tool], { cwd: root, encoding: "utf8" })
  if (!reason) return assert.equal(run.status, 0, run.stderr)
  assert.notEqual(run.status, 0, "Expected invalid input to stop publication")
  assert.match(run.stderr, reason)
  assert.equal(read(site, "index.html").toString(), "published")
}

try {
  mkdirSync(release, { recursive: true })
  mkdirSync(join(web, "assets"), { recursive: true })
  for (const name of names) copyFileSync(join(source, name), join(release, name))
  writeFileSync(join(release, "unpublished.js"), "exclude")
  writeFileSync(join(web, "index.html"), "published")
  writeFileSync(join(web, "assets", "site.css"), "body {}")
  for (const name of [".hidden.js", "private.js", "notes.md", ".env", "credentials.json"]) {
    writeFileSync(join(web, name), "exclude")
  }
  build()
  assert.deepEqual(readdirSync(site).sort(), ["assets", "downloads", "index.html", "latest.json"])
  assert.equal(read(site, "assets", "site.css").toString(), "body {}")
  assert.deepEqual(readdirSync(join(site, "downloads", tag)).sort(), [...names].sort())
  const latest = JSON.parse(read(site, "latest.json"))
  assert.equal(latest.tag_name, tag)
  assert.equal(latest.draft, false)
  assert.equal(latest.prerelease, false)
  assert.deepEqual(latest.assets.map(a => a.name), names)
  for (const asset of latest.assets) {
    const bytes = read(source, asset.name)
    assert.ok(read(site, "downloads", tag, asset.name).equals(bytes))
    assert.equal(asset.size, bytes.length)
    assert.equal(asset.digest, "sha256:" + sha256(bytes))
    assert.equal(asset.browser_download_url, `https://quota.youshu-archive.com/downloads/${tag}/${asset.name}`)
  }
  assert.equal(latest.assets.find(a => a.name.endsWith(".sig")).size, 64)
  assert.match(read(release, "QuotaRings-Windows.exe.sig").toString(), /^1\.6\.12\n[A-Za-z0-9+/]{86}==\n$/)
  // The Windows program and its detached signature must stay paired in this release.
  assert.equal(sha256(read(release, "QuotaRings-Windows.exe")), "0f888fdd1537393ed899c8e06b5b67521b781a62e2f61492747d8fdd55126366")
  assert.equal(sha256(read(release, "QuotaRings-Windows.exe.sig")), "2ec8da68ac20ce08f126f3fd2a036a8bdc6deb599768020532afec28a8e6401c")
  // Pin the new APK, iPhone installation kit and matching standalone script.
  assert.equal(sha256(read(release, "QuotaRings-Android.apk")), "99ba9c6cd60c511136e3fdb1aea27f6e2d114d5c39735c23d4d7233907de3a54")
  assert.equal(sha256(read(release, "QuotaRings-iOS.zip")), "c880bf2d0ed34a239b5c5cfb557f344c796fda46401d364c452fb169b5d0c2c9")
  assert.equal(sha256(read(release, "QuotaRingsGo.js")), "6d82bf667211d598aa817c95524152f8cbf30ca187c31463d4cdcce9392f07ab")

  writeFileSync(join(web, "index.html"), "replacement")
  const archive = join(release, names[0])
  const manifest = join(release, "SHA256SUMS.txt")
  appendFileSync(archive, "unexpected data")
  build(/Checksum mismatch/)
  writeFileSync(manifest, read(manifest).toString().replace(/^[0-9a-f]{64}/, sha256(read(archive))))
  build(/Untrusted manifest/)
  copyFileSync(join(source, names[0]), archive)
  copyFileSync(join(source, "SHA256SUMS.txt"), manifest)

  const asset = join(web, "assets", "test.js")
  symlinkSync(archive, asset)
  build(/Symbolic links/)
  rmSync(asset)
  writeFileSync(asset, "qrg_" + "0".repeat(32))
  build(/Potential private data/)
  rmSync(asset)
  writeFileSync(join(site, "previous.txt"), "keep")
  build()
  assert.equal(read(site, "index.html").toString(), "replacement")
  assert.ok(!existsSync(join(site, "previous.txt")))
  const backup = readdirSync(join(root, ".build")).find(name => name.startsWith(".site-"))
  assert.equal(read(root, ".build", backup, "previous", "previous.txt").toString(), "keep")
  console.log("PASS site packaging, pinned manifest, download bytes, privacy checks and previous build preservation")
} finally {
  rmSync(root, { recursive: true, force: true })
}
