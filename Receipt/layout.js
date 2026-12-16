// Logical units are independent of the screen backing scale and printer DPI.
;(() => {
  'use strict'
  const W = 416, maxHeight = 1200
  const origins = {
    charged:['实际扣费','Charged'], gateway:['网关折算','Gateway rate'],
    custom:['自定估算','Custom est.'], api:['API 估算','API est.'], proxy:['代理估算','Proxy est.']
  }
  const tr = lang => (zh, en) => lang === 'zh' ? zh : lang === 'en' ? en : zh + ' / ' + en
  const num = n => n == null ? '—' : n.toLocaleString('en-US')
  function money(item) {
    if (!item) return '—'
    const sign = item.currency === 'CNY' ? '¥' : '$'
    return item.value > 0 && item.value < 0.01 ? '<' + sign + '0.01'
      : sign + item.value.toLocaleString('en-US', {minimumFractionDigits:2,maximumFractionDigits:2})
  }
  const key = a => a.origin + '/' + a.currency
  function sum(rows, field) {
    if (!rows.length || rows.some(row => row[field] == null)) return null
    return rows.reduce((v, row) => v + row[field], 0)
  }
  const day = date => Date.parse(date + 'T00:00:00Z') / 86400000
  function streak(data, selected) {
    if (selected.length === data.sources.length && Number.isInteger(data.streak)) return data.streak
    const days = new Set()
    for (const source of selected) {
      // Use distance from each source's billing day, even when the clocks differ.
      for (const date of source.activeDays || [source.day]) days.add(day(source.day) - day(date))
    }
    let i = 0
    while (days.has(i)) i++
    return i
  }
  // A local log and a gateway can describe the same calls. Keep both ledgers
  // independent. Never sum unlike price bases, currencies, or daily + model fees.
  function groupsOf(sources) {
    return ['local','gateway'].map(kind => {
      const rows = sources.filter(s => s.kind === kind)
      const models = rows.flatMap(s => s.models)
      const totals = new Map()
      let partial = false
      for (const s of rows) {
        partial ||= !s.amounts.length || (s.partial && s.basis !== 'daily')
        for (const a of s.amounts) {
          let item = totals.get(key(a))
          if (!item) totals.set(key(a),item = {...a, value:0,kind})
          item.value += a.value
        }
      }
      const tokens = sum(rows,'tokens')
      // Avoid extrapolating token splits from a subset of the day's requests.
      const full = models.length && models.every(m => m.parts && m.requests === m.splitCount &&
        m.tokens === m.parts.input + m.parts.output + m.parts.cached + m.parts.written) &&
        rows.every(s => s.tokens === sum(s.models,'tokens'))
      const parts = full && models.map(m => m.parts)
      return {kind, rows, tokens, requests:sum(rows,'requests'), models, partial,
        totals:[...totals.values()].map(a => ({...a,partial})),
        split:parts && {input:sum(parts,'input'), output:sum(parts,'output'),
          cached:sum(parts,'cached'), written:sum(parts,'written')}}
    }).filter(g => g.rows.length)
  }

  function make(data, lang = 'zh', selected = data.sources) {
    const t = tr(lang), groups = groupsOf(selected)
    const kindLabel = kind => kind === 'local' ? t('本机','Local') : t('网关','Gateway')
    const part = t('部分','Partial')
    const tokenLabel = lang==='both' ? '总量 / TOKENS' : t('TOKEN 总量','TOTAL TOKENS')
    const label = a => t(...origins[a.origin])
    const plural = groups.length > 1
    const scope = kind => plural ? kindLabel(kind) + ' · ' : ''
    // Keep the local subtotal in the large type. Rank pricing evidence only
    // within each ledger, so a gateway charge cannot displace a local estimate.
    const order = Object.keys(origins)
    const totals = groups.flatMap(g => [...g.totals].sort((a,b) =>
      order.indexOf(a.origin) - order.indexOf(b.origin)))
    const main = totals[0]
    const caption = a => scope(a.kind) + label(a) + (a.partial ? ' · ' + part : '')
    const pages = []
    let page, y
    function line(row, h = 21) {
      page.rows.push({...row,y:y+h/2})
      y += h
    }
    function rule(gap = 20) { line({rule:true},gap) }
    function pair(left, value, h = 21, extra = {}) { line({left,value,...extra},h) }
    function center(front, size, weight, height, more = {}) {
      line({center:front,size,weight,...more},height)
    }
    function finish() {
      rule(26)
      page.height = Math.ceil(y + 21)
    }
    function open() {
      if (page) finish()
      pages.push(page = {width:W, rows:[]})
      y = 22
      const title = (zh,en) => lang === 'en' ? en : zh
      const brand = data.demo ? 'QUOTA RINGS · DEMO' : 'QUOTA RINGS'
      center(title('每日 AI 账单','DAILY AI RECEIPT'),lang === 'en'?24:28,750,38,
        {reverse:title('用量明细','TOKEN DETAILS'),spacing:lang === 'en'?0.5:1.6})
      center(lang === 'both' ? 'DAILY AI RECEIPT · '+brand : brand,10.6,600,19,
        {reverse:lang === 'both'?'TOKEN DETAILS · '+brand:brand,spacing:1.35,muted:true})
      y += 9
      const date = lang === 'zh' ? data.date.replace(/-(\d\d)-(\d\d)/,'年$1月$2日') : data.date
      pair(t('日期','Date'),date)
      pair(t('开具','Issued'),date + ' ' + data.time)
      rule(22)
    }
    function room(h) {
      if (y+h > maxHeight-48) { open(); return true }
      return false
    }
    open()
    const time = streak(data,selected)
    const unit = time===1 ? 'day':'days'
    const duration = lang === 'en' ? ' '+unit : lang === 'both'?' 天 / '+unit:' 天'
    const headline = main && (totals.length>1 || plural || main.partial)
      ? t('费用小计','Subtotal') : t('API 总费用','API total')
    const placeholder = data.storageError ? t('记录异常','History unavailable')
      : selected.length ? t('未计价','Unpriced') : t('暂无记录','No records')
    center(headline,13,550,23,{spacing:lang==='zh'?1.7:0.55,reverse:tokenLabel})
    const focus = groups.find(g => g.kind === main?.kind) || groups[0]
    center(money(main),53,780,64,{reverse:num(focus?.tokens),reverseSize:40})
    center(main ? caption(main) : placeholder,11.5,550,19,
      {reverse:focus ? kindLabel(focus.kind) : placeholder,muted:true,spacing:.45})
    if (totals.length>1) y+=5
    for (const [index,a] of totals.slice(1).entries()) {
      room(22)
      const other = index===0 && groups.find(g=>g!==focus)
      pair(caption(a),money(a),21,{size:12.3, reverse:other ? num(other.tokens) : '',
        reverseLeft:other ? scope(other.kind)+tokenLabel : ''})
    }
    if (data.storageError && main) center(t('记录异常','History unavailable'),11,600,18)
    rule(23)
    pair(t('连续使用','Usage streak'),selected.length ? num(time)+duration : '—')
    if (!groups.length) pair(t('请求数','Requests'),'—')
    for (const g of groups) pair(scope(g.kind)+t('请求数','Requests'),num(g.requests))
    const modelCount = new Set(selected.flatMap(s => s.models.map(m => m.name.toUpperCase()))).size
    pair(t('模型数','Models'),num(modelCount || null))
    pair(t('来源数','Sources'),num(selected.length))
    rule(21)

    function heading() {
      pair(lang==='both' ? '模型 / MODEL' : t('AGENT / 模型','AGENT / MODEL'),t('费用','COST'),25,
        {reverse:lang==='both'?'请求 / CALLS · TOKENS':t('请求 · TOKEN','CALLS · TOKENS'),size:12.2,muted:true,weight:550})
    }
    function detail(row, model, source) {
      const amounts = row.amounts.length ? row.amounts : [null]
      for (let i=0; i<amounts.length; i++) {
        const a = amounts[i]
        const different = a && (model ? !source.amounts.some(v=>key(v)===key(a))
          || source.amounts.length>1 : totals.length>1 || !main || key(a)!==key(main))
        const partial = a && (model ? row.priced<row.requests : row.partial && row.basis!=='daily')
        const info = [different ? label(a):'',partial ? part:''].filter(Boolean).join(' · ')
        const name = row.name.toUpperCase()
        const sub = i===0 && !model && (plural || source.day!==data.date) ?
          [plural?kindLabel(source.kind):'', source.day!==data.date?source.day:''].filter(Boolean).join(' · '):''
        const inline = info && lang!=='both' && (i>0 || name.length<19) && money(a).length<13
        pair(i ? '' : name,inline ? info+'  '+money(a) : money(a),model ? 23 : 27,{
          reverse:i ? '' : num(row.requests)+' · '+num(row.tokens),
          mark:i ? null : model ? row.name : source.kind==='gateway'?'gateway':row.name,
          indent:model ? 40 : 20,size:model ? 12.7 : 14, weight:model ? 470 : 690,
          muted:model
        })
        if ((info && !inline) || sub) pair(sub,inline ? '' : info,16,{size:10.8,indent:model?40:20,muted:true,reverse:''})
      }
    }
    room(113)
    heading()
    if (!selected.length) center(placeholder,13,500,80,{muted:true})
    for (const s of groups.flatMap(g => g.rows)) {
      const count=sum(s.models,'requests') || 0
      const coverage=s.requests != null && count!==s.requests
      const summary=s.basis==='daily' || coverage
      if (room(Math.max(s.amounts.length,1)*43 + (s.models.length?Math.max(s.models[0].amounts.length,1)*39:0)+30)) heading()
      y += 4
      detail(s,false,s)
      if (summary) pair(s.basis==='daily' ? t('日汇总','Daily total') : t('明细','Itemized'),
        (coverage ? (s.basis==='daily' ? t('明细','Items')+' ' : '')+num(count)+' / '+num(s.requests) : ''),
        18,{size:11,indent:20,muted:true})
      for (const m of s.models) {
        if (room(Math.max(m.amounts.length,1)*39)) {
          heading()
          pair(s.name.toUpperCase(),t('续','CONT.'),25,{weight:650})
        }
        detail(m,true,s)
      }
      y += 5
    }
    for (const g of groups) {
      room(g.split?150:50)
      rule(20)
      pair(scope(g.kind)+tokenLabel,num(g.tokens),23,{weight:650})
      if (g.split) {
        const {input,output,cached,written}=g.split
        pair(t('输入','Input'),num(input))
        pair(t('输出','Output'),num(output))
        pair(t('缓存读取','Cache read'),num(cached))
        if (written) pair(t('缓存写入','Cache write'),num(written))
        if (input+cached+written) pair(t('缓存命中率','Cache hit rate'),
          (100*cached/(input+cached+written)).toFixed(1).replace(/\.0$/,'')+'%')
      }
    }
    finish()
    pages.forEach((p,i) => {
      if (pages.length>1) p.rows.push({center:(i+1)+' / '+pages.length, y:p.height-22, size:11,muted:true})
    })
    return pages
  }

  function face(ticket, back) {
    return ticket.rows.map(r => back && r.reverse != null ?
      {...r, left:r.reverseLeft ?? r.left, [r.center!=null?'center':'value']:r.reverse, size:r.reverseSize || r.size} : r)
  }
  function text(ticket, back) {
    return face(ticket,back).map(r=>r.center || [r.left, r.value].filter(Boolean).join('    ')).filter(Boolean).join('\n')
  }
  globalThis.ReceiptLayout = {make,groupsOf,streak,money,text,face}
})()
