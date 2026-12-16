;(() => {
  'use strict'
  function random(seed) {
    return () => {
      seed = (Math.imul(1664525, seed) + 1013904223) >>> 0
      return seed / 4294967296
    }
  }
  function grain() {
    const tile = document.createElement('canvas')
    tile.width = tile.height = 192
    const c = tile.getContext('2d'), pixels = c.createImageData(192,192), rand = random(5825)
    for (let i = 0; i < pixels.data.length; i += 4) {
      const v = rand() * 255
      pixels.data.set([v,v,v,255],i)
    }
    c.putImageData(pixels,0,0)
    return tile
  }
  const noise = grain()
  document.documentElement.style.setProperty('--grain','url('+noise.toDataURL()+')')
  function gradient(c, ends, stops) {
    const g=c.createLinearGradient(...ends)
    for (const [at,color] of stops) g.addColorStop(at,color)
    c.fillStyle=g
  }

  function stock(c,w,h) {
    const rand=random(729)
    c.beginPath()
    for (let x=0; x<=w; x+=4) {
      c.lineTo(x,1+rand()*.8)
      c.lineTo(x+2,3+rand()*1.2)
    }
    for (let x=w; x>=0; x-=4) {
      c.lineTo(x,h-1-rand()*.85)
      c.lineTo(x-2,h-3-rand()*1.3)
    }
    c.closePath()
    c.clip()
    gradient(c,[0,0,w*.14,h],[
      [0,'#f7f3f2'],[.13,'#fcf8f6'],[.43,'#fffdfb'],[.72,'#f7f4f3'],[.91,'#f2eeec'],[1,'#e9e5e5']
    ])
    c.fillRect(0,0,w,h)
    gradient(c,[0,0,w,0],[[0,'#79656c1c'],[.018,'#ffffff17'],[.21,'#60445607'],
      [.56,'#ffffff12'],[.9,'#906e7506'],[.99,'#ffffff43'],[1,'#33233521']])
    c.fillRect(0,0,w,h)
    // Long, soft ridges from the roll, with smaller fibres and tapered creases.
    for (let j=0; j<17; j++) {
      const y=rand()*h, d=rand()*42+4
      gradient(c,[0,y-d,d*.05,y+d],[[0,'#79697f00'],[.43,'#67546305'],[.56,'#ffffff1f'],[1,'#ffffff00']])
      c.fillRect(0,y-d,w,2*d)
    }
    for(let i=0; i<85; i++) {
      const a=rand()*w, b=rand()*h
      c.save()
      c.translate(a,b)
      c.rotate((rand()-.5)*1.3)
      const r=rand()*3.5+1, len=rand()*46+14
      gradient(c,[-r,0,r,0],[[0,'#ffe2df00'],[.37,'#89767810'],[.56,'#ffffff96'],[1,'#ffffff00']])
      c.globalAlpha=rand()*.54+.16
      c.beginPath()
      c.moveTo(0,-len/2)
      c.quadraticCurveTo(-r*1.8,0,0,len/2)
      c.quadraticCurveTo(r*1.8,0,0,-len/2)
      c.fill()
      c.restore()
    }
  }
  const mono = '"SFMono-Regular",Menlo,Consolas,"PingFang SC","Microsoft YaHei",monospace'
  const headline = '"PingFang SC","Microsoft YaHei",system-ui,sans-serif'
  function render(ticket,back,print=false) {
    const canvas = document.createElement('canvas')
    const {width:w,height:h} = ticket
    canvas.width=w*3
    canvas.height=h*3
    const c=canvas.getContext('2d')
    c.scale(3,3)
    if (print) {
      c.fillStyle='#fff'
      c.fillRect(0,0,w,h)
    } else stock(c,w,h)
    const edge=29
    const rand=random(1305)
    for (const row of ReceiptLayout.face(ticket,back)) {
      const {y,size=13.2,weight=500,spacing=0,indent=0}=row
      const center=row.center!=null
      c.fillStyle=print ? '#111' : row.muted ? '#544f55' : weight>600 ? '#312e34' : '#423c42'
      if (row.rule) {
        c.fillStyle=print?'#777':'#93868d'
        for (let x=edge;x<w-edge-2;x+=6.2) {
          c.globalAlpha=.44+rand()*.33
          c.fillRect(x,y,3.2+rand()*.85,.76)
        }
        c.globalAlpha=1
        continue
      }
      const family=center && /[\u4e00-\u9fa5]/.test(row.center) && size>20 ? headline : mono
      c.font = weight+' '+size+'px '+family
      if ('letterSpacing' in c) c.letterSpacing = spacing+'px'
      // Align mixed CJK and Latin type by the actual ink box of a fixed sample.
      const sample=c.measureText(family===headline?'金':'H0')
      const base=y+(sample.actualBoundingBoxAscent-sample.actualBoundingBoxDescent)/2
      const printText=(s,x,width,align) => {
        if(!s || width<=0) return
        c.textAlign=align
        if (align==='left' && c.measureText(s).width>width*1.12) {
          const chars=Array.from(s)
          while (chars.length && c.measureText(chars.join('')+'…').width>width) chars.pop()
          s=chars.join('')+'…'
        }
        c.fillText(s,x,base,width)
      }
      if (center) {
        printText(row.center,w/2,w-2*edge,'center')
      } else {
        const valueWidth=Math.min(c.measureText(row.value||'').width,(w-edge*2)*(row.left ? .54 : 1))
        printText(row.value,w-edge,valueWidth,'right')
        if(row.mark) ReceiptMarks.draw(c,row.mark,edge+indent-(indent===20?13:10),y,indent===20?14.4:10.7)
        printText(row.left,edge+indent,w-edge*2-indent-valueWidth-10,'left')
      }
    }
    if (!print) {
      c.save()
      c.scale(1/2,1/2)
      c.globalAlpha=.05
      c.fillStyle=c.createPattern(noise,'repeat')
      c.fillRect(0,0,w*2,h*2)
      c.restore()
    }
    return canvas
  }
  globalThis.ReceiptInk = {render}
})()
