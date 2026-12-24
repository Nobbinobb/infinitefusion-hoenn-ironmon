(() => {
"use strict";
function mountLake(host){const {PI,sin,cos,min,max,hypot,sqrt,exp,abs,floor,atan2,pow}=Math
const TAU=PI*2, deg=PI/180, clamp=x=>min(1,max(0,x)),mix=(x,y,t)=>x+(y-x)*t
const sm=x=>(x=clamp(x),x*x*(3-2*x))
const pulse=(t,a,b,c,d)=>sm((t-a)/(b-a))*sm((d-t)/(d-c))
const add=(a,b)=>[a[0]+b[0],a[1]+b[1],a[2]+b[2]]
const mul=(a,k)=>[a[0]*k,a[1]*k,a[2]*k]
const lerp=(a,b,t)=>[mix(a[0],b[0],t),mix(a[1],b[1],t),mix(a[2],b[2],t)]
const shift=(a,x,y,z)=>[x+a[0],y+a[1],z+a[2]]
const off=(p,x,y)=>[p[0]+x,p[1]+y]
const line=(a,b,f,q=0)=>[mix(a[0],b[0],f)-(b[1]-a[1])*q,mix(a[1],b[1],f)+(b[0]-a[0])*q]
const color=(a,b,k)=>{k=clamp(k);let r=((a>>16)*(1-k)+(b>>16)*k)|0,g=(((a>>8)&255)*(1-k)+((b>>8)&255)*k)|0,u=((a&255)*(1-k)+(b&255)*k)|0;return 'rgb('+r+','+g+','+u+')'}
function spline(rows,u){
  const n=rows.length
  const p=(u-floor(u))*n
  const i=floor(p),x=p-i
  const a=rows[(i+n-1)%n],b=rows[i],c=rows[(i+1)%n],d=rows[(i+2)%n]
  return b.map((v,k)=>v+.5*x*(c[k]-a[k]+x*(2*a[k]-5*v+4*c[k]-d[k]+x*(3*(v-c[k])+d[k]-a[k]))))
}
function sequence(table,t){
  let i=0
  while(i<table.length-2&&t>table[i+1][0])i++
  const a=table[max(i-1,0)],b=table[i],c=table[i+1],d=table[min(i+2,table.length-1)]
  const h=c[0]-b[0],f=clamp((t-b[0])/h)
  return b.slice(1).map((v,j)=>{
    const k=j+1,delta=c[k]-v
    const pre=(c[k]-a[k])/(c[0]-a[0])*h,post=(d[k]-b[k])/(d[0]-b[0])*h
    return v+delta*sm(f)+f*(1-f)*((1-f)*pre-f*post)
  })
}
function atelier(c){
  c.lineCap=c.lineJoin='round'
  const cache=new Map()
  function path(a){
    if(typeof a!=='string')return a
    if(!cache.has(a))cache.set(a,new Path2D(a))
    return cache.get(a)
  }
  function ink(p,t,w=.75){
    c.strokeStyle=t;c.lineWidth=w;c.stroke(path(p))
  }
  function fill(p,t,b,w){
    c.fillStyle=t;c.fill(path(p));if(b)ink(p,b,w)
  }
  function grad(a,b,...tones){
    const g=c.createLinearGradient(a[0],a[1],b[0],b[1])
    tones.forEach((v,i)=>g.addColorStop(i/(tones.length-1),v))
    return g
  }
  function dot(p,r,t,ry=r,tilt=0){
    c.beginPath();c.ellipse(p[0],p[1],r,ry,tilt,0,TAU);c.fillStyle=t;c.fill()
  }
  function draw(a,...pts){
    const p=new Path2D();p.moveTo(a[0],a[1])
    for(const part of pts){
      if(part.length===2)p.lineTo(...part)
      else if(part.length===4)p.quadraticCurveTo(...part)
      else p.bezierCurveTo(...part)
    }
    return p
  }
  function curve(a,b,d,e){return draw(a,[...b,...d,...e])}
  function disk(x,y,r,ink){
    const g=c.createRadialGradient(x,y,0,x,y,r)
    g.addColorStop(0,ink+'ce');g.addColorStop(.4,ink+'54');g.addColorStop(1,ink+'00')
    dot([x,y],r,g)
  }
  function plume(a,b,width,bend,tone,shadow,stroke,high,extra=0){
    const dx=b[0]-a[0],dy=b[1]-a[1],len=hypot(dx,dy)
    const w=width/max(6,len)
    const head=line(a,b,.36,bend)
    const q=line(a,b,.7,bend)
    const u=line(head,b,.04,w*1.76),v=line(q,b,-.05,w*1.7)
    const l=line(head,b,-.1,-w*1.69),r=line(q,b,.06,-w*1.63)
    const p=curve(a,u,v,b);p.bezierCurveTo(...r,...l,...a)
    fill(p,tone,stroke,.62)
    const h=curve(a,head,q,b)
    if(shadow){
      h.bezierCurveTo(...(extra?u:r),...(extra?v:l),...a)
      fill(h,shadow)
    }
    if(high)ink(curve(a,u,v,b),high,.67)
  }
  return {c,ink,fill,draw,dot,curve,disk,grad,plume}
}
const layer=sel=>{
 const c=host.querySelector(sel).getContext('2d')
 c.scale(2,2);return atelier(c)
}
const bird=layer('.asc-creature'),air=layer('.asc-air'),water=layer('.asc-water'),flora=layer('.asc-fireflies')

// Camera coordinates: down, right and toward the viewer are positive.
// Bank about the line of flight before pitching and yawing it into the world.
function orient(yaw,pitch,bank){
  const ay=sin(yaw),by=cos(yaw),ar=sin(bank),br=cos(bank),ap=sin(pitch),bp=cos(pitch)
  return ([x,y,z])=>{
    const lx=br*x-ar*y,ly=ar*x+br*y
    const h=ly*ap+bp*z
    return [lx*by+h*ay,ly*bp-z*ap,h*by-lx*ay]
  }
}
function project([x,y,z]){
  const scale=1170/(1170-z)
  return [x*scale,y*scale]
}
const setCamera=s=>{
  const view=orient(s.yaw,s.pitch,s.roll)
  return {view,P:p=>project(view(p))}
}
const norm=(v,len=1)=>mul(v,len/max(1e-8,hypot(...v)))
const sub=(a,b)=>a.map((v,i)=>v-b[i])
const orientRod=(length,forward,spread)=>[length*sin(deg*spread),length*cos(deg*spread)*cos(deg*forward),length*cos(deg*spread)*sin(deg*forward)]
// One cycle. Shoulder, elbow, hand, independent primaries, fore-aft sweep,
// wrist fold, crown tension, and relative height. Keyframes run through both reversals.
const strokeKeys=[
 [41,58,66,79,-8, -9,  1, 3],
 [33,52,65,81,-6, -6,  1, 8],
 [15,34,53,70, 0,  0,  1,10],
 [-5,11,30,44, 9,  2,  1, 7],
 [-19,-9,4,15,12, 4, .99, 0],
 [-25,-22,-17,-9,10,5,.96,-7],
 [-18,-26,-28,-27,4,-4,.93,-11],
 [3,-18,-33,-37,-5,-22,.86,-12],
 [26,5,-20,-34,-16,-40,.76,-10],
 [43,27,6,-13,-20,-47,.7,-7],
 [53,47,35,20,-21,-41,.75,-4],
 [49,56,56,57,-16,-22,.91,-1]
]
// The inside shoulder starts the recovery before the wrist, with the
// longest primaries trailing. Elevation and fore/aft sweep, in body space.
const insideStroke=[
  [10.26, 15,-6, 28,-1, 33,-1, 48,-2],
  [10.54,  1, 6,  9,13,  8,12, 16,13],
  [10.70,  8, 1,  8,13,  2,15,  4,16],
  [10.86, 22,-14,17, 0,  6, 5,  8, 7],
  [11.04, 30,-31,22,-22,19,-22,30,-25],
  [11.23, 48,-31,43,-23,41,-21,52,-29],
  [11.43, 62,-27,66,-10,63,-14,68,-25],
  [11.61, 58,-21,65,-10,68,-13,82,-21],
  [11.80, 31,-19,44,-14,57,-15,66,-13],
  [11.98,  1,-19, 9,-19,20,-21,34,-25],
  [12.19,-11,-17,-18,-16,-24,-17,-13,-23],
  [12.4, 28,-11,11,-10,-15,-9,-24,-9],
  [12.76, 43, 4, 46,11, 51,12, 57,10]
]
const inboundStroke=[
  [16.36,  3, 10, 11, 18, 19, 17, 32, 16],
  [16.53,-10,  1,-11,  9,-14,  7,-12, 10],
  [16.67,  1,-17,-10, -8,-22, -9,-29, -7],
  [16.86, 31,-31, 12,-23,-10,-20,-16,-22],
  [17.02, 48,-38, 42,-25, 30,-24, 21,-24],
  [17.22, 52,-35, 59,-30, 60,-31, 73,-29],
  [17.34, 41,-33, 54,-29, 59,-30, 78,-30],
  [17.52, 16,-32, 31,-26, 41,-24, 52,-27],
  [17.66,  1,-24, 10,-15, 12,-11, 17,-15],
  [17.86,  0,  2, -1, 13, -7, 11, -7, 14],
  [18.06, 14,  5, 10, 14, -4, 13, -6, 15]
]
const profile=S=>sm((abs(S.yaw)-.475)/.53)
function wing(A,S,side,cam){
  const {c,draw,dot,ink,fill,grad,curve}=A
  const {P}=cam
  const mirror=side===1, far=sm(.5+2.7*side*S.yaw)
  const q=profile(S),away=q*far,close=q*(1-far)
  // The outside wing holds the catch, the inside wrist folds into the turn.
  const {correction,flexion,hold,thrust}=S.airspeed
  const inside=(S.steer+correction*.66)*side
  const amount=min(1.055,max(0,S.flap-.095*inside))
  // Slow the outside wing through the power stroke as the body rolls level.
  const follow=side>0?.089*(11.91-S.t)*pulse(S.t,11.24,11.73,12.12,12.95):0
  const beat=S.beat+follow-side*(S.steer*.031+correction*.038)+side*.007*sin(S.angle*7)
  const k=spline(strokeKeys,beat)
  // Cock the wrist on a quick recovery. Open the fan and let the quills
  // follow the upper arm on the longer one.
  const recovery=sm(.5-.5*sin(TAU*beat-.06))
  const bend=flexion*(.31+.69*recovery)
  const tipLag=.031*bend+.008*correction*side
  const blade=spline(strokeKeys,beat-tipLag)
  k[2]=mix(k[2],blade[2],.54)
  k[3]=blade[3]
  k[4]+=thrust*34
  k[5]-=12*bend
  k[6]-=.079*bend
  const clearance=pulse(S.t,19.84,20.33,20.74,21.21)*(side===1?1:.18)
  // Reach into the bank with the inner hand. This keeps the leading edge
  // clear of the legs while the elbow folds back.
  const catchTurn=side===-1?pulse(S.t,9.87,10.64,11.27,11.96):0
  const plan=[5,14,9,13,-13,-19,.98]
  const [sh,el,hand,lead,sw,fold,fan]=plan.map((v,i)=>{
    const h=k[i]-33
    const high=i<=3?.5*(h+hypot(h,9)):0
    const flex=i===5?.73:i===4?.84:1
    const bias=[-3.1,-3.9,-4.6,-4.8,-7.2,-11,-.06][i]*inside
    const open=[3,6,9,13,-13,-15,1][i]
    return mix(mix(v,k[i]*flex-high*.234,amount),open,hold*.55)+bias+[7.2,11.8,14,14.4,-5.7,-9.6,-.04][i]*clearance+[1,3,4,5,14,21,.012][i]*catchTurn
  })
  const vec=(a,u,len)=>[side*cos(a*deg)*cos(u*deg)*len,-sin(a*deg)*len,cos(a*deg)*sin(u*deg)*len]
  // Seat the humerus in the shoulder, flex the elbow back and bring the wrist
  // forward. On the far side the wrist reaches outward through the turn.
  // Both joints live on the upper ribs in torso coordinates. Rotation,
  // flapping and foreshortening change the arm that leaves this socket.
  const root=[side*18,-19,-15]
  const raise=sm((lead+5)/55)
  const elbowPitch=sh+close*(9+3*raise)+away*(6+9*raise)
  const reach=el+close*4+away*(3+11*raise)
  const upperSweep=mix(sw-5,-12+.45*sw,close)
  const wristSweep=mix(fold,7+.14*fold,close)
  const inbound=S.t>15
  const unload=side>0?0:inbound?pulse(S.t,16.36,16.66,17.74,18.06):pulse(S.t,10.26,10.66,12.29,12.74)
  const curl=side>0?0:inbound?pulse(S.t,16.48,16.87,17.61,17.93):pulse(S.t,10.56,11.12,12.27,12.67)
  const take=unload?sequence(inbound?inboundStroke:insideStroke,S.t):[]
  const stroke=(j,v,len)=>{
    if(!unload)return v
    const a=take[2*j]*deg,f=take[2*j+1]*deg
    const target=[side*cos(a)*cos(f)*len,-sin(a)*cos(f)*len,sin(f)*len]
    return norm(lerp(v,target,unload),len)
  }
  const spreadIn=side<0?pulse(S.t,9.24,9.71,9.97,10.42):0
  const lift=side===-1?pulse(S.t,10.17,10.51,10.72,10.95)*10:0
  const shoulder=stroke(0,vec(elbowPitch,mix(upperSweep,9+.3*sw,away)+spreadIn*5,46),46)
  const arm=add(root,norm(shift(shoulder,0,-lift+.56*S.scapula,.6*S.protract),46))
  const wrist=add(arm,stroke(1,vec(reach,mix(wristSweep,19+.16*fold,away)+spreadIn*12,52),52))
  const knuckle=add(wrist,stroke(2,vec(hand+4*close+10*raise*away,mix(fold,-6+.18*fold+24*far,q)+spreadIn*11,26),26))
  const rootColor=0x6a80c1
  const light=clamp(.65+.25*sin(lead*deg)-.22*(1-fan)-.13*far-.105*catchTurn-.18*away+.03*close)
  const white=color(0xb8cdef,0xffffff,.66*light+.35)
  const sky=color(0x7793df,0xe8efff,light*(1-.12*far+.15*curl))
  const cover=color(0x6e88cb,0xc0d0ff,light)
  const rim=mirrored('#c1faff','#eee8ff')
  function mirrored(a,b){return mirror?b:a}
  const fanOuter=[]
  for(let i=0;i<10;i++){
    const u=i/9
    const base=lerp(knuckle,wrist,u)
    const theta=lead+2.6+(3.1+3.6*bend)*amount*cos(TAU*(beat-tipLag*u)-.3)*(1-u)-(73*fan+5)*u+4*sin(PI*u)
    const back=(fold*.83-3-18*u-13*(1-fan))*.87
    const reach=104-34*u+10*sin(u*PI)+3.7*sin(11*u)-2.4*(i%2)
    const tip=add(base,vec(theta,back+spreadIn*13*(1-u),reach))
    tip[2]-=17*u
    const arc=side*(.188+.034*bend+.082*sin(TAU*beat-1.6-u*.42)*amount+.016*mirror+.019*cos(i*3.12))*fan
    fanOuter.push({base,tip,arc,theta,width:(17.5-2*u)*fan+.9,index:i})
  }
  for(let j=1;j<=12;j++){
    const v=j/12,front=j<=6?lerp(wrist,arm,v*2):lerp(arm,root,(v-.5)*2)
    const theta=mix(lead+2.6-73*fan-5,sh-103,sm(v))-.09*hypot(hand-el,1.8)*sin(v*PI)

    const len=73*(1-v)+39*v+6*sin(PI*v)+1.4*cos(j*2.6)
    const tilt=mix((fold*.83-21-13*(1-fan))*.87,-17,v)
    const tip=shift(add(front,vec(theta,tilt,len)),0,0,-18-14*v)
    const arc=side*mix(.146,.051,v)
    fanOuter.push({base:front,tip,arc,theta,width:14-5*v,index:9+j})
  }
  // Articulate the quills about the span. As the wing turns, their chord runs
  // aft in depth, and the leading primaries lengthen relative to the inner row.
  if(q>0){
    const axes=[[1,0,0],[0,1,0],[0,0,1]].map(cam.view)
    const local=([a,b,d])=>axes.map(([x,y,z])=>x*a+y*b+z*d)
    const yawSweep=mix(-22+.19*fold,19+.14*fold,far)
    const outer=vec(lead+1.6+raise*(far?15:1)-4*(1-raise)*far,yawSweep,104)
    const main=cam.view(stroke(3,outer,104))
    const back=cam.view([0,0,-1])
    const shaft=cam.view(sub(wrist,root))
    function chord(v){
      const span=lerp(main,norm(shaft,104),v)
      const normal=norm([-side*span[1],side*span[0],0])
      const angle=Math.atan2(hypot(span[1],6),hypot(span[0],6))
      const retreat=(.22+.16*v)*(.64+.36*sin(angle))
      // Turn the long edge into the airflow on recovery. Keep the
      // trailing row pointed aft even when the wrist is nearly edge-on.
      const tucked=norm(shift(back,.14,.12+.14*v,.23))
      return norm(lerp(norm(lerp(normal,back,retreat)),tucked,curl))
    }
    const short=norm(shaft)
    const sweep=norm(main)
    function profileVector(u,v,i){
      const distance=104-26*u+4.9*sin(PI*u)+3.6*sin(3.2*PI*u)-3.4*(i%2)*(1-u)
      const spread=u*(1.25+.045*curl)
      const outerSpan=cos(spread)*distance
      const reach=mix(outerSpan,4,v)
      const width=sin(spread)*distance*(1-.54*v+.074*sin(PI*v))
      const tangent=norm(lerp(sweep,short,v))
      const trail=chord(v)
      const offset=add(mul(tangent,reach),mul(trail,width*(.98+.046*cos(S.wave-.5))*(1-.12*far+.15*curl)))
      return local(shift(offset,0,0,-5*u-7*v))
    }
    for(let i=0;i<fanOuter.length;i++){
      const f=fanOuter[i],u=min(i/9,1),v=max(0,(i-9)/12)
      const vec3=profileVector(u,v,i)
      f.tip=lerp(f.tip,add(f.base,vec3),q)
      f.arc=mix(f.arc,side*(.183-.087*v+.026*cos(S.wave-1.6*u)+.021*cos(2.6*i)),q)
      // The long tips straighten under load, then bend a little behind
      // the wrist as they fan back open.
      f.arc*=1-(1.4+.46*u-.15*v)*curl
      f.width*=(1-.14*away)*(1+.02*curl)
    }
  }
  // Keep the innermost quills short where the wing meets the back.
  for(let i=14;i<fanOuter.length;i++){
    const f=fanOuter[i],inner=sm((i-14)/7)
    f.tip=lerp(f.base,f.tip,1-.66*inner)
    f.width*=1-.34*inner
  }
  const ridge=[root,arm,wrist,knuckle].map(P)
  // Soft inner vane joins the secondary row into a single airfoil.
  const seat=(x,y,z)=>P(shift(root,x*side,y,z))
  const mantle=draw(seat(-14,1,7),[...seat(-5,-6,4),...seat(4,-4,-1),...seat(9,1,-7)],[...seat(7,10,-10),...seat(-1,15,-4),...seat(-9,12,0)],[...seat(-16,9,7),...seat(-14,1,7)])
  fill(mantle,grad(seat(-9,0,1),seat(0,13,-4),sky,cover,'#7992ce'),'#4b61a584',.75)
  const lining=new Path2D()
  lining.moveTo(...ridge[0])
  for(const pt of ridge.slice(1))lining.lineTo(...pt)
  // End the lining inside the curved vanes. A straight line to the outermost
  // quill would leave a triangular spur above its leading edge at full lift.
  for(const f of fanOuter){
    const t=.64-.19*max(0,1-f.index/3)
    const start=P(lerp(f.base,root,.09)),end=P(f.tip)
    const offset=3*t*(1-t)*f.arc*(1-.11*t)
    const along=t*(.9+t*(.42-.32*t))
    lining.lineTo(...line(start,end,along,offset))
  }
  lining.closePath()
  fill(lining,grad(ridge[0],ridge[3],color(rootColor,0xacc5ff,.33),sky))
  function vane(start,end,radius,bend,n,band){
    const len=max(4,hypot(end[0]-start[0],end[1]-start[1]))
    const w=side*min(radius/len,.47)
    // The opposite surface catches moonlight as the inside wing turns.
    const a=line(start,end,.30-.02*curl,bend-(1.25+.05*curl)*w)
    const b=line(start,end,.74+.07*curl,bend*.89-(.56+.48*curl)*w)
    const d=line(start,end,.28+.02*curl,bend+(1.3-.05*curl)*w)
    const e=line(start,end,.81-.07*curl,bend*.91+(1.04-.48*curl)*w)
    const blade=curve(start,a,b,end)
    blade.bezierCurveTo(...e,...d,...start)
    const f=clamp((n-6)/20)
    const base=band?color(0x435f9d,0xabb7ec,light*.55):color(rootColor,0xabc4fc,light*.36)
    const mid=band?color(0x6377bc,0xc0d3fa,light*(1-.64*f)):color(0x7691d9,0xedf2ff,.13+light*(.96-.62*f)-away*.18)
    const tip=band?color(0x7183cc,0xf2f9ff,1-f*.67-.49*away):color(0x9ca9ed,0xf4faff,1-f*.61-.81*away+.26*curl*(1-f))
    fill(blade,grad(start,end,base,mid,tip),'#324d9bc4',.63)
    const split=curve(start,line(start,end,.42,bend+.28*w),line(start,end,.76,bend*.8+.06*w),end)
    split.bezierCurveTo(...e,...d,...start)
    const opacity=c.globalAlpha
    const wash=grad(start,end,'#243b8261','#657bd732','#758eef10')
    const edge=grad(start,end,'#d7dcff12','#cddcff97',rim)
    if(curl<1){
      c.globalAlpha=opacity*(1-curl)
      fill(split,wash)
      ink(curve(start,a,b,end),edge,band?.7:1.04)
    }
    if(curl>0){
      c.globalAlpha=opacity*curl
      const reverse=curve(start,line(start,end,.42,bend-.28*w),line(start,end,.76,bend*.8-.06*w),end)
      reverse.bezierCurveTo(...b,...a,...start)
      fill(reverse,wash)
      ink(curve(start,d,e,end),edge,band?.7:1.04)
    }
    c.globalAlpha=opacity
    const inner=curve(start,line(start,end,.4,bend+.17*w),line(start,end,.72,bend*.79),end)
    ink(inner,grad(start,end,'#d7ebff15','#fbfaff62','#ffffff19'),.56)
  }
  for(let i=fanOuter.length-1;i>=0;i--){
    const f=fanOuter[i]
    vane(P(lerp(f.base,root,.09)),P(f.tip),f.width,f.arc,i,false)
  }
  for(let i=fanOuter.length-1;i>=1;i--){
    const f=fanOuter[i],base=lerp(f.base,root,.115)
    const length=.33+.22*exp(-i*.145)+.021*cos(i*4.13)
    const tip=lerp(f.base,f.tip,length)
    vane(P(shift(base,0,-1,2)),P(tip),f.width*.7,side*(1-2*curl)*.057,i,true)
  }
  const [a,b,d,e]=ridge
  {
    // One uninterrupted shoulder surface, from frontal to side view.
    const through=(j,offset=0)=>{
      const h=clamp(j/3)*3
      const i=min(floor(h),2),t=h-i
      const x=ridge[i],y=ridge[i+1],before=ridge[max(0,i-1)],after=ridge[min(3,i+2)]
      const pt=x.map((v,k)=>v+.5*t*(y[k]-before[k]+t*(2*before[k]-5*v+4*y[k]-after[k]+t*(3*(v-y[k])+after[k]-before[k]))))
      const [dx,dy]=x.map((v,k)=>y[k]-before[k]+2*t*(2*before[k]-5*v+4*y[k]-after[k])+3*t*t*(3*(v-y[k])+after[k]-before[k]))
      // When the humerus aims into the view, the projected tangent can
      // almost vanish. Keep the cuff oriented to the ribs through that pose.
      const free=sm((h-.22)/1.16)
      const m=side*(1-2*curl*sm((h-.7)/1.23))/hypot(dx,dy,32*(1-sm((h-.8)/.74))+4)
      const u=cam.view([0,1,0])
      return off(pt,offset*mix(.51*u[0],-dy*m,free),offset*mix(.51*u[1],dx*m,free))
    }
    const shade=far*(.25+.75*q)
    const tone=color(0xf6fcff,0xabbdea,shade)
    const lo=color(0x5368ae,0x395692,shade)
    const mid=color(0xacc4f8,0x728cd5,shade)
    const upper=new Path2D()
    const rimline=new Path2D()
    const pole=P(shift(root,-side*5,0,3))
    upper.moveTo(...pole)
    rimline.moveTo(...pole)
    for(let i=0;i<=30;i++){
      const t=i/10
      const pt=through(t,-2.5-3.1*exp(-t*1.2)-3*sin(t*.99)**2)
      upper.lineTo(...pt);rimline.lineTo(...pt)
    }
    upper.quadraticCurveTo(...through(3,5),...through(2.72,7))
    for(let i=27;i>=0;i--){
      const t=i/10
      upper.lineTo(...through(t,8+14*sm(1-t/2.75)))
    }
    upper.quadraticCurveTo(...P(shift(root,-side*9,13,3)),...pole)
    fill(upper,grad(a,e,lo,mid,tone,mid,tone),'#344d8aaf',.84)
    ink(rimline,grad(a,e,mid,tone,sky,tone),2.16)
    for(let row=0;row<2;row++){
      for(let j=10;j>=0;j--){
        const v=j/10,u=v*(row?2.16:2.33)+.025
        const base=through(u,row?-3.2:3)
        const dest=through(u+(row?.33:.44),row?12-6*v:24-10*v)
        const end=off(dest,side*(1-2*curl)*(row?2:6),1.5*sin(2.9*j))
        vane(base,end,(row?7.2:8.4)-2*v,.059*side*(1-2*curl),j,true)
      }
    }
    const peak=through(1.11,4)
    const hub=pole
    const under=through(.27,18)
    const junction=draw(hub,[...through(.14,-8),...through(.78,-5),...peak],[...through(.79,13),...through(.58,21),...under],[...P(shift(root,-side*10,12,2)),...P(shift(root,-side*10,2,2)),...hub])
    fill(junction,grad(through(.25,-5),under,tone,mid,lo),'#4259a978',.8)
    for(let i=0;i<4;i++){
      const src=off(hub,side*(i*1.4-1),i*2-1),tip=through(.89-.15*i,4+5.25*i)
      vane(src,tip,8-i*.44,-side*.1,5+i,true)
    }
    ink(curve(hub,through(.34,-10),through(.72,-3),peak),grad(hub,peak,tone,'#e5ffff',mid),1.42)
  }
}
// The forward-facing mask and horns turn with the neck. Distal horn tips sweep aft.
function crown(A,S,cam,head){
  const {c,draw,dot,ink,fill,grad,curve,disk}=A
  const side=S.look, aim=sin(side),wide=cos(side), blink=S.blink
  c.save();c.translate(...head);c.rotate(S.nod)
  const dark='#142460',indigo='#324fa4',milk='#f7fbff'
  function H(x,y,z=0){return [x*wide+aim*z,y+z*(S.dip*.236+S.reach*.201-.21*S.pitch-.020*S.press)]}
  const chin=H(0,17,29),beak=H(0,12,34)
  const rear=side>0?1:-1
  function scythe(h){
    const l=H(11*h,-5,9),u=H(19*h,-13,4)
    const rearSide=h===-1
    const tip=H(9*h,-70+(rearSide?11:0),42+14*h)
    const a=H(37*h,-26,-13),b=H(47*h,-63,-10)
    const f=curve(l,a,b,tip)
    f.bezierCurveTo(...H(58*h,-70,-15),...H(52*h,-33,-17),...u)
    f.quadraticCurveTo(...H(15*h,-12,7),...l)
    fill(f,grad(l,tip,'#081449','#2738a4','#253794','#5260d0','#142572'),'#030e3c',1)
    const mid=curve(u,H(43*h,-35,-16),H(51*h,-66,-12),tip)
    mid.bezierCurveTo(...b,...a,...l)
    fill(mid,grad(l,tip,'#405ded','#1b2996','#4a57cf','#96c7ff'))
    ink(curve(u,H(52*h,-33,-17),H(58*h,-70,-15),tip),grad(u,tip,'#213782','#28c1f2','#a2ecff','#e1eaff'),1)
    ink(curve(l,a,b,tip),grad(l,tip,'#4c6aef','#7890ff','#8d99ff'),.73)
    ink(curve(H(30*h,-44,-6),H(33*h,-56,-4),H(28*h,-66,10),tip),'#bbc6ff7c',.48)
  }
  scythe(rear)
  for(const h of [rear,-rear]){
    const f=H(22*h,-4,-1),tip=H(33*h,-26,-21),r=H(6*h,-13,0)
    const p=draw(f,[...H(31*h,-10,-12),...tip],[...H(25*h,-18,-12),...r])
    fill(p,grad(f,tip,'#788ed6','#dce9ff','#fff'),indigo,.85)
    ink(draw(f,[...H(28*h,-11,-12),...tip]),'#e4faff',1)
  }
  const cheek=H(3,-1,0)
  const cap=draw([-24,-2],[-24,-18,-12,-25,0,-25],[17,-25,24,-14,24,0],[24,11,...off(chin,5,0),...off(chin,1,6)],[...off(chin,-6,5),-25,13,-24,-2])
  fill(cap,grad([-18,-16],[16,18],'#feffff','#ebf2ff','#b3cafa','#8094d3'),dark,.96)
  const b2=H(-3,-2,15),jaw=1+3.1*pulse(S.t,7.95,8.25,8.8,9.17)+2.4*pulse(S.t,20.2,20.5,20.75,21.17)+.46*cos(9*S.angle)
  const throat=draw(H(-15,8,7),[...H(-8,18+jaw,18),...off(chin,0,4.9+jaw)],[...H(9,19+jaw,14),...H(16,6,8)],[...beak,...H(-15,8,7)])
  fill(throat,grad([0,5],[0,26],'#292561','#3a347b','#a6c2ff'),indigo,.9)
  const mask=draw(H(-12,10,9),[...H(-5,17,25),...off(beak,0,6)],[...H(6,16,24),...H(13,10,9)],[...off(chin,0,4.9+jaw),...off(chin,0,4.9+jaw)],[...H(-10,16,22),...H(-12,10,9)])
  fill(mask,'#1b224d')
  ink(draw(H(-6,16,23),[...off(chin,0,4.6+jaw),...H(6,16,23)]),'#e47dab',1.45)
  for(const h of [rear,-rear]){
    const r=H(h*8,-9,16)
    const pt=H(h*19,-23,-7)
    const p=draw(r,[...H(h*17,-14,14),...pt],[...H(h*9,-19,1),...H(h*5,-17,9)])
    fill(p,grad(r,pt,'#7997e5','#f5fbff'))
    const corner=H(21*h,4,0)
    const point=H(15*h,17,8)
    fill(draw(corner,[...H(23*h,10,0),...point],[...H(h*14,10,11),...H(8*h,5,15)]),grad(corner,point,'#8eade8','#e1f4ff','#fff'))
  }
  const facets=draw(H(-7,-17,10),[...H(-9,-12,16),...H(-3,-2,20)],[...H(-2,1,23),...H(0,5,24)],[...H(10,-10,11),...H(8,-18,8)],[...H(0,-24,0),...H(-7,-17,10)])
  fill(facets,grad([0,-20],[0,3],'#a2b9f1','#f5faff','#fff'))
  for(const h of [rear,-rear]){
    const size=clamp(1.09-.76*h*aim)
    if(size<.30)continue
    const x=H(11.45*h,-.45,17.1)
    c.save();c.globalAlpha=sm((size-.30)/.23);c.translate(...x);c.scale(h*size,1);c.rotate(-.08)
    fill('M-8 9Q-5 -2 -12 -18Q-1 -11 1 -6Q9 -9 14 -14Q11 -2 6 3Q-2 5 -8 9Z',grad([-1,6],[3,-12],'#111549','#171c62','#3543b4'),dark,.8)
    fill('M-7 5Q-4 -1 -10 -14Q-2 -10 1 -4Q7 -6 11 -9L4 -3Z','#4351bf')
    ink('M-7 6Q-5 -4 -10 -14','#829bff',.78)
    const hole=new Path2D('M-5 4Q-4 -3 8 -4Q5 5 -5 4')
    c.save();c.scale(1,1-.94*blink)
    fill(hole,'#ffecfb')
    c.clip(hole)
    const y=.32,q=.13+h*(aim*1.94+S.gaze)
    dot([q,y],4.6,grad([0,-5],[0,4],'#8a145e','#eb286f','#f85173','#ff9e7a'),5.1)
    dot([q,-.12],1.7,'#601747',3.65,-h*.13)
    dot([q-h*1.5,-1.7],1.24,'#fff')
    dot([q+1.6,1.9],.65,'#feedef')
    c.restore()
    ink('M-5 4Q-3 -3 9 -4','#120d37',1.23)
    c.restore()
  }
  const nose=draw(H(-2,-6,20),[...H(-5,4,20),...H(-11,7,14)],[...H(-4,12,26),...off(beak,0,7)],[...H(4,11,27),...H(13,6,14)],[...H(6,4,19),...H(2,-6,20)])
  fill(nose,grad(b2,beak,'#deeaff','#fff','#f9ffff','#b0c4f6'))
  ink(draw(H(-10,9,16),[...H(-4,13,28),...off(beak,0,7)],[...H(5,11,25),...H(13,7,14)]),dark,.91)
  for(const h of [-1,1])dot(H(2.8*h,10.7,30),.68,'#7186bf',1.17,h*.5)
  scythe(-rear)
  c.restore()
}
function anatomy(A,S,cam){
  const {P}=cam
  const {c,draw,dot,ink,fill,grad,curve,disk}=A
  const h=S.press
  const {bones,feet}=S
  const [chest,hips,head]=[bones.chest,bones.hips,bones.head].map(project)
  const dark='#243578',glacier='#b3f6ff'
  function tube(a,b,r,s,bend,far=false,rim=true){
    const len=max(4,hypot(b[0]-a[0],b[1]-a[1]))
    const t=r/len,u=s/len
    const l=line(a,b,0,t),m=line(a,b,1,u),e=line(a,b,1,-u),f=line(a,b,0,-t)
    const p=draw(l,[...line(a,b,.36,t+bend),...line(a,b,.78,u+bend),...m],[...line(a,b,1+u*1.35),...e],[...line(a,b,.7,-u+bend),...line(a,b,.35,-t+bend),...f],[...line(a,b,-t*1.45),...l])
    const stroke=grad(l,f,color(0x7793d9,0x405b9f,far),color(0xbfcfff,0x8299d9,far),color(0xf9fcff,0xaec3f4,far),color(0xc6d9fc,0x90a9e3,far),color(0x9eaff3,0x7593d7,far))
    fill(p,stroke,dark,.84)
    if(rim)ink(curve(l,line(a,b,.36,t+bend),line(a,b,.78,u+bend),m),glacier,.73)
  }
  function foot(p,side,k,far,ang,flex=0){
    c.save();c.translate(...p);c.rotate(ang);c.scale(k,k)
    for(let i=side;i!==-2*side;i-=side){
      c.save()
      c.translate(i*(8-.81*flex),(i===0?2:-.1)-i*.75+.96*abs(i)*flex)
      c.rotate(-i*(.18-.14*flex))
      fill('M-6 -6Q-5 -12 3 -9Q8 -6 6 1Q3 6 -4 5L-7 0',grad([-4,-7],[3,4],color(0xb0c5fb,0x7085cc,far),color(0xf5fbff,0xa6baf2,far),color(0x8d9ddd,0x5e79ba,far)),dark,.66)
      c.translate(0,2);c.rotate(side*.15*flex);c.scale(1,1-flex*(.36-.04*i));c.translate(0,-2)
      fill('M-4 3C-4 -1 1 -2 4 2Q7 11 0 16Q2 10 -4 3Z',grad([-4,2],[5,7],'#3847bc','#4f5cda','#10185c','#050d39'),'#0b194c',.84)
      ink('M-2 2Q0 -.5 3 4','#a2bdfe',.84);ink('M4 8Q4 13 0 16',glacier,.49)
      c.restore()
    }
    c.restore()
  }
  function legs(hind,side,far){
    const leg=feet[side===1?1:0]
    const trailing=leg.curl
    if(hind){
      const [hip,knee,ankle,paw]=leg.hind
      tube(ankle,paw,6.6,8.4,.065*side,far)
      tube(knee,ankle,9,6.2,-.08*side,far)
      tube(hip,knee,15.2,9.3,.16*side,far)
      for(let j=0;j<3;j++){
        const s=off(hip,side*(3+j*3),-5+j*3),t=line(knee,hip,.22+j*.1)
        A.plume(s,off(t,side*(4+j*3),5),4.5,.1*side,grad(s,t,'#c5d6ff','#f0f8ff','#b3ccff'),'#798fdd49','#597ac282','#d5ecff')
      }
      foot(paw,side,.88-leg.tuck*.07,far,leg.rearAngle,leg.toes)
    }else{
      const [arm,elbow,wrist,paw]=leg.front
      tube(arm,elbow,11.3,9,-.08*side,far)
      tube(elbow,wrist,8.6,5.6,.02*side,far)
      tube(wrist,paw,6.1,9.1,-.12*side,far)
      for(let j=0;j<3;j++){
        const a=off(arm,-side*3,j*3-5),b=off(line(arm,elbow,.67+j*.17),side*(10-3*j),-3)
        A.plume(a,b,6.4-1.1*j,.09*side,grad(a,b,'#9dacde','#e2edff','#b2cefc'),'#788dec62','#4569a98b','#edfeff')
      }
      foot(paw,side,.89-.069*trailing*(1-leg.R),far,leg.ang)
    }
  }
  // Keep the side facing the viewer lit as the animal turns through head-on.
  const sides=[-1,1]
  function near(side,hind){
    const depth=(hind?bones.rump:cam.view)([side,0,0])[2]
    return sm(.5+2.94*depth)
  }
  for(const side of sides){
    legs(true,side,1-near(side,true))
    legs(false,side,1-near(side,false))
  }
  const coat=grad(off(chest,-22,-10),off(hips,17,14),'#fcfeff','#c8d6ff','#94abe9','#526ba7')
  tube(hips,chest,20,29,.07,false)
  for(const side of sides){
    const k=near(side,true)
    if(!k)continue
    c.save();c.globalAlpha=k
    const leg=feet[side===1?1:0].hind
    const haunch=line(leg[0],leg[1],.32)
    const fluff=feet[side===1?1:0].held
    tube(leg[0],leg[1],15.1,9.3,.16*side,1-k)
    dot(haunch,15.9,grad(off(haunch,-13,-13),off(haunch,14,12),'#839cdd','#e9f4ff','#bac7fe','#738cd0'),18-1.8*fluff,-.34*side)
    for(let i=0;i<3;i++)A.plume(off(haunch,side*2,-14),off(haunch,side*(11+i*3),2+i*4),5,.05,'#c7d7ffaa','#728fca63','#778fd455','#e2f5ffbf')
    c.restore()
  }
  const neck=off(head,5*sin(-S.look),7)
  const wind=S.glide*(-sin(S.yaw))
  const dh=off(neck,-19,1),p=off(chest,-28,-1)
  const base=draw(dh,[...off(neck,-17,24),...off(p,-5,-11),...off(p,1,16)],[...off(chest,-31+10*wind,39-9*wind),...off(chest,-5+18*wind,48-9*wind),...off(chest,2+22*wind,50-11*wind)],[...off(chest,32+wind*13,31-7*wind),...off(chest,34,8),...off(chest,25,-6)],[...off(chest,19,-15),...off(neck,28,2),...off(neck,19,-9)])
  fill(base,coat,dark,.97)
  // This wing runs over the ribs and under the mane and the front leg.
  wing(A,S,1,cam)
  // Layer the neck feathers from the far shoulder around the front of the breast.
  for(let tier=0;tier<3;tier++){
    const v=tier/3
    for(let i=-6;i<=6;i++){
      const n=(i<0?-1:1)*(6-abs(i)),u=n/6
      const x=u*(21-v*6),y=(1-v)*25-10*abs(u)
      const mid=line(chest,neck,v*.87)
      const sweep=wind*.51-S.roll*.72+.04*sin(S.wave-2+u*.36)
      const dir=(x,y)=>off(mid,x*cos(sweep)+y*sin(sweep),-x*sin(sweep)+y*cos(sweep))
      const a=dir(x*.65,y-32+7*wind)
      const b=dir(x*(1.15+v*.45)+2.3*sin(3*n+S.angle*7)+4*sin(S.look)+5*wind,y+(1-u*u)*(19+3*cos(n*4.38))+6+3.1*S.effort*sin(S.wave-2.7+v*.65)-6*wind)
      const H=abs(u)-.25*u
      const tip=color(0xf7fbff,0x829cdd,H)
      A.plume(a,b,7.8-.9*v,u*.13-.064,grad(a,b,'#9babe2',tip,'#ecf4ff'),'#567ac443','#7485c47d','#bccffc')
    }
  }
  for(const side of sides){
    const k=near(side,false)
    if(!k)continue
    c.save();c.globalAlpha=k
    legs(false,side,1-k)
    const shoulder=feet[side===1?1:0].front[0]
    for(let i=0;i<3;i++)A.plume(off(shoulder,-side*8,-9+4*i),off(shoulder,side*(12-i*4),7+i*6),8,-.095*side,grad(off(shoulder,-6,-12),off(shoulder,8,16),'#e9f2ff','#fcfdff','#bac7f5'),'#adbef278','#7686c879','#eaffff')
    c.restore()
  }
  for(const sign of [-1,1]){
    for(let i=0;i<5;i++){
      const a=off(neck,8*sign,-8+i*5)
      const b=off(neck,(30-i*1.76+1.5*sin(S.angle*8+i*1.2))*sign,2+i*6)
      A.plume(a,b,5.8,-sign*.17,grad(a,b,'#5168af','#aabdff','#f2faff'),'#7696e247','#526eb588','#dbefff')
    }
  }
  crown(A,S,cam,head)
}
function streamer(A,S){
  const {c,fill,ink,grad}=A
  const pts=tailNodes(S)
  const axes=[]
  for(let j=0;j<pts.length-1;j++){
    const a=pts[max(0,j-1)],b=pts[j],d=pts[j+1],e=pts[min(j+2,pts.length-1)]
    for(let i=0;i<=12;i++){
      if(j&&i===0)continue
      const t=i/12
      const r=b.map((v,k)=>v+.5*t*(d[k]-a[k]+t*(2*a[k]-5*v+4*d[k]-e[k]+t*(3*(v-d[k])+e[k]-a[k]))))
      axes.push(r)
    }
  }
  const path=axes.map(([x,y,r],j)=>{
    const a=axes[max(j-1,0)],b=axes[min(j+1,axes.length-1)]
    const u=b[0]-a[0],v=b[1]-a[1],w=max(.12,r)/max(.2,hypot(u,v))
    return [x,y,v*w,-u*w]
  })
  function stripe(low,high,tone,edge){
    const p=new Path2D()
    for(const [x,y,u,v] of path)p.lineTo(x+low*u,y+low*v)
    for(let j=path.length-1;j>=0;j--){
      const [x,y,u,v]=path[j];p.lineTo(x+high*u,y+high*v)
    }
    p.closePath();fill(p,tone,edge,.96)
  }
  const origin=path[0],end=path[path.length-1]
  stripe(-1,1,grad(origin,end,'#879adb','#dce9ff','#ebf1ff','#8ba4f0','#c5f6ff'),'#425fa5')
  stripe(-.96,-.74,grad(origin,end,'#749eeb','#a3e6ff','#fff','#baebff'))
  stripe(-.76,.08,grad(origin,end,'#526bb68c','#758fde87','#6680d686','#62a5ff63'))
  stripe(.20,.87,grad(origin,end,'#afc6ff6e','#eff6ff','#fff','#d9fbff'))
  stripe(.76,.97,'#edfdffb0')
}
function renderBird(S){
  const A=bird,c=A.c
  c.clearRect(0,0,480,510)
  if(S.hidden||S.x< -500||S.x>850)return
  const cam=setCamera(S)
  c.save()
  c.translate(S.x,S.y)
  c.scale(S.size,S.size)
  // The camera stays on the animal's left through both banks. Keep the
  // same stack throughout, including the shallow counterturn on the skim.
  wing(A,S,-1,cam)
  streamer(A,S)
  anatomy(A,S,cam)
  c.restore()
}
const fullCycle=26
// World path at the shoulder girdle, before the stroke. Local +Z points forward.
// Seconds, x, y, scale, heading, pitch, bank, stroke strength and streamline.
const track=[
[-2.2,244,241,.91,-.21,.04,-.125,.91,.05],
[0,232,248,.925,-.34,.04,-.042,1,0],
[2.2,224,246,.913,-.30,.045,-.065,.97,.014],
[3.8,209,253,.906,-.47,-.075,-.084,.90,.106],
[4.9,204,262,.89,-.42,-.082,.054,.91,.10],
[5.95,217,264,.888,-.3,.018,.112,.96,.08],
[7.06,240,269,.901,-.14,.135,.052,1,0],
[8.47,259,244,.855,-.18,.165,.058,1,.04],
[9.33,263,225,.837,-.31,.102,-.135,.91,.14],
[9.98,260,232,.846,-.522,-.052,-.312,.73,.32],
[10.68,231,265,.866,-.862,-.252,-.475,.43,.69],
[11.08,197,278,.913,-1.035,-.138,-.406,.32,.875],
[11.46,151,257,.974,-1.09,.135,-.231,.54,.968],
[12.15,10,169,1.14,-1.157,.316,-.035,.85,1],
[13.13,-485,14,1.42,-1.11,.29,.12,.43,1],
[14,-704,-145,1.44,-1,.17,.1,.6,1],
[15,678,262,.16,-1.04,-.21,.2,.62,1],
[16.1,526,275,.18,-1.12,-.22,.19,.75,.9],
[17.45,368,303,.28,-1.06,-.25,-.11,.66,.97],
[18.4,275,341,.425,-.87,-.23,-.16,.16,1],
[19.35,215,379,.56,-.56,-.125,.068,.14,.822],
[19.92,185,383,.61,-.312,-.053,.091,.475,.762],
[20.19,177,379,.631,-.165,.046,.138,.93,.613],
[20.72,173,345,.657,.041,.221,.208,1,.438],
[21.75,195,286,.758,.173,.24,.14,1,.278],
[22.85,230,247,.853,.012,.123,-.079,.949,.132],
[23.8,244,241,.91,-.21,.04,-.125,.91,.05],
[26,232,248,.925,-.34,.04,-.042,1,0],
[28.2,224,246,.913,-.30,.045,-.065,.97,.014]]
const phase=t=>(t%fullCycle+fullCycle)%fullCycle
const poseAt=t=>sequence(track,phase(t))
// Time the catch and release separately. A short check is followed by a broader
// support stroke. During the turn and claw skim the existing trajectory sets the beat.
const hoverKeys=[
  [-1.22,-.92,.94,0,0,0],
  [0,0,1,0,0,0],
  [.52,.42,.99,.1,.02,.03],
  [1.01,.72,.91,.35,-.06,.08],
  [1.42,1,.76,.53,-.25,.04],
  [1.84,1.385,.64,.41,-.49,-.13],
  [2.26,1.775,.76,.3,-.25,.035],
  [2.62,2,1.06,-.14,.20,.14],
  [3.12,2.38,1.085,-.25,.35,.08],
  [3.53,2.63,.88,-.43,.10,-.02],
  [3.98,2.749,.66,-.76,-.38,-.15],
  [4.42,3,.94,.06,-.09,.05],
  [4.97,3.456,1.09,.32,.15,.13],
  [5.66,4,.895,.16,-.15,-.04],
  [6.36,4.42,.84,.025,-.34,-.1],
  [6.88,4.76,.92,.35,-.16,.045],
  [7.28,5,1.045,.13,.25,.12],
  [7.72,5.41,1.075,-.11,.43,.075],
  [8.44,6,.96,-.24,.14,-.07],
  [9.44,6.61,.91,.12,-.04,0],
  [10,7,1,0,0,0]
]
function strokes(t,seconds,angle){
  const base=18*t/fullCycle+.052*sin(angle*3)+.048*(1-cos(angle*5))+.018*sin(angle*6)+.215*pulse(t,18.1,19.65,20.86,22.69)
  const pass=floor(seconds/fullCycle)%3
  const breeze=[0,1,-1][pass]||0
  const approach=pulse(t,.05,1.16,7.53,9.03)
  const landing=pulse(t,21.29,22.76,24.78,25.99)
  const [when,power,fold,trim,thrust]=sequence(hoverKeys,min(t,9.5))
  const timing=approach*(.080*sin(1.84*t-1.6)+.066)*breeze
  const beat=mix(base,when,1-sm((t-8.28)/1.07))+timing+landing*(.072+.019*breeze)*sin(2.15*(t-20.9))
  const release=pulse(t,3.21,3.71,4.03,4.44)
  const hold=release*(1-.18*breeze)
  const recovery=landing*sin(2.3*(t-21.65)+.39*breeze)
  const depth=1+(power-1)*(1-sm((t-8.2)/1.16))+approach*.072*breeze*cos(2*t)-.19*landing+.161*recovery
  const correction=approach*(trim+.16*breeze*cos(t*2.36))-.18*recovery
  const flexion=approach*fold+.39*recovery
  return {beat,depth,correction,flexion,hold,breeze:breeze*(approach+landing),thrust:approach*thrust+.035*recovery}
}
function fly(seconds,still=false){
  const t=still?0:phase(seconds)
  let [x,y,size,yaw,pitch,roll,flap,glide]=poseAt(t)
  flap=clamp(flap);glide=clamp(glide)
  const angle=t*TAU/fullCycle
  const airspeed=strokes(t,still?0:seconds,angle)
  const beat=still?.095:airspeed.beat
  const wave=TAU*beat
  flap*=airspeed.depth
  const trim=airspeed.correction
  x+=2.9*trim
  y+=4.4*airspeed.hold+2.6*trim
  const next=poseAt(t+.23),past=poseAt(t-.19)
  const turn=next[3]-past[3]
  const steer=max(-1,min(1,1.32*roll+.91*turn+.24*(next[5]-past[5])))
  // Shoulders take the pressure near mid downstroke. The pelvis follows the sternum,
  // then the hocks and free end of the tail. Phase offsets are fractions of a beat.
  const sink=lag=>spline(strokeKeys,beat-lag)[7]
  const effort=flap*(.98+.06*cos(3*angle)+.13*pulse(t,19.9,20.36,20.75,21.64))
  const heave=sink(.038)*effort*1.17
  const recoil=effort*(sink(.15)-sink(.038))*1.07
  const hipLag=effort*(sink(.215)-sink(.15))
  const press=sin(wave-1.11)*effort
  const scapula=-2.72*effort*cos(wave+.54)
  const protract=3.12*press
  const drift=sin(wave-.4)*effort
  y+=size*heave
  x+=size*(.83*drift-2.95*press*sin(yaw)-heave*sin(roll)*.45)
  pitch+=.12*airspeed.thrust+.057*press+.023*drift-.018*flap*cos(2*wave-1.37)
  roll+=.020*sin(4*angle)+effort*(.016+.041*steer)*sin(wave+.6)+.065*trim
  const dip=pulse(t,2.4,3.8,4.55,5.75)
  const notice=pulse(t,1.26,1.63,2.04,2.7)
  const check=pulse(t,6.6,7.27,7.94,8.77)
  const survey=pulse(t,8.64,9.42,10.05,10.96)
  const reach=pulse(t,18.61,19.41,19.98,20.742)
  const look=max(-1.098,min(.87,next[3]*.95-.4*dip+.41*notice+.42*check-.29*survey-.065*glide+.038*sin(angle*5)+.085*reach))
  const blink=[1.54,4.72,7.89,10.36,17.65,21.64,24.51].reduce((r,n)=>max(r,pulse(t,n,n+.066,n+.104,n+.19)),0)
  const gaze=sin(7*angle)*.46+notice-check*.84-.94*pulse(t,8.48,8.84,9.33,10.11)
  const nod=roll*.26+dip*-.18+notice*.165-.14*check+.029*press-.056*reach
  const S={x,y,size,yaw,pitch,roll,flap,glide,t,beat,look,dip,blink,gaze,nod,reach,angle,body:size*heave,hidden:t>13.17&&t<15.92,
    heave,recoil,hipLag,press,scapula,protract,steer,wave,effort,turn,airspeed}
  const camera=setCamera(S)
  const chest=camera.view([0,5,0])
  const rump=orient(past[3]*.73+yaw*.27,past[4]*.77+pitch*.23,past[5]*.55+roll*.18)
  const hipFlex=34-24*glide-2.7*airspeed.hold
  const hips=add(chest,norm(shift(rump([0,hipFlex,-sqrt(66*66-hipFlex*hipFlex)]),-turn*11,recoil,0),66))
  const lean=12*sin(look-yaw)+turn*12
  const anchor=camera.view([0,-10,5])
  const lookTilt=6*dip+4*reach-2.8*notice
  const neck=orient(.57*yaw+.43*look,pitch*.45+next[4]*.35,roll*.45)
  const wantHead=shift(neck([lean,-40+19*glide+lookTilt,30+26*glide]),0,-heave*.44+recoil*.18,0)
  const head=add(anchor,wantHead)
  const bones={chest,hips,head,rump}
  S.bones=bones
  S.feet=[-1,1].map(side=>limbs(S,side,camera))
  // Match the altitude of the moving claw, not just the centre of the animal.
  const skim=pulse(t,19.055,19.49,20.15,20.445)
  if(skim)y=S.y=mix(y,442.85-size*S.feet[1].tip[1],skim)
  return S
}
// Fixed length articulated chains, in the local frame of the chest and pelvis.
function limbs(S,side,cam){
  const {t,glide,effort,wave,angle,press,steer,bones}=S
  const {hips,rump}=bones
  const swing=sin(wave-1.81+side*.21)*effort
  const loose=sin(wave-2.58+side*.22)*effort
  const flex=sin(wave-1.14+side*.13)*effort
  const asym=sin(angle*4+side)*2.5
  const curl=clamp(.65*glide+.35*poseAt(t-.15)[7])
  const R=S.reach*(side===1?1:.13)
  const carry=curl-.082*flex*(1-curl)
  const reach=(a,b)=>mix(a,b,R)
  const root=cam.view([side*20,5+S.scapula*.79,6+S.protract*.76])
  const armBasis=orient(S.yaw-.22*S.turn,S.pitch*.63,S.roll*.49)
  const fore=(from,l,tilt,spread)=>add(from,armBasis(orientRod(l,tilt,spread*side)))
  // Draw the forepaws up against the chest as the hindquarters tuck.
  const brace=(1-sm(curl/.57))*(S.dip*(side===1?1:.22)+pulse(t,21.64,22.27,22.73,23.42)*(side<0?.65:.13)+.18*pulse(t,.37,.71,1.05,1.6))
  const elbow=fore(root,30,reach(-33-23*carry+10*flex+side*3-5*brace,-19),reach(25-13*carry+1.4*asym,18))
  const wrist=fore(elbow,31,reach(68+carry-12*swing+side*8+11*brace,12),reach(10+asym-7*carry+6*steer*side,9))
  const paw=fore(wrist,20,reach(52-102*carry-16*loose+side*7+16*brace,11),reach(-3+asym*.95-6*carry,5))
  const ang=reach(-.116*side-.53*sin(S.yaw)+.18*loose-carry*.68-.058*press,-.04)
  const tip=off(project(paw),-15*sin(ang),15*cos(ang))
  const back=add(hips,rump([side*14,-2,7]))
  const rear=(from,l,tilt,spread)=>add(from,rump(orientRod(l,tilt,side*spread)))
  const tuck=clamp(mix(curl,poseAt(t-.195)[7],.52))
  // While suspended, the near leg rests higher. The two hocks yield at different
  // times under load and reset independently as the animal changes its balance.
  const hang=(1-sm((tuck-.08)/.65))*(1-pulse(t,9.91,10.71,20.92,22.46))
  const fold=side>0?pulse(t,1.16,1.61,2.08,2.75):pulse(t,3.84,4.52,4.93,5.53)
  const stretch=side>0?pulse(t,4.25,4.94,5.41,6.33):pulse(t,6.09,6.61,7.17,7.81)
  const shiftLoad=sin(3*angle+.91)+.42*sin(5*angle-1.21)+.4*S.airspeed.breeze
  const bias=side*(.064+.146*shiftLoad-.34*steer)
  const rest=clamp(.65+bias+.23*fold-.38*stretch-.103*S.dip+(side>0?.084:0)*S.dip)
  const load=(sin(wave-1.56-.14*side)+.22*sin(2*wave+.63))*effort
  const recoil=sin(wave-2.43-.12*side)*effort
  const trail=sin(wave-3.18-.16*side)*effort
  const held=hang*rest
  const knee=rear(back,29,mix(25-61*tuck+12*swing+5*side,32+23*rest+6.6*load+1.6*asym,hang),19-10*tuck+asym-4*held)
  const ankle=rear(knee,31,mix(-55-33*tuck+11*loose-5*side,-59-21*rest-5*recoil+3*side,hang),-2+asym-2.6*held)
  const heel=rear(ankle,27,mix(24-89*tuck+17*loose-6*side+.64*S.hipLag,15+25*rest+8*trail+2.4*asym-4*stretch,hang),10+side*steer*6-7*held)
  const rearAngle=mix(.11+.21*loose-1.11*tuck+.04*asym,-.25*sin(S.yaw)-.18*side+.12*trail+.21*rest-.14*stretch,hang)
  const toes=mix(.62*tuck,clamp(.21+.67*rest+.105*trail-.18*stretch),hang)
  return {front:[root,elbow,wrist,paw].map(project),hind:[back,knee,ankle,heel].map(project),tip,ang,rearAngle,curl,tuck,R,toes,held}
}
// The root trails the pelvis. Uncoiling propagates out along the spine.
// A short inverse-kinematics solve during the skim lets the tip stay in the water.
const tailLinks=[38,36,35,34,32,31,27,25]
function tailNodes(S){
  const {t,angle,glide,yaw,roll,heave,bones}=S
  const touch=pulse(t,4.55,6.03,7.23,8.52)
  const radii=[14.4,14.9,13,11.8,9.3,7.1,5.25,3.55,.18]
  const angles=[9,20,60,106,155,168,145,78]
  const p=[bones.hips]
  const avoid=pulse(t,17.4,18.79,20.86,22.58)
  for(let i=0;i<8;i++){
    const u=i/7,history=poseAt(t-.12-.51*u)
    const f=clamp(.24*glide+.76*history[7])
    const shiftBeat=S.wave-1.6-3.7*u
    const swish=sin(4*angle-3.1*u)
    const turn=angles[i]+swish*(7+4*u)+6.3*sin(3*angle+u*4.4)+7*sin(shiftBeat)*S.effort-17*touch*sin(u*PI)
    const lift=sm((yaw+.62)/.85)
    const a=deg*turn
    const bend=-.23-.43*lift+.48*sin(3.2*u-.56+roll)+.45*history[3]
    const yawTrail=history[3]-.24*sin(u*PI)-.18*sin(3*angle-u*3)-.35*avoid
    const pitchTrail=history[4]*.72+.038+.20*sin(shiftBeat-.5)*(.35+.65*u)-.12*avoid
    const kicked=[-sin(yawTrail)*cos(pitchTrail),sin(pitchTrail),-cos(yawTrail)*cos(pitchTrail)]
    // Retreat in depth as the loop uncurls. Rotate on the sphere and keep segment lengths.
    const spin=a*(1-f)
    const bendAway=mix(bend,-.68,sm(f/.6))
    const uncoil=[cos(spin)*cos(bendAway),sin(spin)*cos(bendAway),sin(bendAway)]
    const link=norm(lerp(uncoil,kicked,sm((f-.28)/.72)),tailLinks[i])
    p.push(add(p[i],link))
  }
  const end=p.at(-1),proj=project(end),scale=1-end[2]/1170
  const lake=(450-S.y)/S.size
  const contactX=(314-86*sm((t-5.0)/2.95)-S.x)/S.size
  const relax=sm((.82-glide)/.38)
  const freeY=mix(proj[1],174+11*sin(3*angle-.73)-.68*heave+5*sin(S.wave-3.31),relax*.79)
  const liftOut=pulse(t,19.35,20.14,20.83,22.58)
  const roof=(437-S.y)/S.size
  const unfurl=mix(freeY,47+32*(t-20.11)+11*sin((t-20.12)*3.9),liftOut)
  const softMin=(u,v)=>(u+v-sqrt((u-v)**2+236))*.5
  const target=[mix(proj[0]+(24-5*cos(3*S.angle))*liftOut,contactX,touch)*scale,mix(softMin(unfurl,roof),lake,touch)*scale,end[2]]
  const root=p[0]
  const correction=sub(target,end)
  for(let i=1;i<=8;i++)p[i]=add(p[i],mul(correction,sm(i/8)))
  for(let pass=0;pass<(touch>0?7:3);pass++){
    p[8]=target
    for(let i=7;i>=0;i--)p[i]=add(p[i+1],norm(sub(p[i],p[i+1]),tailLinks[i]))
    p[0]=root
    for(let i=0;i<8;i++)p[i+1]=add(p[i],norm(sub(p[i+1],p[i]),tailLinks[i]))
  }
  return p.map((v,i)=>[...project(v),radii[i]*1170/(1170-v[2])])
}
const glowMaps=new Map()
function soft(c,x,y,w,h,tint,alpha){
  if(alpha<.006||w<.05||h<.05)return
  let tex=glowMaps.get(tint)
  if(!tex){
    tex=document.createElement('canvas');tex.width=tex.height=96
    const g=tex.getContext('2d'),f=g.createRadialGradient(48,48,0,48,48,48)
    for(const [a,b] of [[0,'ff'],[.11,'e2'],[.35,'88'],[.69,'23'],[1,'00']])f.addColorStop(a,tint+b)
    g.fillStyle=f;g.fillRect(0,0,96,96);glowMaps.set(tint,tex)
  }
  c.globalAlpha=clamp(alpha);c.drawImage(tex,x-w,y-h,w*2,h*2)
}
function twinkle(A,x,y,r,tint,a){
  if(a<.03)return
  const {c}=A
  soft(c,x,y,r*3.1,r*3.1,tint,a*.6)
  c.globalAlpha=clamp(a)
  c.fillStyle='#f0ffff';c.beginPath()
  c.moveTo(x,y-r*1.41);c.quadraticCurveTo(x+.1*r,y-.12*r,x+r,y);c.quadraticCurveTo(x+.13*r,y+.13*r,x,y+r*1.36)
  c.quadraticCurveTo(x-.13*r,y+.13*r,x-r,y);c.quadraticCurveTo(x-.09*r,y-.1*r,x,y-r*1.41);c.fill()
}
let seed=94819
const rand=()=>((seed=(Math.imul(seed,1664525)+1013904223)>>>0)/4294967296)
const gleams=Array.from({length:42},(_,j)=>[j<32?rand()*263+209:rand()*460,rand()*142,rand()*TAU,rand()**3*1.56+.32])
const motes=Array.from({length:41},(_,j)=>[j%2?rand()*94:480-rand()*91,579+rand()*224,rand()*TAU,rand()])
const slivers=Array.from({length:121},(_,j)=>[j>72?rand()*470:240+(rand()-.5)*95,rand(),rand()*TAU,rand()])
const froth=Array.from({length:43},(_,i)=>[i%2?416:431,rand(),rand(),rand()])
const drops=Array.from({length:24},()=>[rand(),rand(),rand(),rand()])
const floatpath=[[0,37,342],[1.2,77,321],[2.5,124,224],[3.25,143,205],[3.9,136,237],[4.35,111,250],[5.3,36,354],[6,0,413]]
const sprites=host.querySelector('.asc-creature')
function skyWorld(A,S,total,animated){
  const {c,draw,dot,ink,grad}=A
  c.clearRect(0,0,480,510)
  const {angle,t}=S
  if(!animated)return
  c.save()
  const pulse=.5+.5*cos(3*angle)
  soft(c,188,77,108,94,'#79cfff',.035+.058*pulse)
  for(const [x,y,z,r] of gleams){
    const l=pow(.5+.5*cos(angle*(6+floor(z))+z*10),3.7)
    if(r>1)twinkle(A,x,y,r,'#ade6ff',.85*l)
    else {c.globalAlpha=.78*l;dot([x,y],r,'#e5faff')}
  }
  const elapsed=total%52
  for(const [time,x0,y0,len,d] of [[13.84,472,11,205,.49],[14.09,405,0,163,.38],[14.62,503,107,139,.32]]){
    const q=(elapsed-time)/d
    if(q<0||q>1)continue
    const x=x0-q*len,y=y0+q*len*.61,g=grad([x,y],[x+len*.48,y-len*.29],'#fbfdff','#83d9ffac','#96afff47','#c3afff00')
    const p=draw([x,y],[x+len*.47,y-len*.2867])
    const fade=sin(q*PI)**.7;c.globalAlpha=fade
    ink(p,g,1.35);c.globalAlpha=fade*.21;ink(p,g,4)
    twinkle(A,x,y,2.4,'#80e5ff',fade)
  }
  // Wisps and gravity-accelerated water threads align with the distant falls.
  for(const [X,u,v,w] of froth){
    const f=(t*1.5+u)%1
    const start=X===416?328:326
    const dropHeight=X===416?70:63
    const x=X+2.9*(v-.5)-5*f*f
    const y=start+dropHeight*f*f
    c.globalAlpha=.27*sin(f*PI)*w
    ink(draw([x,y],[x-.2,y+f*10]),'#ddf5ff',.65)
  }
  for(let i=0;i<8;i++){
    const u=i*.6+angle*(i%2?2:1)
    soft(c,359+i*11+23*cos(u),423+3*sin(u*3),45,14,'#9ccfff',.05+.042*sin(u))
  }
  if(t<6){
    const [x,y]=sequence(floatpath,t),a=sm(t/1.5)*sm((5.61-t)/1.2)
    const u=x+6*cos(9*t),v=y+5*sin(6.6*t)
    soft(c,u,v,13,13,'#b3ffdb',a*.7);soft(c,u,v,4,4,'#fff5b4',a)
    c.globalAlpha=a;dot([u,v],1.27,'#fffddc')
  }
  c.restore()
}
function glimmer(A,S,animated){
  const {c,dot}=A;c.clearRect(0,0,480,810)
  if(!animated)return
  c.save()
  for(const [x,y,z,r] of motes){
    const q=S.angle*(2+floor(3*r))+z
    const X=x+8*sin(q)+4*cos(2*q+z),Y=y+13*cos(q)+3*sin(q*3.0+z)
    const alpha=pow(.5+.5*cos(3*q+z*6),2.6)
    const color=r<.45?'#9aeaff':'#f9ea82'
    soft(c,X,Y,5+5*r,5+5*r,color,alpha*.67)
    c.globalAlpha=.95*alpha
    dot([X,Y],.6+r*.74,r<.45?'#ecffff':'#ffffcb')
  }
  c.restore()
}
function impact(A,x,y,f,r,a){
  if(f<0||f>1||a<.01)return
  const {c,grad}=A
  const q=(1-pow(1-f,1.4)),R=3+q*r
  const alpha=(1-sm(f))**1.25*sm(f*10)*a
  const tilt=.105+y*.000147
  const tint=grad([x-R,y],[x+R,y],'#38c8f9','#beeeff','#a5faff','#519bfd','#c2ecff')
  for(let j=0;j<6;j++){
    c.strokeStyle=tint
    const start=j*PI/3+f*.23
    c.beginPath();c.ellipse(x,y,R,R*tilt,0,start,start+1.05-.24*f*(.5+.5*sin(j)))
    c.globalAlpha=.72*alpha;c.lineWidth=.9+1.18*(1-f);c.stroke()
    c.globalAlpha=.28*alpha;c.lineWidth=3.0;c.stroke()
    c.beginPath();c.ellipse(x,y,R+1.4,R*tilt+.96,0,start,start+.64)
    c.globalAlpha=.83*alpha;c.lineWidth=.66;c.strokeStyle='#e3feff';c.stroke()
  }
  soft(c,x-R*.96,y+1,19,3,'#43bcff',alpha*.7)
  soft(c,x+R*.94,y-1.6,17,3,'#77f1ff',alpha*.8)
}
const trace=(time,paw)=>{
  const s=fly(time)
  const a=paw?s.feet[1].tip:tailNodes(s).at(-1)
  return [s.x+a[0]*s.size,s.y+a[1]*s.size]
}
const creases=[[5.98,false],[6.36,false],[6.85,false],[7.26,false],[19.44,true],[19.71,true],[19.97,true],[20.195,true]].map(([t,paw])=>({t,paw,x:trace(t,paw)[0],y:paw?442:450}))
function spray(A,S){
  const {c,dot,ink,draw}=A
  const t=S.t
  c.save()
  for(const item of creases){
    const {x,y,paw}=item
    const u=t-item.t
    if(u<0||u>1.3)continue
    soft(c,x,y,37,9,'#52dfff',.58*exp(-u*5))
    for(let i=0;i<(paw?17:10);i++){
      const [v,z,r,h]=drops[(i+floor(20*item.t))%drops.length]
      const age=u-z*.143
      const vx=(v-.32)*86,vy=42+77*r+(paw?17:0),fall=165
      if(age<=0||age>vy/fall)continue
      const X=x+vx*age,Y=y+age*(age*fall-vy)
      const glow=sm((vy/fall-age)*15)*.85
      c.globalAlpha=glow
      ink(draw([X,Y],[X-vx*.016,Y+.016*(vy-age*2*fall)]),'#79e5ff',.65+h*.43)
      dot([X,Y],.5+h*.86,'#fff')
      soft(c,X,Y,2.65,2.85,'#40caff',glow*.52)
    }
  }
  c.restore()
}
function surface(A,S,animated){
  const {c,grad,dot}=A
  c.clearRect(0,0,480,715)
  c.save()
  const t=S.t
  if(!S.hidden){
    const lineY=450-8*pulse(t,17,18.5,20.5,21.8)
    const sharp=pulse(t,18.3,19.5,20,21.2)
    // Render the live pose in reflected bands on the lake, with elliptical waves at contact.
    c.save()
    c.beginPath()
    c.moveTo(0,435);c.lineTo(480,435);c.lineTo(480,510)
    c.bezierCurveTo(451,540,386,579,334,715)
    c.lineTo(164,715);c.bezierCurveTo(112,620,48,555,0,530);c.closePath();c.clip()
    for(let j=0;j<258;j++){
      const v=j/258,y=lineY+j
      const roll=sin(.55*j-8*S.angle)+.57*sin(1.59*j+14*S.angle)
      const dy=j*(1.47-.26*sharp)+roll*(1.2+v*3.9)
      const choppy=.68+.22*sin(.83*j-5*S.angle)+.13*sin(j*2.35+9*S.angle)
      const x=(roll*7+sin(2.7*j+S.angle*9)*7+cos(j*3.1-S.angle*9)*5)*(.21+v)
      const fade=1-sm((abs(S.x-240)-80)/126)*sm((y-516)/90)
      c.globalAlpha=clamp(choppy*(.37+.13*sharp)*fade*(1-sm(v))**.81)
      c.drawImage(sprites,0,2*(lineY-dy-1),960,4.2,x,y,480,1.15)
    }
    c.restore()
  }
  if(animated){
    for(const [x,q,j,k] of slivers){
      const x0=x+7*sin(S.angle*3+j),y0=435+q*102
      const a=pow(.5+.5*sin(S.angle*10+j*5.2+k),2)
      soft(c,x0,y0,3+k*16,1.0+k*.62,'#8ad6ff',.48*a*(1-q*.73))
    }
    for(const r of creases){
      const f=(t-r.t)/(r.paw?2.54:2.99)
      impact(A,r.x,r.y,f,r.paw?100:121,.79)
      impact(A,r.x,r.y,(f-.055)*1.21,r.paw?74:81,.39)
    }
    for(const paw of [true,false]){
      const a=paw?pulse(t,19.385,19.53,20.175,20.29):pulse(t,5.84,6.03,7.23,7.46)
      if(!a)continue
      const x=trace(t,paw)[0],y=paw?442:450
      soft(c,x,y,26,6,'#73deff',a)
      soft(c,x,y,14,2,'#eeffff',a)
    }
    for(const r of inputs){
      const f=(performance.now()-r.t)/1900
      impact(A,r.x,r.y,f,85,.95);impact(A,r.x,r.y,(f-.09)*1.22,54,.44)
    }
  }
  c.restore()
}
function expose(secs,still=false){
  const S=fly(secs,still)
  renderBird(S)
  skyWorld(air,S,secs,!still)
  surface(water,S,!still)
  glimmer(flora,S,!still)
  if(!still)spray(flora,S)
}
const inputs=[]
function frame(){
  const {c,draw,grad,fill,ink,dot}=layer('.aq-frame')
  const border='M41 56C75 51 84 19 124 19H356C396 19 405 51 439 56C405 61 397 93 356 93H124C83 93 75 61 41 56Z'
  const top=grad([40,40],[440,56],'#65caff00','#60efff','#cbf8ff','#7aaeff','#96a1ff','#ebcfff','#c8a9ff','#839cff00')
  const base=grad([0,18],[0,94],'#4267aaed','#122e63f2','#0c1b4ef4','#132a60f5','#425da9de')
  const lineLight=grad([14,57],[466,57],'#9de2ff00','#a1f8ff','#d7faff81','#f5e9ff','#dfadff','#c6a9ff00')
  soft(c,110,56,112,54,'#14deff',.25)
  soft(c,362,56,118,54,'#7c62ff',.32)
  c.globalAlpha=1
  c.save();c.shadowColor='#03081f';c.shadowBlur=22;c.shadowOffsetY=8;fill(border,base);c.restore()
  c.save();c.clip(new Path2D(border))
  soft(c,109,66,119,63,'#38dfff',.43);soft(c,370,61,126,56,'#9179ff',.49)
  soft(c,240,96,175,38,'#4b7cec',.3)
  c.globalAlpha=.66
  fill('M26 50 Q213 66 457 40V7H31Z',grad([0,15],[0,57],'#90dfff40','#edffff02'))
  c.restore()
  c.save();c.shadowBlur=9;c.shadowColor='#7adaff';ink(border,top,1.9);c.restore()
  ink(border,lineLight,.74)
  for(const d of [-1,1]){
    c.save()
    if(d===1){c.translate(480,0);c.scale(-1,1)}
    const g=grad([15,55],[193,55],'#b6fdff00',d===1?'#e4b7ff':'#8deeff','#d5edffbe','#7ebdff00')
    ink('M12 61C66 65 84 15 136 15L191 15',g,.72)
    ink('M18 53C62 51 81 97 142 97H181',g,.85)
    ink('M26 55Q67 54 92 44Q68 59 33 61',g,.85)
    ink('M44 60L71 66L98 76Q66 68 44 60',g,.67)
    c.restore()
  }
  soft(c,72,48,36,13,'#6be8ff',.62);soft(c,415,62,43,17,'#e2a5ff',.44)
  soft(c,173,19,53,4,'#a9fdff',.65);soft(c,322,93,50,5,'#c7aeff',.65)
  twinkle({c},68,47,3.8,'#daffff',.94);twinkle({c},403,68,3.6,'#ffe9ff',.92)
}

const ui=host.querySelector('.asc-stage')
const world=host.querySelector('.asc-landscape')
const reduced=matchMedia('(prefers-reduced-motion: reduce)')
let time=0,last=null,handle=0,enabled=false
function tick(now){
  handle=0
  if(!enabled||document.hidden||!ui.getClientRects().length){last=null;return}
  if(reduced.matches){last=null;expose(time,true);return}
  if(last!==null)time+=min(.12,(now-last)/1000)
  last=now
  expose(time)
  handle=requestAnimationFrame(tick)
}
function update(value){
  enabled=value
  if(value&&!handle)handle=requestAnimationFrame(tick)
  if(!value){last=null;cancelAnimationFrame(handle);handle=0}
}
world.addEventListener('pointerdown',e=>{
  if(reduced.matches||!enabled)return
  const b=world.getBoundingClientRect(),x=480*(e.clientX-b.left)/b.width,y=810*(e.clientY-b.top)/b.height
  if(y>441&&y<557){
    if(inputs.length>5)inputs.shift()
    inputs.push({x,y,t:performance.now()})
  }
})
const refresh=()=>{last=null;update(true)}
reduced.addEventListener('change',refresh)
document.addEventListener('visibilitychange',refresh)
frame()
expose(0,reduced.matches)
update(true)
return () => {
  update(false)
  reduced.removeEventListener('change',refresh)
  document.removeEventListener('visibilitychange',refresh)
}
}

customElements.define("prism-lake",class extends HTMLElement {
  connectedCallback(){
    this.pending=requestAnimationFrame(()=>{
      if(this.isConnected && this.querySelector('.asc-creature')) this.stop=mountLake(this)
    })
  }
  disconnectedCallback(){
    cancelAnimationFrame(this.pending)
    this.stop?.()
  }
})
})()
