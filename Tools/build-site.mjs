// Run from the repository root after downloading the eight published release assets.
import { addReceipt } from "./receipt-demo.mjs"
import { createHash } from "node:crypto"
import {
  lstatSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync,
  rmdirSync, writeFileSync,
} from "node:fs"
import { dirname, join, posix } from "node:path"

const origin = "https://quota.youshu-archive.com"
const tag = "v1.6.12"
// Pin the verified release, including the exact file names and order in its manifest.
const manifestHash = "8622c6aefe8cab201b49785969b44d9485f493fdaa6a9c929ad70645d7bec36d"
const downloads = [
  "QuotaRings-macOS.zip", "QuotaRings-macOS.zip.sig", "QuotaRings-Windows.exe", "QuotaRings-Windows.exe.sig",
  "QuotaRings-Android.apk", "QuotaRings-iOS.zip", "QuotaRingsGo.js",
]
const sha256 = bytes => createHash("sha256").update(bytes).digest("hex")

function addRelease(files) {
  const source = join(".build", tag)
  if (!lstatSync(source).isDirectory()) throw Error("Expected a local release directory")
  const assets = []
  for (const name of [...downloads, "SHA256SUMS.txt"]) {
    const path = join(source, name)
    if (!lstatSync(path).isFile()) throw Error(`Expected a regular release file: ${name}`)
    const bytes = readFileSync(path)
    const hash = sha256(bytes)
    if (name === "SHA256SUMS.txt") {
      if (hash !== manifestHash) throw Error(`Untrusted manifest for ${tag}`)
      const computed = assets.map(a => a.digest.slice(7) + "  " + a.name + "\n").join("")
      if (!bytes.equals(Buffer.from(computed))) throw Error(`Checksum mismatch for ${tag}`)
    }
    const urlPath = `downloads/${tag}/${name}`
    files.set(urlPath, bytes)
    assets.push({ name, size: bytes.length, digest: "sha256:" + hash, browser_download_url: origin + "/" + urlPath })
  }
  const latest = { tag_name: tag, draft: false, prerelease: false, assets }
  files.set("latest.json", JSON.stringify(latest, null, 2) + "\n")
}

// Publish only frontend assets. Never copy the repository, raw build tree or local config.
const frontend = /\.(?:html|css|m?js|svg|ico|png|jpe?g|webp|avif|gif|woff2?|mp4|webm|webmanifest)$/i
const localOnly = /(?:^|[._-])(?:secrets?|credentials?|private|local|backup|node_modules|env)(?:[._-]|$)/i
const sensitive = /-----BEGIN [A-Z ]*PRIVATE KEY-----|\/Users\/[^/\s]+\/|qrg_(?:join_)?[a-f0-9]{32}|[a-f0-9]{32}\.[a-f0-9]{64}|\b(?:gh[pousr]_|github_pat_|sk-)[\w-]{24,}/i
function addWebsite(files, folder = "") {
  const path = join("Website", folder)
  if (!lstatSync(path).isDirectory()) throw Error("Expected a local Website directory")
  for (const entry of readdirSync(path, { withFileTypes: true })) {
    const name = entry.name
    if (name.startsWith(".") || localOnly.test(name)) continue
    if (entry.isSymbolicLink()) throw Error("Symbolic links are not allowed in Website")
    if (!folder && /^(downloads|latest\.json)$/i.test(name)) throw Error("Reserved release path in Website")
    const relative = posix.join(folder, name)
    if (entry.isDirectory()) {
      addWebsite(files, relative)
    } else if (entry.isFile() && (frontend.test(name) || ["robots.txt", "sitemap.xml"].includes(relative))) {
      const bytes = readFileSync(join(path, name))
      if (sensitive.test(bytes.toString("latin1"))) throw Error("Potential private data in Website")
      files.set(relative, bytes)
    }
  }
}

function publish(files) {
  const output = join(".build", "site")
  const previous = lstatSync(output, { throwIfNoEntry: false })
  if (previous && !previous.isDirectory()) throw Error("Invalid site output directory")
  const stage = mkdtempSync(join(".build", ".site-"))
  const next = join(stage, "new")
  const backup = join(stage, "previous")
  try {
    for (const [name, bytes] of files) {
      const path = join(next, name)
      mkdirSync(dirname(path), { recursive: true })
      writeFileSync(path, bytes, { flag: "wx" })
    }
    if (previous) renameSync(output, backup)
    try {
      renameSync(next, output)
    } catch (error) {
      if (previous) renameSync(backup, output)
      throw error
    }
    if (previous) console.log("Previous site retained at", backup)
  } finally {
    // Only discard our own incomplete build. A prior output is never deleted.
    rmSync(next, { recursive: true, force: true })
    if (!readdirSync(stage).length) rmdirSync(stage)
  }
}

if (!lstatSync(".build").isDirectory()) throw Error("Expected a local .build directory")
const files = new Map()
addRelease(files)
addWebsite(files)
if (files.get("index.html")?.includes("/receipt.html")) addReceipt(files, tag)
if (!files.get("index.html")?.length) throw Error("Missing Website/index.html")
publish(files)
console.log(`Built .build/site with ${files.size} files and verified downloads for ${tag}`)
