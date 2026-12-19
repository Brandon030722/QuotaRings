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

  // Inextensible strip: move a rigid body and roll a section around a
  // cylinder. Arc length along the roll and distances along its axis are
  // preserved. Nothing pins a single vertex or stretches a printed line.
  class Sheet {
    constructor(width, height, coarse) {
      this.w = width
      this.h = height
      this.nx = coarse ? 10 : 26
      this.ny = clamp(Math.round(this.nx * height / width), 12, coarse ? 32 : 80)
      const stride = this.nx + 1
      const count = stride * (this.ny + 1)
      this.home = new Float32Array(3 * count)
      this.uv = new Float32Array(2 * count)
      this.surface = new Float32Array(6 * count)
      const faces = []
      this.border = []
      for (let y = 0; y <= this.ny; ++y) {
        for (let x = 0; x <= this.nx; ++x) {
          const p = y * stride + x, u = x / this.nx, v = y / this.ny
          this.uv.set([u, v], 2*p)
          this.home.set([(u - .5) * width, (v - .5) * height, 0], 3*p)
          if (x && y) faces.push(p-stride-1, p-1, p-stride, p-stride, p-1, p)
        }
      }
      for (let x=0; x<=this.nx; x++) this.border.push(x)
      for (let y=1; y<=this.ny; y++) this.border.push(y*stride+this.nx)
      for (let x=this.nx-1; x>=0; x--) this.border.push(this.ny*stride+x)
      for (let y=this.ny-1; y>0; y--) this.border.push(y*stride)
      this.faces = new Uint16Array(faces)
      this.pos = this.home.slice()
      this.folds = new window.PaperFolds(this)
      this.reset()
    }

    reset() {
      this.folds.reset()
      this.dx = this.dy = this.vx = this.vy = 0
      this.yaw = this.pitch = this.roll = this.curl = this.lift = 0
      this.yawV = this.pitchV = this.rollV = this.curlV = this.liftV = 0
      this.axisX = 0
      this.axisY = 1
      this.depth = this.w * .3
      this.shape()
    }

    grab(i,sign=1) {
      this.folds.grip(i,sign)
      const x = 2 * this.home[i] / this.w, y = 2 * this.home[i+1] / this.h
      const edge = Math.max(Math.abs(x),Math.abs(y))
      this.gx = x
      this.gy = y
      // Lifting a corner rolls a diagonal strip. In the middle the whole
      // sheet tilts with a much gentler bow, without a dimple at the finger.
      const ax = x*x*x, ay = y*y*y
      const norm = Math.hypot(ax,ay)
      this.axisX = norm > .04 ? ax / norm : 0
      this.axisY = norm > .04 ? ay / norm : 1
      this.edge = clamp((edge - .46) / .54, 0, 1)
      this.depth = Math.min(this.w * (.72 - .36*this.edge),
        this.w * Math.abs(this.axisX) + this.h * Math.abs(this.axisY))
      this.curl = this.curlV = 0
    }

    // Fixed 90 Hz damped oscillators for the pose, not individual pixels.
    // Angular inertia lets the opposite end trail a change of direction.
    integrate(g) {
      const w = this.w
      let energy = 0
      const spring = (key,target,k,damping,scale) => {
        const velocity = key + 'V'
        this[velocity] = damping*this[velocity] + k*(target-this[key])
        this[key] += this[velocity]
        energy = Math.max(energy, scale * Math.max(Math.abs(this[velocity]), Math.abs(this[key]-target)*.15))
      }
      if (g) {
        const vx = g.dx - this.dx, vy = g.dy - this.dy
        this.vx = .48*this.vx + .52*vx
        this.vy = .48*this.vy + .52*vy
        this.dx = g.dx
        this.dy = g.dy
      } else {
        this.vx = .57*this.vx - .104*this.dx
        this.vy = .57*this.vy - .104*this.dy
        this.dx += this.vx
        this.dy += this.vy
        energy = Math.max(Math.abs(this.vx),Math.abs(this.vy),Math.abs(this.dx)*.16,Math.abs(this.dy)*.16)
      }
      const sx = clamp((this.dx + 8*this.vx)/w,-.72,.72)
      const sy = clamp((this.dy + 8*this.vy)/w,-.48,.48)
      const torque = g ? this.gx*sy-this.gy*sx : 0
      const inward = g ? -sx*this.axisX-sy*this.axisY : 0
      const bend = g ? .16 + this.edge*(.85 + .32*Math.abs(this.gx*this.gy) + .36*inward) : 0
      spring('curl',g ? g.sign*clamp(bend,.06,1.20) : 0,.115,.52,this.depth)
      spring('lift',g ? g.sign*w*(.034+.012*this.edge) : 0,.114,.51,1)
      spring('roll',clamp(.145*torque,-.112,.112),.105,.56,this.h)
      spring('yaw',g ? g.sign*(.21*sx-.095*this.gx) : 0,.117,.59,w)
      spring('pitch',g ? g.sign*(.15*sy+.04*this.gy) : 0,.106,.56,this.h)
      energy=Math.max(energy,this.folds.update(g,STEP))
      this.shape()
      return energy
    }

    shape() {
      const {pos,home,w,h,axisX:ax,axisY:ay,depth} = this
      const start = (Math.abs(ax)*w + Math.abs(ay)*h)*.5 - depth
      const flat = .06
      const k = Math.sign(this.curl)*Math.max(0,Math.abs(this.curl)-flat)/depth
      // The roll leaves a shallow set at the two cut ends. As the paper
      // is lifted in a different direction the old set flattens out.
      const memory = 1 - Math.min(1,Math.abs(this.curl)/flat)
      const edge = Math.min(w*.32,h*.21)
      const cy=Math.cos(this.yaw), sy=Math.sin(this.yaw)
      const cp=Math.cos(this.pitch), sp=Math.sin(this.pitch)
      const cr=Math.cos(this.roll), sr=Math.sin(this.roll)
      for (let i=0; i<pos.length; i+=3) {
        let x=home[i], y=home[i+1], z=0
        const d = ax*x + ay*y - start
        if (d > 0 && Math.abs(k) > 1e-8) {
          const arc = k*d, delta = Math.sin(arc)/k - d
          x += ax*delta
          y += ay*delta
          z = (1 - Math.cos(arc))/k
        }
        const end = Math.abs(y) - h*.5 + edge
        if (end > 0 && memory > .0001) {
          const curve = (y<0 ? .14 : .24)*memory/edge
          y += Math.sign(y)*(Math.sin(curve*end)/curve-end)
          z += (1-Math.cos(curve*end))/curve
        }
        const X = cy*x+sy*z, Z = cy*z-sy*x
        const Y = cp*y-sp*Z
        pos[i]   = cr*X-sr*Y + this.dx
        pos[i+1] = sr*X+cr*Y + this.dy
        pos[i+2] = sp*y+cp*Z + this.lift
      }
      this.folds.apply()
    }

    project(cx, cy, angle) {
      const {pos, surface:s, nx, ny} = this
      const cos = Math.cos(angle), sin = Math.sin(angle)
      const lens = Math.max(2100, this.h*3.3, this.w*7)
      let left=Infinity, right=-Infinity, top=Infinity, bottom=-Infinity
      for (let i=0,j=0; i<pos.length; i+=3,j+=6) {
        // Turn about one axis. The cut ends no longer twist past each other.
        const x=pos[i]*cos + pos[i+2]*sin
        const z=pos[i+2]*cos - pos[i]*sin
        const scale = lens/(lens-z)
        s[j]=x*scale
        s[j+1]=pos[i+1]*scale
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
    'varying vec2 coord; varying vec3 n, world;' +
    'void main(){coord=uv;n=normal;world=point;gl_Position=vec4(point.x*2./size.x-1.,1.-point.y*2./size.y,-point.z/2400.,1.);}'
  const fragment = facets => (facets?'#extension GL_OES_standard_derivatives : enable\n':'') +
    'precision mediump float; varying vec2 coord; varying vec3 n, world; uniform float creased;' +
    'uniform sampler2D frontInk, backInk;' +
    'void main(){' +
    'vec4 ink=gl_FrontFacing?texture2D(frontInk,coord):texture2D(backInk,vec2(1.-coord.x,coord.y));' +
    'if(ink.a<.001)discard;' +
    'vec3 N=normalize(n)*(gl_FrontFacing?1.:-1.);' +
    (facets ? 'vec3 face=cross(dFdy(world),dFdx(world));' +
      'N=normalize(mix(N,normalize(face),creased));' : '') +
    'float light=dot(N,vec3(-.23,-.64,.73));' +
    'float shine=pow(max(0.,dot(N,vec3(-.22,-.28,.93))),48.);' +
    'float diffuse=clamp(.665+.454*light+.041*shine,.49,1.062);' +
    'float occlusion=clamp(.87+.001*world.z,.72,.99);' +
    'diffuse=mix(diffuse,occlusion*clamp(.58+.56*light,.31,1.09),creased);' +
    'gl_FragColor=vec4(ink.rgb*diffuse,ink.a);' +
    '}'

  class GPU {
    constructor(gl) {
      const p = gl.createProgram()
      const FS=fragment(!!gl.getExtension('OES_standard_derivatives'))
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
      this.creased=gl.getUniformLocation(p,'creased')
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
      gl.uniform1f(this.creased,Math.min(.8,sheet.folds.fold+.31*sheet.folds.pressure))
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

  // Machines without GPU acceleration still use the same geometry. At rest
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
    // Painter's order is needed when the folded paper overlaps itself.
    const crease=Math.min(1,sheet.folds.fold+sheet.folds.pressure)
    const order=sheet.folds.fold ? Array.from({length:faces.length/3},(_,i)=>3*i) : null
    if (order) {
      const z=k=>s[faces[k]*6+2]+s[faces[k+1]*6+2]+s[faces[k+2]*6+2]
      order.sort((a,b)=>z(a)-z(b))
    }
    for (let idx=0; idx<faces.length; idx+=3) {
      const k=order ? order[idx/3] : idx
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
      if (crease>.001) {
        const az=s[6*j+2]-s[6*i+2], bz=s[6*l+2]-s[6*i+2]
        const nx=ay*bz-az*by, ny=az*bx-ax*bz, nz=ax*by-ay*bx
        const light=(flipped?1:-1)*(-.23*nx-.64*ny+.73*nz)/Math.max(.001,Math.hypot(nx,ny,nz))
        ctx.setTransform(1,0,0,1,0,0)
        ctx.globalAlpha=clamp((.35-.49*light)*crease,0,.66)
        ctx.fillStyle='#15151a'
        ctx.fill()
      }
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
      this.shadowStep=-1
      this.canvas.style.cssText='position:absolute;inset:0;width:100%;height:100%;pointer-events:none'
      if (!this.cast) {
        this.cast=document.createElement('div')
        this.cast.style.cssText='position:absolute;inset:0;pointer-events:none;filter:blur(6px)'
        this.penumbra=document.createElement('div')
        this.penumbra.style.cssText='width:100%;height:100%;background:rgba(11,13,14,.25)'
        this.cast.append(this.penumbra)
        this.canvas.before(this.cast)
      }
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
      // A low contact shadow under the cut edge separates from the desk on lift.
      const level = Math.round(Math.min(1,Math.abs(sheet.lift)/(sheet.w*.04) + .65*Math.abs(Math.sin(angle)))*10)
      if (this.shadowStep !== level) {
        this.shadowStep=level
        const t=level/10
        this.canvas.style.filter='drop-shadow(0 '+(1+4*t)+'px '+(1.25+3*t)+'px rgba(12,15,19,'+(.35-.18*t)+')) '+
          'drop-shadow('+(3+4*t)+'px '+(9+12*t)+'px '+(10+5*t)+'px rgba(9,12,17,.32))'
      }
      if (this.gpu) this.gpu.draw(sheet,width,height)
      else draw2D(this.ctx,sheet,this.pages,width,height,this.back,this.animating || !!this.grip)
      // Only the projected receipt can capture input. All surrounding space is
      // available for native scrolling, even when the stage spans several screens.
      const shadow=[]
      const polygon = sheet.border.map(p => {
        const i=p*6
        const depth=Math.max(0,Math.min(110,sheet.surface[i+2]))
        shadow.push((sheet.surface[i]+1.6+depth*.15).toFixed(1)+'px '+
          (sheet.surface[i+1]+3+depth*.31).toFixed(1)+'px')
        return sheet.surface[i].toFixed(1)+'px '+sheet.surface[i+1].toFixed(1)+'px'
      }).join(',')
      this.penumbra.style.clipPath='polygon('+shadow.join(',')+')'
      this.hit.style.clipPath='polygon('+polygon+')'
      this.hit.style.pointerEvents='auto'
    }
    force(event) {
      return event.pointerType==='mouse' ? 0 : clamp(((event.pressure||0)-.35)*1.55,0,1)
    }
    down(event) {
      if (!this.sheet || this.turn || this.sheet.folds.active || event.button!==0) return
      const g=this.grip
      if (g && !g.pinch && event.pointerType==='touch' && event.pointerId!==g.id) {
        const x=event.clientX, y=event.clientY
        g.pinch={id:event.pointerId,x,y,d:Math.max(1,Math.hypot(x-g.px,y-g.py)),
          cx:(x+g.px)*.5-g.sign*g.dx,cy:(y+g.py)*.5-g.dy}
        this.hit.setPointerCapture(event.pointerId)
        const box=this.hit.getBoundingClientRect()
        const i=this.sheet.nearest(((x+g.px)*.5-box.left)*this.width/box.width,
          ((y+g.py)*.5-box.top)*this.height/box.height)
        this.sheet.grab(i,g.sign)
        this.play()
        return
      }
      if (g || !event.isPrimary) return
      const box=this.hit.getBoundingClientRect()
      const i=this.sheet.nearest((event.clientX-box.left)*this.width/box.width,(event.clientY-box.top)*this.height/box.height)
      const sign=this.back?-1:1
      const {dx,dy}=this.sheet
      this.sheet.grab(i,sign)
      this.grip={i,sign,dx,dy,x:dx,y:dy,cx:event.clientX-sign*dx,cy:event.clientY-dy,id:event.pointerId,
        px:event.clientX,py:event.clientY,startX:event.clientX,startY:event.clientY,
        rub:new window.PaperRub(event.clientX,event.clientY,this.sheet.w,event.timeStamp),
        force:this.force(event),
        minX:-this.width*.5+12-this.sheet.home[i],maxX:this.width*.5-12-this.sheet.home[i],
        minY:-this.height*.5+12-this.sheet.home[i+1],maxY:this.height*.5-12-this.sheet.home[i+1]}
      this.hit.setPointerCapture(event.pointerId)
      this.hit.style.cursor='grabbing'
      this.onGrab?.(true)
      this.play()
    }
    move(event) {
      const g=this.grip
      if (!g) return
      if (event.pointerId===g.id) {
        g.px=event.clientX
        g.py=event.clientY
        g.force=this.force(event)
      } else if (event.pointerId===g.pinch?.id) {
        g.pinch.x=event.clientX
        g.pinch.y=event.clientY
      } else return
      let x=g.px-g.cx, y=g.py-g.cy
      if (g.pinch) {
        const p=g.pinch
        x=(p.x+g.px)*.5-p.cx
        y=(p.y+g.py)*.5-p.cy
        const ratio=Math.hypot(p.x-g.px,p.y-g.py)/p.d
        g.squeeze=clamp((1-ratio)*1.8,0,1)
        if (p.d>75 && ratio<.28 && !this.motion.matches) this.sheet.folds.crush()
      } else {
        const inward=(g.startX-g.px)*this.sheet.gx*g.sign+(g.startY-g.py)*this.sheet.gy
        g.squeeze=clamp(inward/(this.sheet.w*.27),0,1)
        if (!this.motion.matches && g.rub.sample(g.px,g.py,event.timeStamp)) this.sheet.folds.crush()
      }
      // Leave room for elastic motion but avoid storing excessive energy when
      // dragging a long receipt far beyond a narrow stage.
      const maxX=Math.min(this.sheet.w*.55, (this.width-this.sheet.w)*.55+44)
      const maxY=Math.min(this.sheet.h*.32, (this.height-this.sheet.h)*.55+44)
      if (this.sheet.folds.active) {
        // Once folded, the visible bundle fits in a smaller area than the sheet.
        const {w,folds}=this.sheet
        const dx=this.width*.5-.2*w, dy=this.height*.5-.2*w
        g.x=clamp(g.sign*x,-dx-folds.x,dx-folds.x)
        g.y=clamp(y,-dy-folds.y,dy-folds.y)
      } else {
        g.x=clamp(g.sign*x,Math.max(g.minX,-maxX),Math.min(g.maxX,maxX))
        g.y=clamp(y,Math.max(g.minY,-maxY),Math.min(g.maxY,maxY))
      }
      this.play()
    }
    release(event) {
      const g=this.grip
      if (!g || (event?.pointerId!=null && event.pointerId!==g.id && event.pointerId!==g.pinch?.id)) return
      this.grip=null
      if (g.pinch && this.hit.hasPointerCapture(g.pinch.id)) this.hit.releasePointerCapture(g.pinch.id)
      if (this.hit.hasPointerCapture(g.id)) this.hit.releasePointerCapture(g.id)
      this.hit.style.cursor='grab'
      this.onGrab?.(false)
      this.play()
    }
    flip() {
      if (!this.sheet || this.disposed) return
      this.release()
      if (this.sheet.folds.active) this.settle()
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
        this.sheet.reset()
        this.render()
      }
    }
    play() {
      if (this.disposed) return
      if (this.motion.matches) {
        // Preserve direct manipulation but disable the fling and animated turn.
        this.settle()
        if (this.grip) {
          this.sheet.dx=this.grip.x
          this.sheet.dy=this.grip.y
          this.sheet.shape()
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
        const t=clamp((now-start)/475,0,1)
        this.angle=from+(to-from)*(t*t*(3-2*t))
        if (t===1) this.turn=null
      }
      const g=this.grip
      while (this.remainder>=STEP) {
        if (g) {
          g.dx += (g.x-g.dx)*.76
          g.dy += (g.y-g.dy)*.76
        }
        this.energy=this.sheet.integrate(g)
        this.remainder-=STEP
      }
      this.render()
      const age=now-this.lastAction
      if (!this.turn && !g && !this.sheet.folds.active && ((age>100 && this.energy<.027) || age>730)) {
        this.settle()
        return
      }
      if (!this.turn && g && ((this.sheet.folds.fold===1 && age>100) || age>450) && this.energy<.025) {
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
      this.cast.remove()
      this.canvas.remove()
      this.hit.remove()
      this.sheet=null
      this.pages=null
    }
  }
  window.PaperScene=PaperScene
})();
