// Transient deformation of the sheet. The print surfaces stay untouched.
;(() => {
  'use strict'
  const cap = n => Math.max(0,Math.min(1,n))
  const ease = n => (n=cap(n), n*n*(3-2*n))

  // Accumulate real excursions, independent of pointer event / screen refresh
  // rate. A long throw, a single reversal or a tremor is still an ordinary drag.
  class Rub {
    constructor(x,y,width,time) {
      this.unit=Math.min(60,width*.145)
      this.x=x
      this.y=y
      this.last=time
      this.steps=[]
    }
    sample(x,y,time) {
      const dx=x-this.x, dy=y-this.y, len=Math.hypot(dx,dy)
      if (len<this.unit) return false
      const steps=this.steps
      if (time-this.last>310) steps.length=0
      this.last=time
      this.x=x
      this.y=y
      steps.push({x:dx/len,y:dy/len,time,distance:Math.min(2.6,len/this.unit)})
      while (time-steps[0].time>750 || steps.length>20) steps.shift()
      let distance=0, turns=0, angle=0, straight=0, across=0
      for (let i=0; i<steps.length; ++i) {
        const a=steps[i], b=steps[i-1]
        distance+=a.distance
        straight+=a.x*a.distance
        across+=a.y*a.distance
        if (b) {
          const dot=a.x*b.x+a.y*b.y
          if (dot<-.32) turns++
          angle+=Math.atan2(a.y*b.x-a.x*b.y,dot)
        }
      }
      return (turns>=2 && distance>5.4) ||
        (distance>10 && Math.abs(angle)>4.5 && Math.hypot(straight,across)<distance*.31 && steps.length>=6)
    }
  }

  class Folds {
    constructor(sheet) {
      this.sheet=sheet
      this.pleat=new Float32Array(sheet.home.length)
      this.ball=new Float32Array(sheet.home.length)
      this.reset()
    }
    reset() {
      this.pressure=this.fold=this.elapsed=this.held=0
      this.sign=1
      this.slideX=this.slideY=0
      this.active=false
      this.reopening=false
    }
    grip(i,sign) {
      const {w,home}=this.sheet
      this.held=0
      this.sign=sign
      this.x=home[i]
      this.y=home[i+1]
      // Ridges fanning away from the point of compression. Displace the
      // material inwards as well as up, leaving the remote print undistorted.
      for (let p=0;p<home.length;p+=3) {
        const x=(home[p]-this.x)/w,y=(home[p+1]-this.y)/w
        const r=Math.hypot(x,y), theta=Math.atan2(y,x)
        const falloff=Math.exp(-10*r*r)
        const fan=Math.abs(Math.sin(4*theta+.6*Math.sin(3*theta)+1.9*r))
        const ridge=(1-fan)*(1-fan)
        const depth=falloff*(.046*(1-Math.exp(-23*r))*(ridge-.25)-.031*Math.exp(-150*r*r))
        this.pleat[p]=-w*x*.117*falloff
        this.pleat[p+1]=-w*y*.117*falloff
        this.pleat[p+2]=w*depth
      }
    }
    crush() {
      if (this.active) return
      this.active=true
      this.elapsed=0
      // Wrap the ends past the equator, folding spare length inside the
      // outer layer. Jittered ridges stay attached to the same UVs throughout.
      const {w,h,home}=this.sheet
      const seed=this.x*.07+this.y*.033
      const radius=.214*w
      for (let p=0;p<home.length;p+=3) {
        const x=home[p]/w, y=home[p+1]/w
        const a=Math.sin(12*x+7*y+seed), b=Math.sin(17*y-5*x)
        const noise=Math.sin(57*x+14*y+4*b)*Math.sin(48*y-31*x+3*a)
        const lon=x*6.85+.37*b+.21*a+.127*noise
        const lat=y*Math.max(4.8,6.8*w/h)+.22*a-.16*b+.115*noise
        const ridge=1-Math.abs(Math.sin(20*x-10*y+3*b)*Math.cos(14*y+2*a))
        const r=radius*(.85+.08*a+.05*b+.17*noise+.17*ridge)
        const ring=Math.cos(lat)*r
        this.ball[p]=Math.sin(lon)*ring+.067*r*b
        this.ball[p+1]=Math.sin(lat)*r*.98+.081*r*a
        this.ball[p+2]=Math.cos(lon)*ring+.058*r*noise
      }
    }
    update(grip,dt) {
      this.held=grip?this.held+dt:0
      const wait=grip ? ease((this.held-.12)/.28) : 0
      const target=grip ? Math.max(.53*wait,grip.squeeze||0,grip.force||0) : 0
      this.pressure+=(target-this.pressure)*(grip ? .22 : .14)
      if (this.pressure<.0005) this.pressure=0
      if (!this.active) return Math.abs(target-this.pressure)*10
      // Carry the bundle with the hand. Retain its last position during
      // release and let the unrolling paper draw it back to the desk.
      if (grip) {
        this.slideX+=(grip.dx-this.slideX)*.37
        this.slideY+=(grip.dy-this.slideY)*.37
      }
      this.elapsed+=dt
      if (this.elapsed<.34) this.fold=ease(this.elapsed/.34)
      else if (grip || this.elapsed<.48) this.fold=1
      else {
        if (!this.reopening) {
          this.openAt=this.elapsed
          this.reopening=true
        }
        this.fold=1-ease((this.elapsed-this.openAt)/.58)
        if (!this.fold) this.reset()
      }
      if (!this.active) return 0
      if (!grip || this.fold<1) return 1
      return Math.max(Math.abs(this.slideX-grip.dx),Math.abs(this.slideY-grip.dy))
    }
    apply() {
      const {pressure,fold:t,sign,pleat,ball}=this
      if (!pressure && !t) return
      const {w,h,pos,home}=this.sheet
      const local=pressure*(1-t)
      const bunch=4*t*(1-t), edge=Math.min(w,h)
      // Keep the bundle near the grip, including when the reader has
      // scrolled down a long ticket. The outer edges gather before the centre.
      const tx=this.x*.84+this.slideX, ty=this.y*.91+this.slideY
      const angle=this.slideX/w*1.8
      const sn=Math.sin(angle), cs=Math.cos(angle)
      for (let p=0;p<pos.length;p+=3) {
        pos[p]+=local*pleat[p]
        pos[p+1]+=local*pleat[p+1]
        pos[p+2]+=local*sign*pleat[p+2]
        if (!t) continue
        const u=home[p]/w, v=home[p+1]/h
        const s=t+bunch*(.28*(u*u+v*v)-.04)
        const ridge=Math.sin(29*v+4*u+Math.sin(13*u))*Math.cos(17*u-8*v)
        const x=ball[p]*cs+ball[p+2]*sn
        const z=sign*(ball[p+2]*cs-ball[p]*sn+.12*w)
        pos[p]+=(tx+x-pos[p])*s + bunch*(.084*ball[p+2] + .025*edge*ridge)
        pos[p+1]+=(ty+ball[p+1]-pos[p+1])*s + bunch*.1*ball[p]
        pos[p+2]+=(z-pos[p+2])*s + sign*bunch*(.085*edge*ridge+.33*ball[p+2])
      }
    }
  }
  window.PaperFolds=Folds
  window.PaperRub=Rub
})()
