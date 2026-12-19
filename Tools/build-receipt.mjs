// Build an offline, single-file view. Account data is injected in memory at open time.
import { readFile, writeFile, mkdir } from 'node:fs/promises'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const folder = fileURLToPath(new URL('../Receipt/', import.meta.url))
const read = file => readFile(resolve(folder, file), 'utf8')
const target = resolve(process.argv[2] || '.build/Receipt.html')
let html = await read('index.html')
for (const name of ['receipt.css', 'layout.js', 'marks.js', 'ink.js', 'folds.js', 'paper.js', 'view.js']) {
  const code = await read(name)
  if (!html.includes('/* ' + name + ' */') || /<\/(script|style)>/i.test(code)) throw Error(name)
  html = html.replace('/* ' + name + ' */', () => code)
}
const blossom = (await readFile(resolve(folder, '../OpenAI-Blossom.svg'), 'utf8')).match(/<path d="([-.0-9a-zA-Z ]+)"/)
if (!blossom) throw Error('Missing OpenAI icon path')
html = html.replace('__BLOSSOM_PATH__', () => blossom[1])
if (html.split('__QUOTA_RECEIPT_DATA__').length !== 2) throw Error('Missing receipt data placeholder')
await mkdir(dirname(target), { recursive: true })
await writeFile(target, html)
