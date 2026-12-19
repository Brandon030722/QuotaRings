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
    // Two clean slit edges, a shallow feed cut, and the larger teeth of
    // a tear bar on the bottom. The coating is smooth even under zoom.
    const teeth = Math.round(w / 4.9), pitch = w / teeth
    c.beginPath()
    c.moveTo(0,1)
    for (let x=0; x<w; x+=2) c.lineTo(x,1+rand()*.65)
    c.lineTo(w,1)
    c.lineTo(w,h-1)
    for (let n=teeth; n>0; n--) {
      const x = n*pitch
      c.lineTo(x-.48*pitch,h-3.1-rand()*.74)
      c.lineTo(x-pitch,h-.85-rand()*.5)
    }
    c.closePath()
    c.clip()
    gradient(c,[0,0,w*.047,h],[
      [0,'#e4e2da'],[.024,'#f5f4ee'],[.094,'#faf9f3'],[.32,'#f9f8f2'],
      [.75,'#f5f4ee'],[.935,'#f8f7f0'],[.988,'#f1f0e9'],[1,'#e4e2d8']
    ])
    c.fillRect(0,0,w,h)
    gradient(c,[0,0,w,0],[[0,'#5748362b'],[.003,'#fffefa8a'],[.011,'#8b734404'],
      [.25,'#ffffff0a'],[.8,'#ffffff00'],[.991,'#8e805207'],[.998,'#ffffff80'],[1,'#463b2c43']])
    c.fillRect(0,0,w,h)

    // Two shallow handling marks, with a narrow catchlight on the ridge
    // and a much wider falloff on its unlit side.
    for (const [v,slope,depth] of [[.34,-.012,1],[.707,.007,.63]]) {
      c.save()
      c.translate(0, h*v)
      c.rotate(slope)
      c.globalAlpha=depth
      gradient(c,[0,-9,0,16],[
        [0,'#fffef700'],[.316,'#ffffff85'],[.352,'#ffffffaa'],[.378,'#61584619'],
        [.405,'#776e5c0e'],[.69,'#6f634004'],[1,'#6f654000']
      ])
      c.fillRect(-16,-9,w+32,25)
      c.restore()
    }

    // Fine pulp flecks along the feed direction, below the printing layer.
    c.fillStyle='#786c4f'
    for (let i=0; i<w*h/41; i++) {
      c.globalAlpha=.018+rand()*.047
      c.fillRect(rand()*w,rand()*h,.16+rand()*.36,.3+rand()*1.55)
    }
    c.globalAlpha=1
    c.fillStyle='#81735235'
    c.fillRect(0,1.32,w,.56)
    c.fillStyle='#fffef7'
    c.fillRect(0,1.9,w,.78)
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
      c.fillStyle=print ? '#111' : row.muted ? '#454541' : weight>600 ? '#242422' : '#343532'
      if (row.rule) {
        c.fillStyle=print?'#777':'#79776f'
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
      c.globalAlpha=.026
      c.fillStyle=c.createPattern(noise,'repeat')
      c.fillRect(0,0,w*2,h*2)
      c.restore()
    }
    return canvas
  }
  globalThis.ReceiptInk = {render}
})()
