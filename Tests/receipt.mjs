import assert from 'node:assert/strict'
import {readFile, writeFile} from 'node:fs/promises'
import {Script} from 'node:vm'
import '../Receipt/layout.js'

const {make, text, money, groupsOf, streak} = ReceiptLayout
const html = await readFile('.build/Receipt.html','utf8')
assert.equal(html.split('__QUOTA_RECEIPT_DATA__').length,2)
assert(!html.includes('__BLOSSOM_PATH__'))
assert(html.includes("default-src 'none'"))
assert(!/(\ssrc=|<link\b|https?:\/\/|fetch\()/i.test(html))
for (const [,code] of html.matchAll(/<script>([\s\S]*?)<\/script>/g)) new Script(code)

// Synthetic activity, unrelated to any accounts or current price list.
const date='2026-12-16'
const amount=(value,origin='api',currency='USD')=>({origin,currency,value})
const source=(name, lines, days) => {
  const models=lines.map(([name, cost, requests])=>{
    const parts={input:requests*268,output:requests*115,cached:requests*4452,written:0}
    return {name,requests,priced:requests,amounts:[amount(cost)],splitCount:requests,
      parts,tokens:parts.input+parts.output+parts.cached}
  })
  return {name,day:date,activeDays:Array.from({length:days},(_,i)=>new Date(Date.parse(date)-i*86400000).toISOString().slice(0,10)),
    kind:'local',tokens:models.reduce((s,m)=>s+m.tokens,0),requests:models.reduce((s,m)=>s+m.requests,0),
    amounts:[amount(lines.reduce((s,l)=>s+l[1],0))],models,partial:false,basis:'models'}
}
const codex=source('Codex',[['GPT-5.3-Codex',115.25,728],['GPT-5.2',36.5,268],['GPT-5 mini',7.66,115]],40)
const claude=source('Claude Code',[['Claude Opus 4.6',38.62,282],['Claude Sonnet 4.5',25.01,207]],17)
const google=source('Antigravity',[['Gemini 3 Pro',4.22,216],['Gemini 3 Flash',.66,149]],10)
const data={date,time:'21:50',streak:40,sources:[codex,claude,google],storageError:false}
if (process.argv.includes('--demo')) {
  const json=JSON.stringify(data)
  await writeFile('.build/receipt/demo.json',json)
  await writeFile('.build/receipt/demo.html',html.replace('__QUOTA_RECEIPT_DATA__',Buffer.from(json).toString('base64')))
}
const [first]=make(data)
const front=text(first,false), back=text(first,true)
assert.equal(make(data).length,1)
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
assert.equal(streak(data,[{day:date,activeDays:[date,'2026-12-14']}]),1)
const gateway={...codex,kind:'gateway',name:'Test gateway',amounts:[amount(12,'charged','CNY')],basis:'daily'}
const mixed={...data,sources:[codex,gateway]}
assert.equal(groupsOf(mixed.sources).length,2)
const printed=text(make(mixed)[0])
assert.match(printed,/¥12\.00\n网关 · 实际扣费/)
assert.match(printed,/本机 · API 估算.*\$159\.41/)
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
