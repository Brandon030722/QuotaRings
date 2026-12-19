import assert from 'node:assert/strict'
import {readFile, writeFile} from 'node:fs/promises'
import {Script} from 'node:vm'
import '../Receipt/layout.js'
import {amount, source, codex, google, data, demoData} from './receipt-fixture.mjs'

const {make, text, money, groupsOf, streak} = ReceiptLayout
const html = await readFile('.build/Receipt.html','utf8')
assert.equal(html.split('__QUOTA_RECEIPT_DATA__').length,2)
assert(!html.includes('__BLOSSOM_PATH__'))
assert(html.includes("default-src 'none'"))
assert(!/(\ssrc=|<link\b|https?:\/\/|fetch\()/i.test(html))
for (const [,code] of html.matchAll(/<script>([\s\S]*?)<\/script>/g)) new Script(code)

if (process.argv.includes('--demo')) {
  const json=JSON.stringify(demoData)
  await writeFile('.build/receipt/demo.json',json)
  await writeFile('.build/receipt/demo.html',html.replace('__QUOTA_RECEIPT_DATA__',Buffer.from(json).toString('base64')))
}
const [sample]=make(demoData)
assert.match(text(sample),/QUOTA RINGS · DEMO[\s\S]*\$227\.92\n本机 · API 估算\n网关 · 实际扣费 +\$18\.70/)
const [first]=make(data)
const front=text(first,false), back=text(first,true)
assert.equal(make(data).length,1)
for (const side of [true,false]) {
  assert.match(text(make({...data,demo:true})[0],side),/QUOTA RINGS · DEMO/)
  assert(!text(first,side).includes('DEMO'))
}
assert.match(front,/每日 AI 账单[\s\S]*日期.*2026年12月16日[\s\S]*开具.*21:50/)
assert.match(front,/\$227\.92\nAPI 估算/)
assert.match(front,/连续使用.*40 天\n请求数.*1,965/)
assert.match(back,/用量明细[\s\S]*请求 · TOKEN/)
assert(!back.includes('$227.92'))
assert.match(front,/缓存命中率.*94\.3%/)
assert.equal(first.rows.filter(r=>r.mark).length,10)
assert.equal(money(amount(0)),'$0.00')
assert.equal(money(amount(.003)),'<$0.01')
assert.equal(money(undefined),'—')
const english=text(make(data,'en')[0])
assert.match(english,/Usage streak.*40 days\nRequests.*1,965/)
assert(!/\p{Script=Han}/u.test(english))
assert.match(text(make(data,'both')[0]),/连续使用 \/ Usage streak/)
assert.equal(streak(data,[google]),10)
assert.equal(streak(data,[{day:data.date,activeDays:[data.date,'2026-12-14']}]),1)
const gateway={...codex,tokens:9921,kind:'gateway',name:'Test gateway',amounts:[amount(12,'charged','CNY')],basis:'daily'}
const mixed={...data,sources:[codex,gateway]}
assert.equal(groupsOf(mixed.sources).length,2)
const printed=text(make(mixed)[0])
assert.match(printed,/\$159\.41\n本机 · API 估算\n网关 · 实际扣费.*¥12\.00/)
for (const lang of ['zh','en','both']) {
  const ticket=make(mixed,lang,[gateway,codex])[0]
  const big=ticket.rows.find(r=>r.center==='$159.41')
  const small=ticket.rows.find(r=>r.left?.includes(lang==='en'?'Gateway':'网关') && r.value==='¥12.00')
  assert(big && small && big.size>small.size*3 && big.y<small.y)
  assert(text(ticket).indexOf('CODEX') < text(ticket).indexOf('TEST GATEWAY'))
  assert.equal(ticket.rows.find(r=>r.center && r.size===big.size).reverse,numTokens(codex))
  assert.equal(small.reverse,numTokens(gateway))
  assert(make(mixed,lang,[gateway])[0].rows.some(r=>r.center==='¥12.00' && r.size===big.size))
}
function numTokens(s) { return s.tokens.toLocaleString('en-US') }
for (const [local,expected] of [
  [{...codex,amounts:[amount(0)]},'$0.00'],
  [{...codex,amounts:[amount(.003)],partial:true},'<$0.01'],
  [{...codex,amounts:[amount(7,'custom','CNY')]},'¥7.00'],
  [{...codex,amounts:[amount(8,'charged')]},'$8.00'],
  [{...codex,amounts:[]},'¥12.00']
]) {
  assert.equal(make(mixed,'zh',[gateway,local])[0].rows.find(r=>r.size>40).center,expected)
}
assert(!printed.includes('171.41'))
assert(!/[$¥]/.test(text(make(mixed,'both')[0],true)))
const sparse={...gateway,requests:1700,models:[gateway.models[0]]}
assert.match(text(make({...data,sources:[sparse]})[0]),/日汇总.*明细 728 \/ 1,700/)
assert.match(printed,/本机 · 请求数.*1,111\n网关 · 请求数.*1,111/)
const unknown={...codex,requests:null,partial:true,amounts:[],models:[]}
const unpriced=text(make({...data,sources:[unknown]})[0])
assert.match(unpriced,/未计价[\s\S]*请求数.*—/)
assert(!unpriced.includes('$0'))
assert.match(unpriced,/模型数.*—/)
assert(!unpriced.includes('缓存命中率'))
assert.match(text(make({...data,sources:[unknown,codex]})[0]),/API 估算 · 部分/)
assert.match(text(make({...data,sources:[]})[0]),/暂无记录/)
const many=source('Gateway',Array.from({length:150},(_,i)=>['ID_'+i.toString().padStart(3,'0'),.1,1]),7)
const pages=make({...data,sources:[many]})
assert(pages.length>2)
assert(pages.every(p=>p.height<=1200))
assert.equal(new Set(pages.map(p=>text(p)).join('').match(/ID_\d+/g)).size,150)
assert.equal(pages.map(p=>text(p)).join('').match(/ID_\d+/g).length,150)
console.log('PASS receipt layout, dates, streak, pricing, scopes, missing data, languages and pagination')
await import('./paper.mjs')
