import { initCity,tickCity,applyCrash,damageRival,recordBrawl,addCityHeat } from './city.js'
import { initRoad,tickRoad } from './road.js'

export const highway=g=>g.mode==='road'||g.mode==='daily'
export const daily=()=>Number(new Date().toISOString().slice(0,10).replaceAll('-',''))
const clamp=(x,a,b)=>Math.max(a,Math.min(x,b))
const approach=(x,y,d)=>x+clamp(y-x,-d,d)
export function create(config,mode,seed,settings,events){
  let state=seed>>>0
  const rng=()=>((state=Math.imul(1664525,state)+1013904223>>>0)/4294967296)
  const masteryLevel=Math.max(1,settings.masteryLevel||1)
  const permits=Array.isArray(settings.permits)&&settings.permits.length?[...settings.permits]:['permit_downtown']
  const crafted=settings.crafted&&typeof settings.crafted==='object'?{...settings.crafted}:{}
  const startingWeapon=typeof settings.startingWeapon==='string'?settings.startingWeapon:''
  const player={x:config.roads.xs[Math.floor(config.roads.xs.length/2)],z:config.roads.zs[1],yaw:0,speed:0,turn:0,hp:100,boost:0,drifting:false,
    vehicle:settings.vehicle,kind:'player',color:0xffcc00,slip:0,
    skills:[],permits,crafted,startingWeapon,surgeStreak:0,fareCrashed:false,autoFlare:false,trunkFares:[],lastDropoffTime:-1e9,
    slipstreamTimer:0,slipstreamGrace:0,empSlowTimer:0,masteryLevel,_capSec:0,_nearMissCd:0}
  const g={mode,seed,config,player,cars:[player],roads:config.roads,blocks:config.blocks,items:[],rng,
    rivals:mode==='online'?0:settings.rivals,time:0,shift:1,remaining:180,total:0,cash:0,score:0,quota:0,input:{},_progressionBanked:false,...events}
  if(highway(g)){initRoad(g);g.countdown=3}
  else if(mode!=='menu'){
    initCity(g)
    if(masteryLevel>=4)g.player.boost=Math.min(1,g.player.boost+.35)
    if(startingWeapon && (crafted[startingWeapon]||0)>=1){
      const tier=crafted[startingWeapon]>=2?2:1
      const baseAmmo={oil_slick:tier>=2?6:4,emp_horn:tier>=2?4:3,side_flak:tier>=2?9:6,magnet_harpoon:tier>=2?4:3}[startingWeapon]||4
      g.player.weapon={type:startingWeapon,tier,ammo:baseAmmo,maxAmmo:baseAmmo}
    }
  }
  return g
}

export function nextShift(g){
  const {hp,armor,boost,radar,skills,permits,crafted,startingWeapon,surgeStreak,weapon,masteryLevel}=g.player
  g.shift++
  g.cars=[g.player]
  g.items=[]
  g.rivals=Math.min(6,g.rivals+1)
  g._progressionBanked=false
  initCity(g)
  const keptSkills=Array.isArray(skills)?[...skills]:[]
  const keptPermits=Array.isArray(permits)&&permits.length?[...permits]:['permit_downtown']
  Object.assign(g.player,{
    hp,armor,boost,radar,turn:0,slip:0,
    skills:keptSkills,permits:keptPermits,crafted:crafted?{...crafted}:{},startingWeapon:startingWeapon||'',
    surgeStreak:surgeStreak||0,fareCrashed:false,
    autoFlare:keptSkills.includes('auto_flare'),trunkFares:[],weapon:weapon?{...weapon}:null,
    slipstreamTimer:0,slipstreamGrace:0,empSlowTimer:0,masteryLevel:masteryLevel||1,_capSec:0,_nearMissCd:0
  })
  if(g._city){
    g._city.rerolls=0
    g._city.hasRadar=!!radar||keptSkills.includes('fare_radar')
    g._city.hasArmor=!!armor||keptSkills.includes('armor_plating')
  }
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
    const speed=Math.abs(p.speed)
    if(!p.cooldown && speed>4){
      const sev=speed/10
      const glance=(p.vehicle===1 && sev<1.3) || (p.slipstreamGrace||0)>0
      if(!glance)applyCrash(g,sev)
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
  const reloadDelay=p.skills?.includes('overclocked_ordnance')?.32:.5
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
    p.reload=reloadDelay
    if((p.weapon.ammo=(p.weapon.ammo??1)-1)<=0)p.weapon=null
    g.notice(hits?'EMP Shunt!':'EMP Shunt','fire')
    return
  }
  if(p.weapon.type==='oil_slick'){
    const mk2=(p.weapon.tier||1)>=2
    if(g._city){
      if(!Array.isArray(g._city.hazards))g._city.hazards=[]
      const h={kind:'oil_slick',x:p.x-Math.sin(p.yaw)*2.8,z:p.z-Math.cos(p.yaw)*2.8,radius:mk2?4.4:3.2,dmg:mk2?25:20,ttl:12,active:true,hit:new Set()}
      g._city.hazards.push(h)
      g.items.push(h)
    }
    p.reload=reloadDelay
    if((p.weapon.ammo=(p.weapon.ammo??1)-1)<=0)p.weapon=null
    g.notice('Oil Slick!','fire')
    return
  }
  if(p.weapon.type==='emp_horn'){
    const mk2=(p.weapon.tier||1)>=2
    const rad=mk2?14:11,dmg=mk2?35:30
    let hits=0
    for(const c of [...g.cars]){
      if(c===p||c.kind!=='rival')continue
      if(Math.hypot(c.x-p.x,c.z-p.z)>rad)continue
      hits++;c.stunTimer=Math.max(c.stunTimer||0,2.5)
      if(c.ai)c.ai.boarding=0
      damageRival(g,c,dmg,'player')
      if(mk2)p.boost=Math.min(1,(p.boost||0)+0.25)
    }
    p.reload=reloadDelay
    if((p.weapon.ammo=(p.weapon.ammo??1)-1)<=0)p.weapon=null
    g.notice(hits?'EMP Horn ('+hits+')!':'EMP Horn','fire')
    return
  }
  if(p.weapon.type==='side_flak'){
    const mk2=(p.weapon.tier||1)>=2,dmg=mk2?45:35
    const rx=Math.cos(p.yaw),rz=-Math.sin(p.yaw)
    let sideSign=-1,bestD=24
    for(const c of g.cars){
      if(c===p||c.kind!=='rival')continue
      const dx=c.x-p.x,dz=c.z-p.z,d=Math.hypot(dx,dz)
      if(d<bestD){bestD=d;sideSign=(dx*rx+dz*rz)>=0?1:-1}
    }
    const cx=rx*sideSign,cz=rz*sideSign,cosH=Math.cos(22.5*Math.PI/180)
    let hits=0
    for(const c of [...g.cars]){
      if(c===p||c.kind!=='rival')continue
      const dx=c.x-p.x,dz=c.z-p.z,d=Math.hypot(dx,dz)
      if(d>24||d<0.01)continue
      if((dx*cx+dz*cz)/d>=cosH){hits++;c.x+=cx*3;c.z+=cz*3;damageRival(g,c,dmg,'player')}
    }
    if(hits>0)recordBrawl(g)
    p.reload=reloadDelay
    if((p.weapon.ammo=(p.weapon.ammo??1)-1)<=0)p.weapon=null
    g.notice(hits?'Side Flak!':'Flak missed','fire')
    return
  }
  if(p.weapon.type==='magnet_harpoon'){
    const mk2=(p.weapon.tier||1)>=2,dmg=mk2?35:25
    const fx=Math.sin(p.yaw),fz=Math.cos(p.yaw),cosH=Math.cos(14*Math.PI/180)
    let best=null,bestD=32
    for(const c of g.cars){
      if(c===p||c.kind!=='rival')continue
      const dx=c.x-p.x,dz=c.z-p.z,d=Math.hypot(dx,dz)
      if(d<=bestD&&d>0.01&&(dx*fx+dz*fz)/d>=cosH){bestD=d;best=c}
    }
    if(best){
      best.stunTimer=Math.max(best.stunTimer||0,1.0)
      const bounty=mk2?110:75
      g.score=(g.score||0)+bounty;g.cash=g.score;g.total=(g.total||0)+bounty
      if(g._city)g._city.extraBonusScrap=(g._city.extraBonusScrap||0)+15
      damageRival(g,best,dmg,'player')
      g.notice('Harpoon +$'+bounty,'cash')
    }else g.notice('Harpoon missed','fire')
    p.reload=reloadDelay
    if((p.weapon.ammo=(p.weapon.ammo??1)-1)<=0)p.weapon=null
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
  if(!highway(g))addCityHeat(g,25)
  p.reload=reloadDelay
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
  p.slipstreamTimer=Math.max(0,(p.slipstreamTimer||0)-dt)
  p.slipstreamGrace=Math.max(0,(p.slipstreamGrace||0)-dt)
  p.empSlowTimer=Math.max(0,(p.empSlowTimer||0)-dt)
  p._nearMissCd=Math.max(0,(p._nearMissCd||0)-dt)
  if(!road && p.vehicle===3 && p._nearMissCd<=0 && Math.abs(p.speed)>=14){
    for(const c of g.cars){
      if(c===p)continue
      const d=Math.hypot(c.x-p.x,c.z-p.z)
      if(d>=1.6 && d<=2.4){
        p._nearMissCd=1
        p.slipstreamTimer=2
        p.slipstreamGrace=.75
        g.notice('Slipstream +18%','boost')
        break
      }
    }
  }
  const x=p.x,z=p.z
  const gas=road && i.gas>=0?1:i.gas
  const braking=gas*p.speed<0 && Math.abs(p.speed)>1
  const boost=i.boost && p.boost>0 && gas>0
  if(boost && !p.boosting)g.notice('Nitrous','boost')
  p.boosting=g.isBoosting=boost
  if(boost)p.boost=Math.max(0,p.boost-dt*r.BoostConsumePerSecond)
  const empSpeed=p.empSlowTimer>0?.65:1
  const empAccel=p.empSlowTimer>0?.70:1
  const top=(road?g.speedLimit||r.OpeningSpeed:car.MaxSpeed)*(p.slipstreamTimer>0?1.18:1)*empSpeed
  const accel=(braking?k.BrakeForce:gas>0?car.Acceleration:k.ReverseAcceleration)*empAccel
  const limit=gas<0?k.MaxReverseSpeed:top*(boost?r.BoostSpeedFactor:1)
  p.speed+=dt*(forces.Drive(p.speed,gas,limit,accel*(boost?r.BoostAccelerationFactor:1),k.SpeedLimitApproachRange,braking)-p.speed*k.RollingDrag)
  if(road)p.speed=Math.max(7,p.speed)
  const drift=i.drift && Math.abs(i.steer)>k.DriftSteeringThreshold && p.speed>k.MinDriftSpeed
  if(!drift && p.drifting && p.charge>.14){
    const harborDrift=(!road && Array.isArray(p.permits) && p.permits.includes('permit_harbor'))?1.15:1
    const exitScale=(p.vehicle===2?1.2:1)*harborDrift
    p.speed+=p.charge*k.DriftExitAcceleration*exitScale
    p.boost=Math.min(1,p.boost+p.charge*.32+(p.vehicle===2?.25:0))
    g.notice('Drift boost','boost')
  }
  p.drifting=drift
  if(!road && drift && p.skills?.includes('drift_capacitor')){
    p._capSec=(p._capSec||0)+dt
    if(p._capSec>=4){
      p._capSec-=4
      p.boost=Math.min(1,p.boost+.35)
      g.notice('Capacitor +Boost','boost')
    }
  }else if(!drift)p._capSec=0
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
