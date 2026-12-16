'use strict'

const select = selector => document.querySelector(selector)
const all = selector => [...document.querySelectorAll(selector)]
const menu = select('#menu')
const links = select('#links')
function toggleMenu(open) {
  menu.setAttribute('aria-expanded', String(open))
  links.classList.toggle('open', open)
}
menu.addEventListener('click', () => toggleMenu(menu.getAttribute('aria-expanded') === 'false'))
document.addEventListener('click', event => {
  if (!menu.contains(event.target)) toggleMenu(false)
})
document.addEventListener('keydown', event => {
  if (event.key === 'Escape' && links.classList.contains('open')) {
    toggleMenu(false)
    menu.focus()
  }
})

const platform = navigator.userAgent
const device = /iPad|iPhone|iPod/.test(platform) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)
  ? 'iphone' : /Android/.test(platform) ? 'android' : /Windows/.test(platform) ? 'windows' : /Macintosh|Mac OS/.test(platform) ? 'mac' : ''
if (device) {
  const suggested = select('#' + device + ' .pill')
  const primary = select('#primary')
  primary.href = suggested.href
  primary.download = ''
  primary.querySelector('span').textContent = suggested.textContent
  const other = select('#platforms')
  other.href = '#downloads'
  other.firstChild.textContent = '其他平台'
}

const dialog = select('#detail')
const content = select('#content')
const make = (name, label, cls) => {
  const element = document.createElement(name)
  if (label) element.textContent = label
  if (cls) element.className = cls
  return element
}
function openDetail(...items) {
  content.replaceChildren(...items)
  dialog.showModal()
  dialog.scrollTop = 0
}
dialog.addEventListener('click', event => {
  if (event.target !== dialog) return
  const box = dialog.getBoundingClientRect()
  if (event.clientX < box.left || event.clientX > box.right ||
      event.clientY < box.top || event.clientY > box.bottom) dialog.close()
})
all('[data-guide]').forEach(button => button.addEventListener('click', () => {
  const key = button.dataset.guide
  const guide = select('#guide-' + key).content.cloneNode(true)
  const link = select('#' + key + ' .pill').cloneNode(true)
  openDetail(guide, link)
}))

const readings = {
  codex:['Codex', '5 小时额度', '下次重置', '2 小时 18 分钟后', '每周剩余', '72%', '登录 Codex 并开始一次对话，桌面端会尝试读取本机可用的额度记录。'],
  gemini:['Gemini', 'Antigravity', '下次重置', '3 小时 40 分钟后', '模型组', 'Gemini', '同一组中的多个模型可能共用一份额度。打开桌面端详情，可以查看分组中的模型。'],
  claude:['Claude Code', '5 小时额度', '下次重置', '1 小时 32 分钟后', '每周剩余', '48%', '在桌面端右键打开「来源与额度」，连接 Claude Code 状态栏，重新启动 Claude Code 并开始对话。'],
  gateway:['API 网关', '每日额度', '今日已用', '270,000 Token', '今日调用', '42 次', '在桌面端选择自定义网关，查看每个模型的 Token 用量和调用次数。']
}
const demoPrices = {
  codex:'API 估算 $0.3250', gemini:'API 估算 $0.1420', claude:'API 估算 $0.2700'
}
all('.demo [data-ring]').forEach(button => button.addEventListener('click', () => {
  const key = button.dataset.ring
  const [name, period, first, value, second, count, intro] = readings[key]
  const summary = make('div', '', 'readout')
  const dial = button.querySelector('.dial').cloneNode(true)
  const percent = button.lastElementChild.textContent
  dial.style.setProperty('--level', parseInt(percent, 10))
  const title = make('h2', name)
  title.id = 'modal-title'
  const heading = make('div')
  heading.append(title, make('strong', period + ' · 剩余 ' + percent))
  summary.append(dial, heading)
  const details = make('dl')
  details.append(make('dt', first),make('dd', value),make('dt', second),make('dd', count))
  const cost = demoPrices[key] || '自定估算 ' + yuan(dayCost(week[6]))
  details.append(make('dt','今日花费'), make('dd',cost))
  const note = make('p','仅作演示，网页不会读取你的账户。','demo-disclaimer')
  const jump = make('a', key === 'gateway' ? '查看每日明细' : '试试任务提醒', 'pill')
  jump.href = '#features'
  jump.addEventListener('click', () => {
    dialog.close()
    showFeature(slides.indexOf(select(key === 'gateway' ? '.usage' : '.tasks')))
    if (key === 'gateway') showDay(6)
    else showTask(key)
  })
  openDetail(summary, details, make('p',intro), note, jump)
}))

const choices = all('.choice button')
const slides = all('.slide')
function showFeature(index) {
  choices.forEach((button, i) => {
    button.setAttribute('aria-expanded', String(index === i))
    document.getElementById(button.getAttribute('aria-controls')).hidden = index !== i
    slides[i].hidden = index !== i
  })
  if (!taskSlide.hidden) positionBubble()
}
choices.forEach((button, i) => button.addEventListener('click', () => showFeature(i)))

// Synthetic local data. No accounts, token strings or API calls are needed for this page.
const week = [
  [[40,6],[32,4],[16,3]], [[68,9],[73,8],[24,6]], [[94,11],[56,12],[65,8]],
  [[53,8],[22,3],[38,5]], [[177,25],[88,12],[72,14]], [[92,18],[30,6],[12,2]], [[154,22],[80,14],[36,6]]
]
const dayNames = ['周一','周二','周三','周四','周五','周六','周日']
const modelNames = ['Nova','Atlas','Echo']
// Demo models have a flat CNY price per million tokens. Amounts are in thousands
// of tokens, so keep the subtotal in thousandths of a yuan until formatting.
const prices = [1,2,4]
const dayCost = day => day.reduce((total, [amount], n) => total + amount * prices[n], 0)
const yuan = milli => '¥' + (milli / 1000).toFixed(4)
const sum = (day, field) => day.reduce((total, item) => total + item[field], 0)
const tokens = value => (value * 1000).toLocaleString('en-US')
function showDay(i) {
  const day = week[i]
  all('#days button').forEach((button, index) => button.setAttribute('aria-pressed',String(index === i)))
  const total = make('b',tokens(sum(day,0)) + ' Token · ' + sum(day,1) + ' 次')
  total.append(make('span', yuan(dayCost(day))))
  const rows = day.map(([amount,count], n) => {
    const item = make('div','','model')
    item.append(make('span',modelNames[n]), make('span',tokens(amount) + ' · ' + count + ' 次'),
      make('span',yuan(amount * prices[n])))
    return item
  })
  select('#models').replaceChildren(total,...rows)
}
week.forEach((day,i) => {
  const button = make('button',dayNames[i])
  button.style.setProperty('--height', sum(day,0) / 4.6 + '%')
  button.setAttribute('aria-label', dayNames[i] + ' 用量 ' + tokens(sum(day,0)) + ' Token')
  button.addEventListener('click', () => showDay(i))
  select('#days').append(button)
})
showDay(6)

const tasks = {
  codex:['整理周报', 'gpt-5.4'],
  gemini:['生成页面配色', 'Gemini 3 Pro'],
  claude:['检查改动', 'Claude Opus 4.6'],
  gateway:['核对库存清单', 'Nova']
}
const taskSlide = select('.tasks')
const taskStage = select('.task-stage')
const taskBubble = select('.task-bubble')
const privacy = select('.task-toggle')
const cover = select('.cover-toggle')
const rings = select('.demo .glass').cloneNode(true)
rings.setAttribute('aria-label','选择模拟任务的来源')
taskStage.append(rings)
let activeTask = 'claude'
let hideTitle = false
const taskButtons = all('.task-stage button')
for (const button of taskButtons) {
  const key = button.dataset.ring
  button.removeAttribute('aria-haspopup')
  button.setAttribute('aria-label','预览' + readings[key][0] + '任务提醒')
  button.addEventListener('click', () => showTask(key))
}

function positionBubble() {
  const width = taskBubble.offsetWidth
  if (!width) return
  const button = taskButtons.find(b => b.dataset.ring === activeTask)
  if (taskSlide.classList.contains('covered')) {
    const inset = taskSlide.getBoundingClientRect().left - taskStage.getBoundingClientRect().left
    taskBubble.style.left = inset + 14 + 'px'
    return
  }
  const center = button.offsetLeft + button.offsetWidth / 2
  const left = Math.min(Math.max(0, center - width / 2), taskStage.clientWidth - width)
  taskBubble.style.left = left + 'px'
  // The point and the body share one outline. Keep the point on the chosen
  // ring when the first or last bubble is clamped to the edge of the widget.
  const x = Math.max(27, Math.min(181, (center - left) * 208 / width))
  taskBubble.querySelector('path').setAttribute('d',
    'M17 .5H191Q207.5 .5 207.5 17V38Q207.5 54.5 191 54.5H' + (x+10) +
    'c-5 0-7 7-10 7s-5-7-10-7H17Q.5 54.5 .5 38V17Q.5 .5 17 .5Z')
}
function showTask(key) {
  activeTask = key
  const [title, model] = tasks[key]
  taskBubble.querySelector('b').textContent = (hideTitle ? model + ' ' : '「' + title + '」') + '任务跑完'
  taskBubble.querySelector('small').textContent = hideTitle ? readings[key][0] : model
  for (const button of taskButtons) button.setAttribute('aria-pressed', String(button.dataset.ring === key))
  positionBubble()
  if (taskBubble.animate && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
    for (const animation of taskBubble.getAnimations()) animation.cancel()
    const covered = taskSlide.classList.contains('covered')
    taskBubble.animate([{opacity:0, transform:covered?'translateX(-110%)':'translateY(5px)'}, {opacity:1, transform:'none'}],
      {duration:covered?370:220,easing:'cubic-bezier(.22,.75,.19,1)'})
  }
}
cover.addEventListener('click', () => {
  cover.setAttribute('aria-pressed',String(taskSlide.classList.toggle('covered')))
  showTask(activeTask)
})
privacy.addEventListener('click', () => {
  hideTitle = !hideTitle
  privacy.setAttribute('aria-pressed', String(hideTitle))
  showTask(activeTask)
})
showTask(activeTask)
if (typeof ResizeObserver === 'function') {
  const observer = new ResizeObserver(positionBubble)
  observer.observe(taskStage)
  observer.observe(taskSlide)
} else window.addEventListener('resize', positionBubble)


// A small desktop using only the same four example readings as the hero.
const zone = select('.dock-zone')
const glass = make('div', '', 'glass')
glass.setAttribute('aria-hidden','true')
const bridge = zone.querySelector('.suction')
const positions = all('.dock-switch button')
const slots = all('.demo [data-ring]').map(source => {
  const slot = make('span','','dock-slot')
  slot.dataset.ring = source.dataset.ring
  for (const icon of source.children) slot.append(icon.cloneNode(true))
  glass.append(slot)
  return slot
})
zone.append(glass)
const calendar = zone.querySelector('.calendar-cell')
const today = new Date()
calendar.querySelector('span').textContent = today.toLocaleDateString('zh-CN',{weekday:'short'})
calendar.querySelector('strong').textContent = today.getDate()
function besideCalendar(x, y, width, along) {
  const left = zone.clientWidth - calendar.offsetWidth - 22 - width
  const below = calendar.offsetHeight + 22
  if (x > left && y < below) {
    if (along === 'right' || (along !== 'top' && below-y < x-left)) y = below
    else x = left
  }
  return {x,y}
}
let docked = 'left', drag = null
const side = key => key === 'left' || key === 'right'
const limit = (value, low, high) => Math.max(low, Math.min(high,value))
// The calendar has two reachable faces. Keep the highlight in the gutter
// and away from both rounded corners, even as the pointer slides past a cell.
function calendarContact(x, y, width, height, pointer, release) {
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return false
  const left = calendar.offsetLeft, bottom = calendar.offsetTop + calendar.offsetHeight
  const beside = x + width <= left
  const gap = beside ? left - x - width : y - bottom
  const lo = beside ? Math.max(y, calendar.offsetTop) : Math.max(x, left)
  const hi = beside ? Math.min(y + height, bottom) : Math.min(x + width, left + calendar.offsetWidth)
  const overlap = hi - lo
  if (gap < 0 || gap >= 44 || overlap <= 20) return false
  const span = Math.min(82,(overlap - 10) * .72)
  const normal = beside ? left - gap/2 : bottom + gap/2
  const inset = span/2 + 5
  const cursor = beside ? pointer?.y : pointer?.x
  const center = limit(cursor ?? (lo + hi)/2,lo + inset,hi - inset)
  const intensity = limit((44 - gap)/34,0,1)*limit((overlap - 20)/24,0,1)
  bridge.getAnimations?.().forEach(a => a.cancel())
  Object.assign(bridge.style, {
    left:(beside ? normal : center)-(gap+1)/2+'px', top:(beside ? center : normal)-span/2+'px',
    width:gap+1+'px',height:span+'px',transform:'rotate('+(beside ? 180 : 90)+'deg)',
    opacity:String(intensity)
  })
  if (release && bridge.animate) {
    bridge.animate([{opacity:0},{opacity:intensity,offset:.42},{opacity:0}],{duration:540,fill:'forwards'})
  }
  return true
}
function contact(key, distance, center, release) {
  bridge.getAnimations?.().forEach(a => a.cancel())
  bridge.style.opacity = 0
  if (!key || key === 'free' || distance > 46 || matchMedia('(prefers-reduced-motion: reduce)').matches) return
  const depth = Math.max(1,distance + 1)
  const span = Math.min(88, Math.min(glass.offsetWidth,glass.offsetHeight)*.88)
  const x = side(key) ? (key === 'left' ? depth/2 : zone.clientWidth-depth/2) : center
  const y = side(key) ? center : (key === 'top' ? depth/2 : zone.clientHeight-depth/2)
  const angle = {left:0,right:180,top:90,bottom:-90}[key]
  Object.assign(bridge.style,{left:x-depth/2+'px', top:y-span/2+'px',width:depth+'px',height:span+'px',
    transform:'rotate('+angle+'deg)', opacity:String(limit(1-distance/46,0,.95))})
  if (release && bridge.animate) {
    bridge.animate([{opacity:0},{opacity:.9,offset:.58},{opacity:0}],{duration:620,fill:'forwards'})
  }
}
const outline = zone.querySelector('.drop-slot')
const folders = [...zone.querySelectorAll('.desktop-folder')]
function makeRoom(...cards) {
  const occupied = [...cards, {x:calendar.offsetLeft,y:calendar.offsetTop,width:calendar.offsetWidth,height:calendar.offsetHeight}]
  for (const folder of folders) {
    const homeX = folder.offsetLeft, homeY = folder.offsetTop
    const width = folder.offsetWidth, height = folder.offsetHeight
    const clear = (x,y) => !occupied.some(c => x+width+8 > c.x && x < c.x+c.width+8 && y+height+8 > c.y && y < c.y+c.height+8)
    let best = Infinity, target = {x:homeX,y:homeY,width,height}
    for (let x = homeX; x >= 0; x -= width + 16) {
      for (const y of [homeY, 12, calendar.offsetHeight+28, zone.clientHeight-height-12,
                       ...cards.flatMap(c => [c.y-height-12,c.y+c.height+12])]) {
        if (y < 8 || y+height > zone.clientHeight-8 || !clear(x,y)) continue
        const distance = Math.hypot(x-homeX,y-homeY)
        if (distance < best) { best = distance; target = {x,y,width,height} }
      }
    }
    occupied.push(target)
    folder.style.transform = 'translate('+(target.x-homeX)+'px,'+(target.y-homeY)+'px)'
  }
}
function landing(key, point) {
  const w = zone.clientWidth, h = zone.clientHeight
  if (!w || !h) return
  const vertical = side(key)
  const scale = vertical ? Math.min(1, w/432, (h-calendar.offsetHeight-34)/404)
                         : Math.min(1, (w-calendar.offsetWidth-34)/344, (h-24)/404)
  const width = (vertical ? 100 : 344)*scale, height = (vertical ? 404 : 164)*scale
  const clampX = limit((point?.x ?? w/2)-width/2, 12, w-width-12)
  const clampY = limit((point?.y ?? h/2)-height/2, 12, h-height-12)
  let x = key === 'left' ? 12 : key === 'right' ? w-width-12 : clampX
  let y = key === 'top' ? 12 : key === 'bottom' ? h-height-12 : clampY
  ;({x,y} = besideCalendar(x,y,width,key))
  return {x, y, width, height, scale, vertical}
}
function arrange(key, point, animate = true) {
  outline.hidden = true
  const slot = landing(key, point)
  if (!slot) return
  const {x, y, width, height, scale, vertical} = slot
  makeRoom(slot)
  glass.classList.toggle('dragging', !animate)
  glass.classList.toggle('turning', animate && side(docked) !== vertical)
  Object.assign(glass.style, {width:width+'px',height:height+'px',left:x+'px',top:y+'px',
    borderRadius:26*scale+'px',fontSize:16*scale+'px'})
  slots.forEach((slot,i) => {
    slot.style.left = vertical ? '50%' : (14.9+i*23.4)+'%'
    slot.style.top = vertical ? (12.5+i*25)+'%' : '50%'
  })
  docked = key
  for (const button of positions) button.setAttribute('aria-pressed', String(key === button.dataset.edge))
  if (!animate || !calendarContact(x,y,width,height,drag?.cursor,true)) {
    contact(animate ? key : null,12,vertical ? y+height/2 : x+width/2,animate)
  }
  if (!animate) { bridge.style.opacity=0; void glass.offsetWidth; glass.classList.remove('dragging') }
}
glass.addEventListener('animationend',()=>glass.classList.remove('turning'))
for (const button of positions) button.addEventListener('click',()=>arrange(button.dataset.edge))
glass.addEventListener('pointerdown',e=>{
  if (e.button !== 0 || drag) return
  const frame = glass.getBoundingClientRect()
  drag = {id:e.pointerId, x:e.clientX-frame.x, y:e.clientY-frame.y, key:docked}
  glass.setPointerCapture(e.pointerId)
  glass.classList.add('dragging')
})
glass.addEventListener('pointermove',e=>{
  if (drag?.id !== e.pointerId) return
  const frame = zone.getBoundingClientRect()
  const dx = frame.width-glass.offsetWidth, dy = frame.height-glass.offsetHeight
  let x = limit(e.clientX-frame.x-drag.x,1,dx-1), y = limit(e.clientY-frame.y-drag.y,1,dy-1)
  const gaps = {left:x,right:dx-x,top:y,bottom:dy-y}
  // A centered horizontal card may already be close to both sides on a phone.
  const threshold = k => Math.min(30,(side(k) ? dx : dy)*.31)
  const key = drag.key !== 'free' && gaps[drag.key] <= threshold(drag.key)*1.45 ? drag.key :
    Object.keys(gaps).sort((a,b)=>gaps[a]-gaps[b])[0]
  const d = gaps[key]
  drag.key = d <= threshold(key)* (drag.key === key ? 1.45 : 1) ? key : 'free'
  const pull = (12-d)*Math.pow(Math.max(0,1-d/46),2)
  if (side(key)) x += key === 'left' ? pull : -pull
  else y += key === 'top' ? pull : -pull
  Object.assign(glass.style,{left:x+'px',top:y+'px'})
  drag.point = {x:x+glass.offsetWidth/2,y:y+glass.offsetHeight/2}
  drag.cursor = {x:e.clientX-frame.x,y:e.clientY-frame.y}
  // A wide card can touch the side long before the cursor reaches the magnet.
  const overCell = x+glass.offsetWidth > calendar.offsetLeft && y < calendar.offsetTop+calendar.offsetHeight
  const cursorGap = {left:drag.cursor.x,right:frame.width-drag.cursor.x,top:drag.cursor.y,bottom:frame.height-drag.cursor.y}
  if (overCell && cursorGap[drag.key] > threshold(drag.key)) drag.key = 'free'
  const slot = landing(drag.key, drag.point)
  outline.hidden = Math.abs(x-slot.x) < 2 && Math.abs(y-slot.y) < 2 && Math.abs(slot.width-glass.offsetWidth) < 2
  if (!outline.hidden) Object.assign(outline.style,{left:slot.x+'px',top:slot.y+'px',width:slot.width+'px',height:slot.height+'px',borderRadius:26*slot.scale+'px'})
  makeRoom({x,y,width:glass.offsetWidth,height:glass.offsetHeight}, slot)
  if (!calendarContact(x,y,glass.offsetWidth,glass.offsetHeight,drag.cursor,false)) {
    contact(key,d+pull,side(key) ? drag.point.y : drag.point.x,false)
  }
})
glass.addEventListener('lostpointercapture',e=>{
  if (drag?.id !== e.pointerId) return
  arrange(drag.key,drag.point)
  drag = null
})
glass.addEventListener('pointercancel',()=>{ drag=null; arrange(docked) })
function layoutDock() { if (!drag) arrange(docked, null, false) }
if (typeof ResizeObserver === 'function') new ResizeObserver(layoutDock).observe(zone)
else window.addEventListener('resize',layoutDock)
layoutDock()
