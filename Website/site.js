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
  claude:['Claude Code', '5 小时额度', '下次重置', '1 小时 32 分钟后', '每周剩余', '48%', '在桌面端右键选择「连接 Claude Code 状态栏…」，重新启动 Claude Code 并开始对话。'],
  gateway:['API 网关', '每日额度', '今日已用', '270,000 Token', '今日调用', '42 次', '在桌面端选择自定义网关，查看每个模型的 Token 用量和调用次数。']
}
all('[data-ring]').forEach(button => button.addEventListener('click', () => {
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
  const note = make('p','仅作演示，网页不会读取你的账户。','demo-disclaimer')
  const jump = make('a', key === 'gateway' ? '体验每日用量' : '查看下载选项', 'pill')
  jump.href = key === 'gateway' ? '#features' : '#downloads'
  jump.addEventListener('click', () => {
    dialog.close()
    if (key === 'gateway') showFeature(1)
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
}
choices.forEach((button, i) => button.addEventListener('click', () => showFeature(i)))

// Synthetic local data. No accounts, token strings or API calls are needed for this page.
const week = [
  [[40,6],[32,4],[16,3]], [[68,9],[73,8],[24,6]], [[94,11],[56,12],[65,8]],
  [[53,8],[22,3],[38,5]], [[177,25],[88,12],[72,14]], [[92,18],[30,6],[12,2]], [[154,22],[80,14],[36,6]]
]
const dayNames = ['周一','周二','周三','周四','周五','周六','周日']
const modelNames = ['Model Nova','Model Atlas','Model Echo']
const sum = (day, field) => day.reduce((total, item) => total + item[field], 0)
const tokens = value => (value * 1000).toLocaleString('en-US')
function showDay(i) {
  const day = week[i]
  all('#days button').forEach((button, index) => button.setAttribute('aria-pressed',String(index === i)))
  const total = make('b',tokens(sum(day,0)) + ' Token · ' + sum(day,1) + ' 次')
  const rows = day.map(([amount,count], n) => {
    const item = make('div','','model')
    item.append(make('span',modelNames[n]), make('span',tokens(amount) + ' · ' + count + ' 次'))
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
