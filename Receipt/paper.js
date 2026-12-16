// A local, two-sided receipt. World units are CSS pixels; +Y is down, +Z towards the reader.
;(() => {
  'use strict'
  const clamp = (n, lo, hi) => Math.max(lo, Math.min(hi, n))
  const PI = Math.PI
  const STEP = 1 / 90

  // The grab point can be well inside the canvas while the free corners swing
  // outside it. Ease the whole projected silhouette up to each edge, keeping
  // the mesh and the pointer hit area in the same coordinate space.
  function travel(offset, room) {
    if (room <= 0) return 0
    const edge = room * .62
    if (Math.abs(offset) <= edge) return offset
    const spring = room - edge
    return Math.sign(offset) * (edge + spring * Math.tanh((Math.abs(offset) - edge) / spring))
  }

  // Position-based dynamics. The paper resists stretching along and across the grain
  // and shearing on both diagonals. Longer, softer constraints resist sharp folds.
  class Sheet {
    constructor(width, height, coarse) {
      this.w = width
      this.h = height
      this.nx = coarse ? 7 : 18
      this.ny = clamp(Math.round(this.nx * height / width), 10, coarse ? 24 : 76)
      const stride = this.nx + 1
      const count = stride * (this.ny + 1)
      this.home = new Float32Array(3 * count)
      this.uv = new Float32Array(2 * count)
      this.surface = new Float32Array(6 * count) // projected x,y,z and vertex normal
      const faces = [], links = []
      const join = (i, j, stiffness) => {
        const a = this.home
        const d = Math.hypot(a[i] - a[j], a[i+1] - a[j+1], a[i+2] - a[j+2])
        links.push(i, j, d, stiffness)
      }
      this.border = []
      for (let y = 0; y <= this.ny; ++y) {
        for (let x = 0; x <= this.nx; ++x) {
          const p = y * stride + x, i = 3 * p
          const u = x / this.nx, v = y / this.ny
          this.uv.set([u, v], 2*p)
          // Slight residual curl from the roll and small creases along the paper.
          this.home.set([(u - .5) * width, (v - .5) * height,
            1.6 * Math.cos(PI * 2 * u + v * 1.3) + 1.7 * Math.sin(5 * PI * v + u)
            + .51 * Math.cos(41 * v - 3 * u) + .2 * Math.sin(31 * u + 7 * v)], i)
          if (x) join(i, i-3, .92)
          if (y) join(i, i-3*stride, .92)
          if (x && y) {
            faces.push(p-stride-1, p-1, p-stride, p-stride, p-1, p)
            join(i, i-3*(stride+1), .62)
            join(i-3, i-3*stride, .62)
          }
          if (x > 1) join(i, i-6, .3)
          if (y > 1) join(i, i-6*stride, .3)
        }
      }
      for (let x=0; x<=this.nx; x++) this.border.push(x)
      for (let y=1; y<=this.ny; y++) this.border.push(y*stride+this.nx)
      for (let x=this.nx-1; x>=0; x--) this.border.push(this.ny*stride+x)
      for (let y=this.ny-1; y>0; y--) this.border.push(y*stride)
      this.faces = new Uint16Array(faces)
      this.links = new Float32Array(links)
      this.pos = this.home.slice()
      this.prev = this.home.slice()
      this.before = this.home.slice()
    }

    integrate(grip) {
      const {pos, prev, home, links, w, h} = this
      const stride = (this.nx + 1) * 3
      let energy = 0
      // Use one immutable time slice for the bending Laplacian. Sampling
      // already integrated neighbors feeds velocity back into the sheet.
      const before = this.before
      before.set(pos)
      // A free sheet falls away from the grabbed point. On release a light
      // restoring force returns the sheet to its resting place.
      for (let i=0; i<pos.length; i+=3) {
        let x = home[i], y = home[i+1], z = home[i+2]
        if (grip) {
          const dx = x - home[grip.i], dy = y - home[grip.i+1]
          const r = (dx*dx + dy*dy) / (w*w)
          const pull = 1 / (1 + 1.4*r)
          x += grip.dx * (.58 + .42*pull)
          y += grip.dy * (.56 + .44*pull) + (1-pull) * Math.min(26, h*.05)
          z += grip.sign * (grip.lift * Math.exp(-3*r) - 8 * (1-pull) + dx * grip.twist * pull)
        }
        for (let k=i; k<i+3; k++) {
          const rest = k === i ? x : k === i+1 ? y : z
          const a = pos[k], speed = (a - prev[k]) * (grip ? .82 : .85)
          prev[k] = a
          // Discrete bending force damps high-frequency corrugation.
          let bend = 0
          if (k === i+2) {
            if (i%stride > 0 && i%stride < stride-3)
              bend += before[k-3] + before[k+3] - 2*a - (home[k-3] + home[k+3] - 2*home[k])
            if (i>=stride && i<pos.length-stride)
              bend += before[k-stride] + before[k+stride] - 2*a - (home[k-stride] + home[k+stride] - 2*home[k])
          }
          pos[k] = a + speed + (rest - a) * (grip ? .031 : .024) + bend*.16
          energy = Math.max(energy, Math.abs(speed), Math.abs(a-rest)*.1)
        }
      }
      // Solve alternating directions to avoid a systematic drift to one corner.
      for (let pass=0; pass<4; pass++) {
        if (grip) {
          const p = grip.i
          pos[p] = home[p] + grip.dx
          pos[p+1] = home[p+1] + grip.dy
          pos[p+2] = home[p+2] + grip.sign*grip.lift
        }
        for (let j=0; j<links.length; j+=4) {
          const k = pass & 1 ? links.length-j-4 : j
          const a=links[k], b=links[k+1]
          const x=pos[b]-pos[a], y=pos[b+1]-pos[a+1], z=pos[b+2]-pos[a+2]
          const correction=(1-links[k+2]/Math.sqrt(x*x+y*y+z*z+.0001))*links[k+3]
          const da = grip && grip.i === a ? 0 : grip && grip.i === b ? correction : correction*.5
          const db = correction-da
          pos[a]+=x*da; pos[a+1]+=y*da; pos[a+2]+=z*da
          pos[b]-=x*db; pos[b+1]-=y*db; pos[b+2]-=z*db
        }
      }
      return energy
    }

    project(cx, cy, angle) {
      const {pos, surface:s, uv, nx, ny} = this
      const wave = Math.sin(angle)
      const lens = Math.max(1700, this.h*1.7, this.w*5)
      let left=Infinity, right=-Infinity, top=Infinity, bottom=-Infinity
      for (let i=0,j=0; i<pos.length; i+=3,j+=6) {
        const u = uv[j/3], v = uv[j/3+1]
        // The loose end trails the upper edge through the turn.
        const a = angle + wave * (.58*(.5-v) + .31*(u-.5))
        const cos=Math.cos(a), sin=Math.sin(a)
        const x=pos[i]*cos + pos[i+2]*sin
        const z=pos[i+2]*cos - pos[i]*sin
        const scale = lens/(lens-z)
        s[j]=x*scale
        s[j+1]=(pos[i+1]+wave*pos[i]*.055)*scale
        s[j+2]=z
        left=Math.min(left,s[j]); right=Math.max(right,s[j])
        top=Math.min(top,s[j+1]); bottom=Math.max(bottom,s[j+1])
      }
      // Perspective can make even a stationary sheet taller during a turn.
      // Pull the camera back only when the projected dimensions require it.
      const rx=(right-left)/2, ry=(bottom-top)/2
      const margin=Math.min(6,cx*.1,cy*.1)
      const fit=Math.min(1,(cx-margin)/rx,(cy-margin)/ry)
      const mx=(left+right)/2, my=(top+bottom)/2
      const dx=cx+travel(mx,cx-margin-rx*fit)
      const dy=cy+travel(my,cy-margin-ry*fit)
      for (let j=0; j<s.length; j+=6) {
        s[j]=dx+(s[j]-mx)*fit
        s[j+1]=dy+(s[j+1]-my)*fit
      }
      const row=6*(nx+1)
      for (let y=0; y<=ny; y++) for (let x=0; x<=nx; x++) {
        const j=y*row+6*x
        const l=x ? j-6 : j, r=x<nx ? j+6 : j, t=y ? j-row : j, b=y<ny ? j+row : j
        const ax=s[r]-s[l], ay=s[r+1]-s[l+1], az=s[r+2]-s[l+2]
        const bx=s[b]-s[t], by=s[b+1]-s[t+1], bz=s[b+2]-s[t+2]
        const xx=ay*bz-az*by, yy=az*bx-ax*bz, zz=ax*by-ay*bx
        const inv=1/Math.max(.00001,Math.sqrt(xx*xx+yy*yy+zz*zz))
        s[j+3]=xx*inv; s[j+4]=yy*inv; s[j+5]=zz*inv
      }
    }

    nearest(x,y) {
      let d=Infinity, index=0
      for (let j=0; j<this.surface.length; j+=6) {
        const dx=x-this.surface[j], dy=y-this.surface[j+1]
        const distance=dx*dx+dy*dy
        if (distance < d) { d=distance; index=j/2 }
      }
      return index
    }
  }


  const VS = 'attribute vec3 point, normal; attribute vec2 uv; uniform vec2 size;' +
    'varying vec2 coord; varying vec3 n;' +
    'void main(){coord=uv;n=normal;gl_Position=vec4(point.x*2./size.x-1.,1.-point.y*2./size.y,-point.z/2400.,1.);}'
  const FS = 'precision mediump float; varying vec2 coord; varying vec3 n;' +
    'uniform sampler2D frontInk, backInk;' +
    'void main(){' +
    'vec4 ink=gl_FrontFacing?texture2D(frontInk,coord):texture2D(backInk,vec2(1.-coord.x,coord.y));' +
    'if(ink.a<.001)discard;' +
    'vec3 N=normalize(n)*(gl_FrontFacing?1.:-1.);' +
    'float light=dot(N,vec3(-.51,-.34,.79));' +
    'float shine=pow(max(0.,dot(N,vec3(-.21,-.12,.97))),32.);' +
    'float diffuse=clamp(.62+.455*light+.035*shine,.42,1.088);' +
    'gl_FragColor=vec4(ink.rgb*diffuse,ink.a);' +
    '}'

  class GPU {
    constructor(gl) {
      const p = gl.createProgram()
      for (const [type,src] of [[gl.VERTEX_SHADER, VS], [gl.FRAGMENT_SHADER, FS]]) {
        const shader=gl.createShader(type)
        gl.shaderSource(shader,src)
        gl.compileShader(shader)
        if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(shader))
        gl.attachShader(p, shader)
        gl.deleteShader(shader)
      }
      gl.linkProgram(p)
      if (!gl.getProgramParameter(p,gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(p))
      gl.useProgram(p)
      this.size=gl.getUniformLocation(p,'size')
      this.gl=gl
      this.program=p
      this.textures=[gl.createTexture(),gl.createTexture()]
      this.mesh=gl.createBuffer()
      this.coords=gl.createBuffer()
      this.index=gl.createBuffer()
      this.limit=Math.min(gl.getParameter(gl.MAX_RENDERBUFFER_SIZE),gl.getParameter(gl.MAX_TEXTURE_SIZE),8192)
      gl.enable(gl.DEPTH_TEST)
      gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,true)
      gl.uniform1i(gl.getUniformLocation(p,'frontInk'),0)
      gl.uniform1i(gl.getUniformLocation(p,'backInk'),1)
      for (const [name,size,buffer,stride,offset] of [
        ['point',3,this.mesh,24,0], ['normal',3,this.mesh,24,12], ['uv',2,this.coords,8,0]
      ]) {
        gl.bindBuffer(gl.ARRAY_BUFFER,buffer)
        const idx=gl.getAttribLocation(p,name)
        gl.enableVertexAttribArray(idx)
        gl.vertexAttribPointer(idx,size,gl.FLOAT,false,stride,offset)
      }
    }

    upload(sheet, pages) {
      const gl=this.gl, target=gl.TEXTURE_2D
      gl.bindBuffer(gl.ARRAY_BUFFER,this.coords)
      gl.bufferData(gl.ARRAY_BUFFER,sheet.uv,gl.STATIC_DRAW)
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,this.index)
      gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,sheet.faces,gl.STATIC_DRAW)
      pages.forEach((page,i)=>{
        gl.activeTexture(gl.TEXTURE0+i)
        gl.bindTexture(target,this.textures[i])
        gl.texParameteri(target,gl.TEXTURE_MIN_FILTER,gl.LINEAR)
        gl.texParameteri(target,gl.TEXTURE_MAG_FILTER,gl.LINEAR)
        gl.texParameteri(target,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE)
        gl.texParameteri(target,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE)
        const ratio=Math.min(1,this.limit/page.width,this.limit/page.height)
        if (ratio<1) {
          const smaller=document.createElement('canvas')
          smaller.width=Math.max(1,Math.floor(page.width*ratio))
          smaller.height=Math.max(1,Math.floor(page.height*ratio))
          smaller.getContext('2d').drawImage(page,0,0,smaller.width,smaller.height)
          page=smaller
        }
        gl.texImage2D(target,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,page)
      })
    }

    draw(sheet,width,height) {
      const gl=this.gl
      gl.viewport(0,0,gl.drawingBufferWidth,gl.drawingBufferHeight)
      gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT)
      gl.uniform2f(this.size,width,height)
      gl.bindBuffer(gl.ARRAY_BUFFER,this.mesh)
      gl.bufferData(gl.ARRAY_BUFFER,sheet.surface,gl.DYNAMIC_DRAW)
      gl.drawElements(gl.TRIANGLES,sheet.faces.length,gl.UNSIGNED_SHORT,0)
    }
    destroy() {
      const gl=this.gl
      this.textures.forEach(t=>gl.deleteTexture(t))
      for (const buffer of [this.mesh,this.coords,this.index]) gl.deleteBuffer(buffer)
      gl.deleteProgram(this.program)
    }
  }

  // Machines without GPU acceleration still use the same spring solver. At rest
  // draw the entire print in a single pass so no subdivision lines are visible.
  function draw2D(ctx, sheet, pages, width, height, back, moving) {
    const {surface:s, uv, faces} = sheet
    const ratio=ctx.canvas.width/width
    ctx.setTransform(ratio,0,0,ratio,0,0)
    ctx.clearRect(0,0,width,height+1)
    if (!moving) {
      ctx.drawImage(pages[Number(back)],(width-sheet.w)/2,(height-sheet.h)/2,sheet.w,sheet.h)
      return
    }
    for (let k=0; k<faces.length; k+=3) {
      const i=faces[k], j=faces[k+1], l=faces[k+2]
      const x=s[i*6], y=s[i*6+1]
      const ax=s[j*6]-x, ay=s[j*6+1]-y, bx=s[l*6]-x, by=s[l*6+1]-y
      const flipped=ax*by-ay*bx>0
      const page=pages[Number(flipped)]
      const w=flipped ? -page.width : page.width, h=page.height
      const u=w*(uv[2*i]-(flipped?1:0)), v=h*uv[2*i+1]
      const du=w*(uv[2*j]-uv[2*i]), dv=h*(uv[2*j+1]-uv[2*i+1])
      const eu=w*(uv[2*l]-uv[2*i]), ev=h*(uv[2*l+1]-uv[2*i+1])
      const d=du*ev-dv*eu
      const a=(ax*ev-bx*dv)/d,b=(ay*ev-by*dv)/d,c=(bx*du-ax*eu)/d,f=(by*du-ay*eu)/d
      ctx.save()
      ctx.beginPath()
      for (const n of [i,j,l]) {
        const px=s[n*6], py=s[n*6+1]
        const vx=px-x-(ax+bx)/3, vy=py-y-(ay+by)/3
        const grow=1.25/Math.max(1,Math.hypot(vx,vy))
        ctx.lineTo(px+vx*grow,py+vy*grow)
      }
      ctx.closePath()
      ctx.clip()
      ctx.transform(a,b,c,f,x-a*u-c*v,y-b*u-f*v)
      ctx.drawImage(page,0,0)
      ctx.restore()
    }
  }


  class PaperScene {
    constructor(container, {onGrab, onFlip}={}) {
      this.container = container
      this.onGrab = onGrab
      this.onFlip = onFlip
      this.back = false
      this.angle = 0
      this.motion = window.matchMedia('(prefers-reduced-motion: reduce)')
      this.canvas = document.createElement('canvas')
      this.hit = document.createElement('div')
      this.hit.setAttribute('aria-hidden','true')
      this.hit.style.cssText = 'position:absolute;inset:0;touch-action:none;cursor:grab;user-select:none;-webkit-user-select:none;pointer-events:none'
      container.append(this.canvas,this.hit)
      try {
        const gl=this.canvas.getContext('webgl',{alpha:true, antialias:true, depth:true, premultipliedAlpha:true})
        if (gl) this.gpu=new GPU(gl)
      } catch (_) { /* Fall back to a fresh canvas if shader setup failed. */ }
      this.initCanvas()
      this.abort=new AbortController()
      const listen=(target,event,fn)=>target.addEventListener(event,fn.bind(this),{signal:this.abort.signal})
      listen(this.hit,'pointerdown',this.down)
      listen(this.hit,'pointermove',this.move)
      listen(this.hit,'pointerup',this.release)
      listen(this.hit,'pointercancel',this.release)
      listen(this.hit,'lostpointercapture',this.release)
      listen(this.hit,'dblclick',this.flip)
      listen(window,'blur',this.release)
      listen(window,'resize',this.resize)
      listen(this.motion,'change',this.settle)
      listen(this.canvas,'webglcontextlost',this.lose)
      this.observer=new ResizeObserver(()=>this.resize())
      this.observer.observe(container)
    }
    initCanvas() {
      if (!this.gpu) {
        const fresh = document.createElement('canvas')
        this.canvas.replaceWith(fresh)
        this.canvas = fresh
        this.ctx = fresh.getContext('2d')
      }
      this.canvas.setAttribute('aria-hidden','true')
      // Projection changes the silhouette, so the shadow follows individual folds.
      this.canvas.style.cssText='position:absolute;inset:0;width:100%;height:100%;pointer-events:none;filter:drop-shadow(0 2px 2px rgba(0,0,0,.21)) drop-shadow(1px 12px 13px rgba(0,0,0,.25))'
    }
    lose() {
      if (this.disposed) return
      this.gpu=null
      this.initCanvas()
      if (this.pages) this.setPages(...this.pages,{width:this.sheet.w,height:this.sheet.h})
    }
    setPages(front,back,{width,height}) {
      if (this.disposed) return
      this.release()
      this.sheet = new Sheet(width,height,!this.gpu)
      this.pages = [front,back]
      this.gpu?.upload(this.sheet,this.pages)
      this.resize()
      this.settle()
    }
    resize() {
      if (!this.sheet || this.disposed) return
      const width=this.container.clientWidth, height=this.container.clientHeight
      if (width<1 || height<1) return
      this.width=width
      this.height=height
      const max=this.gpu?.limit || 8192
      const ratio=Math.min(window.devicePixelRatio || 1, 3, max/width, max/height, Math.sqrt(10000000/(width*height)))
      const w=Math.max(1,Math.round(width*ratio)),h=Math.max(1,Math.round(height*ratio))
      if (this.canvas.width!==w || this.canvas.height!==h) {
        this.canvas.width=w
        this.canvas.height=h
      }
      this.render()
    }
    render() {
      if (!this.width || !this.sheet) return
      const {width,height,sheet,angle}=this
      sheet.project(width/2,height/2,angle)
      if (this.gpu) this.gpu.draw(sheet,width,height)
      else draw2D(this.ctx,sheet,this.pages,width,height,this.back,this.animating || !!this.grip)
      // Only the projected receipt can capture input. All surrounding space is
      // available for native scrolling, even when the stage spans several screens.
      const polygon = sheet.border.map(p => {
        const i=p*6
        return sheet.surface[i].toFixed(1)+'px '+sheet.surface[i+1].toFixed(1)+'px'
      }).join(',')
      this.hit.style.clipPath='polygon('+polygon+')'
      this.hit.style.pointerEvents='auto'
    }
    down(event) {
      if (!this.sheet || this.turn || this.grip || !event.isPrimary || event.button!==0) return
      const box=this.hit.getBoundingClientRect()
      const i=this.sheet.nearest((event.clientX-box.left)*this.width/box.width,(event.clientY-box.top)*this.height/box.height)
      const sign=this.back?-1:1
      const dx=this.sheet.pos[i]-this.sheet.home[i], dy=this.sheet.pos[i+1]-this.sheet.home[i+1]
      this.grip={i,sign,dx,dy,x:dx,y:dy,cx:event.clientX-sign*dx,cy:event.clientY-dy,id:event.pointerId,
        minX:-this.width*.5+12-this.sheet.home[i],maxX:this.width*.5-12-this.sheet.home[i],
        minY:-this.height*.5+12-this.sheet.home[i+1],maxY:this.height*.5-12-this.sheet.home[i+1],
        twist:0,lift:0}
      this.hit.setPointerCapture(event.pointerId)
      this.hit.style.cursor='grabbing'
      this.onGrab?.(true)
      this.play()
    }
    move(event) {
      const g=this.grip
      if (!g || event.pointerId!==g.id) return
      // Leave room for elastic motion but avoid storing excessive energy when
      // dragging a long receipt far beyond a narrow stage.
      const maxX=Math.min(this.sheet.w*.55, (this.width-this.sheet.w)*.55+44)
      const maxY=Math.min(this.sheet.h*.32, (this.height-this.sheet.h)*.55+44)
      g.x=clamp(g.sign*(event.clientX-g.cx), Math.max(g.minX,-maxX),Math.min(g.maxX,maxX))
      g.y=clamp(event.clientY-g.cy, Math.max(g.minY,-maxY),Math.min(g.maxY,maxY))
      this.play()
    }
    release(event) {
      const g=this.grip
      if (!g || (event?.pointerId!=null && event.pointerId!==g.id)) return
      this.grip=null
      if (this.hit.hasPointerCapture(g.id)) this.hit.releasePointerCapture(g.id)
      this.hit.style.cursor='grab'
      this.onGrab?.(false)
      this.play()
    }
    flip() {
      if (!this.sheet || this.disposed) return
      this.release()
      this.back=!this.back
      this.turn={from:this.angle,to:this.back?PI:0,start:performance.now()}
      this.onFlip?.(this.back)
      this.play()
    }
    reset() {
      if (this.disposed) return
      this.release()
      if (this.back) {
        this.back=false
        this.onFlip?.(false)
      }
      this.settle()
    }
    settle() {
      cancelAnimationFrame(this.frame)
      this.frame=0
      this.turn=null
      this.animating=false
      this.angle=this.back?PI:0
      if (this.sheet) {
        this.sheet.pos.set(this.sheet.home)
        this.sheet.prev.set(this.sheet.home)
        this.render()
      }
    }
    play() {
      if (this.disposed) return
      if (this.motion.matches) {
        // Preserve direct manipulation but disable the fling and animated turn.
        this.settle()
        if (this.grip) {
          for (let i=0; i<this.sheet.pos.length; i+=3) {
            this.sheet.pos[i]+=this.grip.x
            this.sheet.pos[i+1]+=this.grip.y
          }
          this.render()
        }
        return
      }
      this.lastAction=performance.now()
      if (this.frame) return
      this.animating=true
      this.lastTime=this.lastAction-STEP*1000
      this.remainder=0
      this.frame=requestAnimationFrame(now=>this.tick(now))
    }
    tick(now) {
      this.frame=0
      this.remainder+=clamp((now-this.lastTime)/1000,0,.06)
      this.lastTime=now
      if (this.turn) {
        const {start,from,to}=this.turn
        const t=clamp((now-start)/640,0,1)
        this.angle=from+(to-from)*(t*t*(3-2*t))
        if (t===1) this.turn=null
      }
      const g=this.grip
      while (this.remainder>=STEP) {
        if (g) {
          // Follow pointer impulses over several substeps to keep the force bounded.
          const sx=clamp((g.x-g.dx)*.54,-19,19), sy=clamp((g.y-g.dy)*.54,-19,19)
          g.dx+=sx
          g.dy+=sy
          const target=Math.min(this.sheet.w*.17,25+Math.hypot(g.dx,g.dy)*.17)
          g.lift+=(target-g.lift)*.23
          g.twist+=(clamp(sx*.02,-.27,.27)-g.twist)*.17
        }
        this.energy=this.sheet.integrate(g)
        this.remainder-=STEP
      }
      this.render()
      const age=now-this.lastAction
      if (!this.turn && !g && ((age>100 && this.energy<.027) || age>2200)) {
        this.settle()
        return
      }
      if (!this.turn && g && age>1400) {
        this.animating=false
        return
      }
      this.frame=requestAnimationFrame(time=>this.tick(time))
    }
    destroy() {
      this.disposed=true
      this.release()
      this.abort.abort()
      this.observer.disconnect()
      cancelAnimationFrame(this.frame)
      this.gpu?.destroy()
      this.canvas.remove()
      this.hit.remove()
      this.sheet=null
      this.pages=null
    }
  }
  window.PaperScene=PaperScene
})();
