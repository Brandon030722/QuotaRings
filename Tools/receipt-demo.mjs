import { readFileSync } from 'node:fs'
import { data } from '../Tests/receipt-fixture.mjs'

// Share the desktop view, but ship external scripts and styles to respect the
// site's strict CSP. Never read the user's generated receipts or build folder.
const read = path => readFileSync(new URL('../' + path, import.meta.url), 'utf8')

export function addReceipt(files, tag) {
  const version = encodeURIComponent(tag.replace(/^v/, ''))
  const template = read('Receipt/index.html')
  const scriptFiles = [...template.matchAll(/<script>\/\* ([a-z]+\.js) \*\/\s*<\/script>/g)].map(match => match[1])
  if (scriptFiles.at(-1) !== 'view.js' || !template.includes('__QUOTA_RECEIPT_DATA__')) throw Error('Unexpected receipt template')
  const blossom = read('OpenAI-Blossom.svg').match(/<path d="([-.0-9a-zA-Z ]+)"/)?.[1]
  if (!blossom) throw Error('Missing receipt icon')
  const snapshot = Buffer.from(JSON.stringify({ ...data, demo:true })).toString('base64')
  const scripts = scriptFiles.map(name => read('Receipt/' + name)).join('\n;\n')
  const js = 'window.receiptSnapshot = "' + snapshot + '"\n;\n' + scripts.replace('__BLOSSOM_PATH__', () => blossom)
  const page = template
    .replace(/<meta http-equiv="Content-Security-Policy".*?>/, '<meta name="robots" content="noindex">')
    .replace('<style>/* receipt.css */</style>', `<link rel="icon" href="/assets/ring-32.png">
<link rel="stylesheet" href="/assets/receipt.css?v=${version}">
<script defer src="/assets/receipt.js?v=${version}"></script>`)
    .replace(/<script>[\s\S]*?<\/script>\s*/g, '')
    .replace('<header>', `<div class="sample-bar">
  <a href="/#features"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="m14 5-7 7 7 7"/></svg>Quota Rings</a>
  <span>模拟样张 · DEMO</span>
</div>
<header>`)
  if (page.includes('__QUOTA_RECEIPT_DATA__') || !page.includes('/assets/receipt.js') ||
      page.includes('<style>') || page.includes('<script>')) throw Error('Unexpected inline receipt content')
  for (const [path, value] of [
    ['receipt.html', page],
    ['assets/receipt.css', read('Receipt/receipt.css') + '\n' + read('Website/.receipt-demo.css')],
    ['assets/receipt.js', js],
  ]) {
    if (files.has(path)) throw Error('Reserved demo asset: ' + path)
    files.set(path, Buffer.from(value))
  }
}
