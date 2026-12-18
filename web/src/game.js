import { initCity,tickCity,applyCrash,damageRival,recordBrawl } from './city.js'
import { initRoad,tickRoad } from './road.js'

export const highway=g=>g.mode==='road'||g.mode==='daily'
export const daily=()=>Number(new Date().toISOString().slice(0,10).replaceAll('-',''))
const clamp=(x,a,b)=>Math.max(a,Math.min(x,b))
const approach=(x,y,d)=>x+clamp(y-x,-d,d)
export function create(config,mode,seed,settings,events){
  let state=seed>>>0
  const rng=()=>((state=Math.imul(1664525,state)+1013904223>>>0)/4294967296)
  const player={x:config.roads.xs[Math.floor(config.roads.xs.length/2)],z:config.roads.zs[1],yaw:0,speed:0,turn:0,hp:100,boost:0,drifting:false,
    vehicle:settings.vehicle,kind:'player',color:0xffcc00,slip:0}
  const g={mode,seed,config,player,cars:[player],roads:config.roads,blocks:config.blocks,items:[],rng,
    rivals:mode==='online'?0:settings.rivals,time:0,shift:1,remaining:180,total:0,cash:0,score:0,quota:0,input:{},_progressionBanked:false,...events}
  if(highway(g)){initRoad(g);g.countdown=3}
  else if(mode!=='menu')initCity(g)
  return g
}

export function nextShift(g){
  const {hp,armor,boost,radar}=g.player
  g.shift++
  g.cars=[g.player]
  g.items=[]
  g.rivals=Math.min(6,g.rivals+1)
  g._progressionBanked=false
  initCity(g)
  Object.assign(g.player,{hp,armor,boost,radar,turn:0,slip:0})
}

export function reset(g){
  const p=g.player
  if(highway(g))p.x=0
  else {
    const closest=(v,arr)=>arr.reduce((a,b)=>Math.abs(a-v)<Math.abs(b-v)?a:b)
    p.x=closest(p.x,g.roads.xs);p.z=closest(p.z,g.roads.zs)
  }
  p.turn=p.yaw=p.slip=p.speed=0
}

function collision(g,x,z,dt){
  const p=g.player
  p.cooldown=Math.max(0,(p.cooldown||0)-dt)
  for(const b of g.blocks){
    if(Math.abs(p.x-b.x)>b.w*.5+1.04||Math.abs(p.z-b.z)>b.d*.5+1.04)continue
    if(!p.cooldown && Math.abs(p.speed)>4){
      applyCrash(g,Math.abs(p.speed)/10)
      p.cooldown=.8
    }
    if(Math.abs(x-b.x)>b.w*.5+1.04)p.x=x
    else p.z=z
    p.speed*=-.24;p.slip=0
    break
  }
}

function fire(g,dt){
  const p=g.player
  p.reload=Math.max(0,(p.reload||0)-dt)
  if(!g.input.fire||p.reload||!p.weapon)return
  if(p.weapon.type==='emp_shunt'){
    const prog=g.config.progression||{}
    const radius=prog.EmpShuntRadius||8.5
    const dmg=prog.EmpShuntDamage||25
    const stun=prog.EmpShuntStunSeconds||1.5
    let hits=0
    for(const c of [...g.cars]){
      if(c===p||c.kind!=='rival')continue
      const dx=c.x-p.x,dz=c.z-p.z,d=Math.hypot(dx,dz)
      if(d>radius)continue
      hits++
      const nx=d>0.01?dx/d:1,nz=d>0.01?dz/d:0
      c.x+=nx*3.5;c.z+=nz*3.5;c.speed=0
      c.stunTimer=Math.max(c.stunTimer||0,stun)
      if(c.ai)c.ai.boarding=0
      damageRival(g,c,dmg,'player')
    }
    if(hits>0)recordBrawl(g)
    p.reload=.5
    if((p.weapon.ammo=(p.weapon.ammo??1)-1)<=0)p.weapon=null
    g.notice(hits?'EMP Shunt!':'EMP Shunt','fire')
    return
  }
  const targets=g.cars.filter(c=>c!==p && c.kind!=='remote').map(c=>{
    const x=c.x-p.x,z=c.z-p.z
    return {c,d:Math.hypot(x,z),ahead:x*Math.sin(p.yaw)+z*Math.cos(p.yaw)}
  }).filter(t=>t.d<42 && t.ahead>t.d*.87).sort((a,b)=>a.d-b.d)
  const hit=targets[0]?.c
  if(hit){
    hit.speed=0
    damageRival(g,hit,p.weapon.type==='rocket'?45:25,'player')
    recordBrawl(g)
  }
  p.reload=.5
  if((p.weapon.ammo=(p.weapon.ammo??1)-1)<=0)p.weapon=null
  g.notice(hit?'Rival hit':'Missed','fire')
}

export function tick(g,dt,forces){
  const p=g.player,i=g.input,k=g.config.kart,r=g.config.road,car=g.config.cars[p.vehicle],road=highway(g)
  if(g.countdown>0){
    const count=Math.ceil(g.countdown)
    if(road)g.countdown=Math.max(0,g.countdown-dt)
    else tickCity(g,dt)
    if(Math.ceil(g.countdown)!==count)g.notice(count===1?'GO!':'',count===1?'go':'countdown')
    return
  }
  const x=p.x,z=p.z
  const gas=road && i.gas>=0?1:i.gas
  const braking=gas*p.speed<0 && Math.abs(p.speed)>1
  const boost=i.boost && p.boost>0 && gas>0
  if(boost && !p.boosting)g.notice('Nitrous','boost')
  p.boosting=g.isBoosting=boost
  if(boost)p.boost=Math.max(0,p.boost-dt*r.BoostConsumePerSecond)
  const top=road?g.speedLimit||r.OpeningSpeed:car.MaxSpeed
  const accel=braking?k.BrakeForce:gas>0?car.Acceleration:k.ReverseAcceleration
  const limit=gas<0?k.MaxReverseSpeed:top*(boost?r.BoostSpeedFactor:1)
  p.speed+=dt*(forces.Drive(p.speed,gas,limit,accel*(boost?r.BoostAccelerationFactor:1),k.SpeedLimitApproachRange,braking)-p.speed*k.RollingDrag)
  if(road)p.speed=Math.max(7,p.speed)
  const drift=i.drift && Math.abs(i.steer)>k.DriftSteeringThreshold && p.speed>k.MinDriftSpeed
  if(!drift && p.drifting && p.charge>.14){
    p.speed+=p.charge*k.DriftExitAcceleration
    p.boost=Math.min(1,p.boost+p.charge*.32)
    g.notice('Drift boost','boost')
  }
  p.drifting=drift
  p.charge=drift?Math.min(1,(p.charge||0)+dt*car.DriftChargeMultiplier/k.DriftMaxChargeTime):0
  if(i.drift&&!drift&&!road)p.speed=approach(p.speed,0,dt*58)
  const target=forces.Yaw(i.steer,Math.abs(p.speed),k.MinSteeringSpeed,top,k.HighSpeedSteeringRetention,car.SteeringSpeed,drift?1:0,k.DriftSteeringBoost,p.speed<-.5)
  p.turn=approach(p.turn,target,(i.steer?k.SteeringResponse:k.SteeringRecentering)*dt)
  if(road)p.yaw=clamp(approach(p.yaw,p.turn*.16,dt*2.1),-.49,.49)
  else p.yaw+=p.turn*dt
  p.slip=clamp(p.slip+dt*(forces.Grip(p.slip,k.SideGrip,k.MaxLateralGripAcceleration,drift?k.DriftGripMultiplier:1)-p.turn*p.speed*(road?.06:.52)),-7,7)
  p.x+=dt*(Math.sin(p.yaw)*p.speed+Math.cos(p.yaw)*p.slip)
  p.z+=dt*(Math.cos(p.yaw)*p.speed-Math.sin(p.yaw)*p.slip)
  fire(g,dt)
  if(road)tickRoad(g,dt)
  else {collision(g,x,z,dt);tickCity(g,dt)}
}
