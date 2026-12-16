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
// A separate gateway subtotal demonstrates overlapping usage, never added to local cost.
const gateway=source('Gateway',[['Gemini 3 Pro',18.70,56]],3)
gateway.kind='gateway'
gateway.basis='daily'
gateway.amounts=gateway.models[0].amounts=[amount(18.70,'charged')]
const demoData={...data,sources:[...data.sources,gateway],demo:true}
export {amount, source, codex, google, data, demoData}
