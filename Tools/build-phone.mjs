import { readFileSync, writeFileSync } from "node:fs"
import { build } from "../.build/go-deps/node_modules/esbuild/lib/main.js"
import { resolve } from "node:path"

const modules = resolve(".build/go-deps/node_modules")
const license = readFileSync(modules + "/@noble/ciphers/LICENSE", "utf8")
const base = readFileSync("iOS/QuotaRings.js", "utf8")
const entry = readFileSync("iOS/Remote/Phone.js", "utf8")
const end = base.lastIndexOf("\nawait main()")
if (end < 0) throw Error("Missing Scriptable entry point")
const bundled = await build({
  stdin: { contents: base.slice(0, end) + "\n" + entry, sourcefile: "QuotaRingsGo.js", resolveDir: process.cwd() },
  nodePaths: [modules],
  bundle: true, write: false, format: "esm", platform: "neutral", target: "es2022",
  treeShaking: true, legalComments: "none", charset: "utf8",
})
const output = bundled.outputFiles[0].text
if (/^(import|export) /m.test(output)) throw Error("The widget must be self-contained")
const header = base.split("\n").slice(0, 2).join("\n") + "\n// Quota Rings Go 1.6.12\n"
writeFileSync(process.argv[2], header + "/* @noble/ciphers\n" + license + "*/\n" + output)
