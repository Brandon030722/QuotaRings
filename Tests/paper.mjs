// Exercise the geometry and gesture recognizer embedded in BOTH desktop bundles.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import vm from 'node:vm'

const html=readFileSync('.build/Receipt.html','utf8')
const window={}
const context=vm.createContext({window,Math})
for (const [,code] of html.matchAll(/<script>([\s\S]*?)<\/script>/g)) {
  if (code.includes('window.PaperFolds=') || code.includes('window.PaperScene=')) {
    vm.runInContext(code.replace('window.PaperScene=PaperScene','window.Sheet=Sheet;window.PaperScene=PaperScene'),context)
  }
}
const {PaperRub,Sheet}=window
function trigger(x,interval=56) {
  const r=new PaperRub(0,0,350,0)
  return x.some((p,i)=>r.sample(p,0,interval*(i+1)))
}
assert(!trigger([10,-6,5,-3,9,-5]))
assert(!trigger([75,160,240,325,410,580,720]))
assert(!trigger([65,150,240,150,70,-25,-105]))
assert(!trigger([110,-108,110,-108],400))
assert(trigger([105,-105,105,-105]))
assert(trigger([51,102,51,0,-51,-102,-51,0,51,102]))

const loop=new PaperRub(100,0,350,0)
assert(Array.from({length:12},(_,i)=>(i+1)*Math.PI/6).some((a,i)=>
  loop.sample(100*Math.cos(a),100*Math.sin(a),48*(i+1))))
let cases=0
for (const coarse of [true,false]) for (const h of [448,1005]) {
  const sheet=new Sheet(350,h,coarse)
  const {w,nx,ny,pos,surface,folds}=sheet
  const magnitude=arr=>Math.max(...arr.map(Math.abs))
  function footprint(sign) {
    sheet.project(310,h/2+35,sign===1?0:Math.PI)
    let l=Infinity,t=Infinity,r=-Infinity,b=-Infinity
    for(let i=0;i<surface.length;i+=6) {
      l=Math.min(l,surface[i]);r=Math.max(r,surface[i])
      t=Math.min(t,surface[i+1]);b=Math.max(b,surface[i+1])
    }
    assert(surface.every(Number.isFinite))
    assert(l>=0 && t>=0 && r<=620 && b<=h+70)
    return (r-l)*(b-t)
  }
  for (const sign of [-1,1]) for (const u of [0,.5,1]) for (const v of [0,.5,1]) {
    sheet.reset()
    const rest=pos.slice()
    const i=3*(Math.round(v*ny)*(nx+1)+Math.round(u*nx))
    sheet.grab(i,sign)
    const g={sign,dx:0,dy:0}
    for (let n=0;n<45;n++) sheet.integrate(g)
    assert(folds.pressure>.48 && !folds.active)
    assert(magnitude(folds.pleat)>w*.02)
    assert(footprint(sign)>w*h*.68)
    g.squeeze=1
    for (let n=0;n<18;n++) sheet.integrate(g)
    assert(folds.pressure>.96 && !folds.active)
    folds.crush()
    const early=u===0
    for (let n=0;n<34;n++) sheet.integrate(early?null:g)
    assert.equal(folds.fold,1)
    const area=footprint(sign)
    assert(area>.10*w*w && area<.42*w*w)
    if (!early) {
      g.dx=70
      for(let n=0;n<40;n++) sheet.integrate(g)
      assert(folds.slideX>65 && folds.fold===1)
    }
    for(let n=0;n<112;n++) sheet.integrate(null)
    assert(!folds.active && !folds.pressure && !folds.fold)
    assert(magnitude(pos.map((x,j)=>x-rest[j]))<.01)
    cases++
  }
}
console.log('PASS press, squeeze, rub thresholds, carry and early release on both faces, GPU and 2D ('+cases+' cases)')

// A pinched bundle must follow the midpoint, not only the first finger.
const scene=Object.create(window.PaperScene.prototype)
scene.motion={matches:false}
scene.hit={getBoundingClientRect:()=>({left:0,top:0,width:620,height:960}),
  setPointerCapture(){},hasPointerCapture(){return false},style:{}}
scene.width=620; scene.height=960
scene.sheet=new Sheet(350,890,false)
scene.sheet.project(310,480,0)
scene.play=()=>{}
const touch=(id,x,y)=>({pointerType:'touch',pointerId:id,isPrimary:id===1,clientX:x,clientY:y,
  timeStamp:0,button:0,pressure:.4})
scene.down(touch(1,170,480))
scene.down(touch(2,450,480))
scene.move(touch(1,300,480))
scene.move(touch(2,320,480))
assert(scene.sheet.folds.active)
scene.move(touch(1,410,410))
scene.move(touch(2,430,410))
assert.equal(scene.grip.x,110)
assert.equal(scene.grip.y,-70)
scene.release(touch(2,430,410))
assert.equal(scene.grip,null)
console.log('PASS two-finger compression, carry and release')
