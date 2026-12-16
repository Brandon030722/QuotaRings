;(() => {
  'use strict'
  const $ = selector => document.querySelector(selector)
  const snapshot=JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(window.receiptSnapshot), c=>c.charCodeAt(0))))
  delete window.receiptSnapshot
  const bridge=window.webkit?.messageHandlers?.receipt
  const desk=$('#desk'), sheet=$('#sheet'), nav=$('nav'), filter=$('#filter'), menu=$('#sources')
  const selected=new Set(snapshot.sources), languages=[...document.querySelectorAll('[data-lang]')]
  let lang=window.receiptLanguage || 'zh', pages, page=0, textures, enlarged=false
  const labels={
    languages:['语言','Language'], filter:['来源','Sources'], flip:['翻面','Flip'],
    scale:['缩放','Zoom'], save:['保存图片','Save PNG'], print:['打印','Print'],
    previous:['上一页','Previous'], next:['下一页','Next']
  }
  const scene = new PaperScene(sheet,{
    onGrab:held=>sheet.classList.toggle('grab',held),
    onFlip:back=>{
      $('#flip').setAttribute('aria-pressed',String(back))
      updateSide()
    }
  })
  function updateSide() {
    $('#reading').textContent=ReceiptLayout.text(pages[page],scene.back)
    $('#printout').replaceChildren()
  }
  function size() {
    const ticket=pages[page], ratio=ticket.height/ticket.width
    const space=desk.clientHeight - (nav.hidden ? 124 : 150)
    const desired=enlarged ? 550 : Math.max(350,Math.min(464,space/ratio))
    const width=Math.floor(Math.min(Math.max(enlarged ? 465 : 220,desk.clientWidth-58),desired))
    const height=Math.round(width*ratio)
    sheet.style.width=Math.min(width+300,Math.max(width+20,desk.clientWidth-38))+'px'
    sheet.style.height=height+70+'px'
    scene.setPages(...textures,{width,height})
    desk.scrollLeft=(desk.scrollWidth-desk.clientWidth)/2
  }
  function show(feed=false) {
    const ticket=pages[page]
    nav.hidden=pages.length===1
    $('#pageNo').textContent=(page+1)+' / '+pages.length
    $('#previous').disabled=page===0
    $('#next').disabled=page===pages.length-1
    $('#stage').style.paddingBottom=nav.hidden?'':'30px'
    textures=[false,true].map(side=>ReceiptInk.render(ticket,side))
    size()
    updateSide()
    desk.scrollTop=0
    if (feed) {
      sheet.classList.remove('feed')
      void sheet.offsetWidth
      sheet.classList.add('feed')
    }
  }
  const translate=(zh,en) => lang==='en' ? en : lang==='zh' ? zh : zh+' / '+en
  function refresh(reset=true) {
    pages=ReceiptLayout.make(snapshot,lang,snapshot.sources.filter(s=>selected.has(s)))
    page=reset ? 0 : Math.min(page,pages.length-1)
    show(reset)
  }
  function choices() {
    menu.replaceChildren()
    const checkboxes=[]
    function add(text,source) {
      const label=document.createElement('label'), input=document.createElement('input'), span=document.createElement('span')
      input.type='checkbox'
      input.checked=source ? selected.has(source) : selected.size===snapshot.sources.length
      input.indeterminate=!source && selected.size!==snapshot.sources.length
      span.textContent=text
      label.append(input,span)
      menu.append(label)
      checkboxes.push(input)
      input.addEventListener('change',()=>{
        if (!source) {
          snapshot.sources.forEach(s=>selected.add(s))
        } else if (input.checked) selected.add(source)
        else if (selected.size>1) selected.delete(source)
        checkboxes[0].checked=selected.size===snapshot.sources.length
        checkboxes[0].indeterminate=!checkboxes[0].checked
        snapshot.sources.forEach((s,i)=>checkboxes[i+1].checked=selected.has(s))
        refresh()
      })
    }
    add(translate('全部来源','All sources'))
    snapshot.sources.forEach(s=>add(s.name,s))
    filter.disabled=snapshot.sources.length<2
  }
  function setLanguage(value,first=false) {
    lang=value
    document.documentElement.lang=lang==='en'?'en':'zh-CN'
    document.title=translate('每日 AI 账单','Daily AI Receipt')
    for (const [id,names] of Object.entries(labels)) $('#'+id).setAttribute('aria-label',translate(...names))
    for (const el of languages) el.setAttribute('aria-pressed',String(lang===el.dataset.lang))
    if (!first) bridge?.postMessage({action:'language',value:lang})
    choices()
    refresh(first)
  }
  function toggle(open) {
    menu.hidden=!open
    filter.setAttribute('aria-expanded',String(open))
  }
  function save() {
    const url=textures[Number(scene.back)].toDataURL('image/png')
    if (bridge) {
      bridge.postMessage({action:'save',value:url.split(',')[1],back:String(scene.back),page:pages.length>1 ? String(page+1) : ''})
    } else {
      const link=document.createElement('a')
      link.href=url
      link.download='QuotaRings-'+snapshot.date+(pages.length>1?'-'+(page+1):'')+(scene.back?'-back':'')+'.png'
      link.click()
    }
  }
  function prepare() {
    const printout=$('#printout')
    if (!printout.children.length) {
      for (const ticket of pages) {
        const image=new Image()
        image.src=ReceiptInk.render(ticket,scene.back,true).toDataURL('image/png')
        image.alt=ReceiptLayout.text(ticket,scene.back)
        printout.append(image)
      }
    }
    return [...printout.children]
  }
  async function print() {
    const button=$('#print')
    if(button.disabled) return
    button.disabled=true
    try {
      const images=prepare()
      await Promise.all(images.map(image=>image.decode()))
      if (!images[0].isConnected) return
      if (bridge) bridge.postMessage({action:'print',images:images.map(image=>image.src.split(',')[1])})
      else window.print()
    } finally { button.disabled=false }
  }
  function go(by) {
    if (page+by>=0 && page+by<pages.length) { page+=by; show(true) }
  }
  languages.forEach(el=>el.onclick=()=>setLanguage(el.dataset.lang))
  filter.onclick=()=>toggle(menu.hidden)
  document.addEventListener('pointerdown',e=>{if(!menu.contains(e.target)&&!filter.contains(e.target)) toggle(false)})
  $('#flip').onclick=()=>scene.flip()
  $('#scale').onclick=()=>{
    enlarged=!enlarged
    $('#scale').setAttribute('aria-pressed',String(enlarged))
    size()
  }
  $('#save').onclick=save
  $('#print').onclick=print
  $('#previous').onclick=()=>go(-1)
  $('#next').onclick=()=>go(1)
  window.addEventListener('keydown',e=>{
    if (e.key==='Escape') toggle(false)
    if (e.metaKey||e.ctrlKey) {
      if (e.key==='p') {e.preventDefault();print()}
      if (e.key==='s') {e.preventDefault();save()}
    } else if(!e.target.closest('input,button')) {
      if (e.key===' ') {e.preventDefault();scene.flip()}
      if (e.key==='ArrowLeft') go(-1)
      if (e.key==='ArrowRight') go(1)
    }
  })
  window.addEventListener('beforeprint',prepare)
  window.addEventListener('resize',size)
  sheet.addEventListener('animationend',()=>sheet.classList.remove('feed'))
  setLanguage(lang,true)
})()
