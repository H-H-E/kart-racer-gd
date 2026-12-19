const clamp=(x,a,b)=>Math.max(a,Math.min(b,x))
const models=['fastback','estate','courier']
const colors=[0xd94868,0xf69339,0x1ac9c6,0xf7cb53,0x836ee8,0x6ba6ff]
const obstacles=['wreck','barricade','cargo']

function populate(g){
  const r=g.config.road,s=g.road
  const lane=()=>r.LaneWidth*(Math.floor(g.rng()*r.LaneCount)-(r.LaneCount-1)/2)
  while(s.next<Math.floor(g.player.z/r.ChunkLength)+r.ActiveChunksAhead){
    const index=s.next++,base=index*r.ChunkLength
    const difficulty=Math.min(1,index/r.EscalationChunks)
    const count=Math.round(r.StartingTrafficPerChunk+difficulty*(r.MaxTrafficPerChunk-r.StartingTrafficPerChunk))
    for(let i=0;i<count;i++){
      const z=base+(i+.5)*r.ChunkLength/count
      const obstacle=index>2 && g.rng()<.17
      const model=obstacle?obstacles[Math.floor(g.rng()*3)]:models[Math.floor(g.rng()*3)]
      if(z<r.StartZ+22)continue
      g.cars.push({kind:'traffic',model,x:lane(),z,yaw:0,speed:obstacle?0:7+g.rng()*10,hp:35,
        color:colors[Math.floor(g.rng()*colors.length)]})
    }
    const kind=index%5===4?'repair':index%3===1?'cash':'boost'
    g.items.push({kind,x:lane(),z:base+r.ChunkLength*.76,active:true})
  }
}
const SECTOR_NAMES = ['DOWNTOWN EXPRESSWAY', 'WATERFRONT CAUSEWAY', 'INDUSTRIAL VIADUCT', 'LOCKDOWN TUNNEL'];
const sectorForDistance = (d) => Math.floor(Math.max(0, d) / 1000) % 4;

export function initRoad(g){
  const r=g.config.road
  const startBoost=g.player.masteryLevel>=4?Math.min(1,.35+.35):.35
  Object.assign(g.player,{x:0,z:r.StartZ,hp:r.VehicleHealth,speed:r.OpeningSpeed,boost:startBoost,slipstreamTimer:0,slipstreamGrace:0})
  g.road={next:0,immune:0,chain:0,draft:0,drift:0,bonusScrap:0,bonusXp:0,neonCells:0,tech:0,lastTechMilestone:0,splits:[]}
  g.distance=0;g.multiplier=1;g.speedLimit=r.OpeningSpeed;g.takedowns=0;g.nearMisses=0;g.sector=0
  populate(g)
}
export function tickRoad(g,dt){
  const r=g.config.road,s=g.road,p=g.player
  g.time+=dt
  g.distance=Math.max(g.distance,p.z-r.StartZ)
  if(Array.isArray(s.splits)){
    const splitIdx=Math.min(80,Math.floor(g.distance/250))
    while(s.splits.length<splitIdx)s.splits.push(Number(g.time.toFixed(2)))
  }
  const nextSector=sectorForDistance(g.distance)
  if(nextSector!==g.sector){
    g.sector=nextSector
    if(nextSector===1)s.neonCells=(s.neonCells||0)+20
    g.notice(`SECTOR: ${SECTOR_NAMES[nextSector].toUpperCase()}`,'near')
  }
  const techMilestone=Math.floor(g.distance/2000)
  if(techMilestone>(s.lastTechMilestone||0)){
    s.tech=(s.tech||0)+(techMilestone-(s.lastTechMilestone||0))*25
    s.lastTechMilestone=techMilestone
  }
  const sectorScoreMult=1+g.sector*.1
  const sectorBoostMult=1+g.sector*.08
  const difficulty=Math.min(1,g.distance/(r.ChunkLength*r.EscalationChunks))
  g.speedLimit=r.OpeningSpeed+difficulty*(r.MaxSpeed-r.OpeningSpeed)
  g.score+=dt*p.speed*g.multiplier*sectorScoreMult
  s.immune-=dt;s.chain-=dt
  if(s.chain<0)g.multiplier=Math.max(1,g.multiplier-r.ChainDecayPerSecond*dt)
  function award(label,value,boost){
    p.boost=Math.min(1,p.boost+boost*sectorBoostMult)
    g.score+=value*g.multiplier*sectorScoreMult
    g.multiplier=Math.min(r.MaxMultiplier,Math.floor(g.multiplier)+1)
    s.chain=r.ChainWindowSeconds;g.notice(label,'near')
  }
  const edge=r.LaneWidth*r.LaneCount*.5
  if(Math.abs(p.x)>edge){
    p.speed=Math.max(7,p.speed*(1-dt*r.OffroadSlowFactor*3))
    p.hp-=dt*r.OffroadDamagePerSecond
    p.x=clamp(p.x,-edge-1,edge+1)
  }
  p.boost=Math.min(1,p.boost+dt*r.BoostRechargePerSecond)
  s.drift=p.drifting?s.drift+dt:0
  if(s.drift>=1){award('Drift',18,r.BoostAwardDrift);s.drift=0}
  const wanted=r.StartingRivals+Math.round((r.MaxRivals-r.StartingRivals)*difficulty)
  let rivals=g.cars.filter(c=>c.kind==='rival').length
  while(rivals<wanted){
    g.cars.push({kind:'rival',model:'pursuit',speed:p.speed+3,x:r.LaneWidth*(rivals%2?1:-1),z:p.z-18-rivals*10,hp:100,yaw:0})
    rivals++
  }
  let draft=false
  for(const c of g.cars){
    if(c===p)continue
    const rival=c.kind==='rival'
    if(rival){
      const gap=p.z-c.z
      c.speed=clamp(p.speed+gap*.23+1,10,g.speedLimit+6)
      c.x+=clamp(p.x+Math.sin(g.time*1.4)*2.5-c.x,-1,1)*dt*(2+difficulty*3)
    }
    c.z+=c.speed*dt
    const dx=Math.abs(c.x-p.x),dz=c.z-p.z
    if(dx<1.6 && dz>3 && dz<10 && c.speed>0 && p.speed>14)draft=true
    if(Math.abs(dz)<2.6 && dx<1.53 && s.immune<=0){
      if(rival && (p.boosting||p.drifting)){
        award('Takedown',120,r.BoostAwardTakedown);g.takedowns=(g.takedowns||0)+1;c.z=p.z-44;c.x=-p.x
        s.bonusScrap=(s.bonusScrap||0)+Math.round(5*g.sector)
        s.bonusXp=(s.bonusXp||0)+10*g.sector
      }else if((p.vehicle===1 && dx>1.25) || (p.slipstreamGrace||0)>0){
        c.z=p.z-12
      }else{
        p.hp-=dx>1.25?r.ImpactDamageGlance:c.speed<1?r.ImpactDamageCrash:r.ImpactDamageBump
        p.speed*=.62;g.multiplier=1
        s.immune=r.InvulnerabilitySeconds
        g.notice('Impact','crash')
        c.z=p.z-12
      }
      c.passed=true
    }else if(!c.passed && dz<0){
      if(dx>1.53 && dx<2.85 && p.speed>14){
        award('Near miss',45,r.BoostAwardNearMiss);g.nearMisses=(g.nearMisses||0)+1
        if(p.vehicle===3){p.slipstreamTimer=2;p.slipstreamGrace=.75;g.notice('Slipstream +18%','boost')}
      }
      c.passed=true
    }
  }
  s.draft=draft?s.draft+dt:0
  if(s.draft>=.9){award('Draft',18,r.BoostAwardDraft);s.draft=0}
  for(const o of g.items)if(o.active&&Math.abs(p.x-o.x)<1.48&&Math.abs(p.z-o.z)<1.8){
    o.active=false
    if(o.kind==='repair')p.hp=Math.min(100,p.hp+30)
    if(o.kind==='boost')s.neonCells=(s.neonCells||0)+6
    award(o.kind.toUpperCase(),o.kind==='cash'?175:30,o.kind==='boost'?.45:0)
  }
  if(p.z>=(s.next-r.ActiveChunksAhead+1)*r.ChunkLength){
    g.cars=g.cars.filter(c=>c.kind!=='traffic'||c.z>p.z-22)
    g.items=g.items.filter(o=>o.z>p.z-22)
    populate(g)
  }
  if(p.hp<=0){p.hp=0;g.end('wrecked')}
}
