import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync,statSync} from 'node:fs'
import {create, nextShift, tick} from '../src/game.js'
import {tickCity, damageRival, recordBrawl, tryConsumeAutoFlare, classifyDistrict, districtBonusRate, pickRivalArchetype, addCityHeat, spawnMetroInterceptor} from '../src/city.js'
import {tickRoad} from '../src/road.js'

const config=JSON.parse(readFileSync('dist/game/config.json'))
const {forces}=await import('../dist/core/main.js')
config.fare=forces.Fare
test('native payout and driving functions run through the shipped WASM',()=>{
  assert.equal(forces.Fare(2,2,50,50,true,false),830)
  assert.equal(forces.Fare(0,2,5,0,false,true),120)
  assert.equal(forces.Drive(30,1,30,21,5,false),0)
  assert.equal(forces.Grip(5,11,32,1),-32)
})
const make=(mode,rivals=0)=>create(config,mode,20261214,{vehicle:0,rivals},{notice(){},end(){},pit(){}})
const step=(g,n)=>{for(let i=0;i<n;i++)tickCity(g,1/60)}
test('roster, assets and generated layout are present',()=>{
  assert.equal(config.cars.length,6)
  for(const id of [...config.cars.keys(),'map']){
    const b=readFileSync('dist/game/'+id+'.glb')
    assert.equal(b.toString('ascii',0,4),'glTF')
    assert.ok(b.length<2500000)
  }
  assert.ok(statSync('dist/core/_framework/TaxiCore.wasm').size>0)
  assert.equal(config.groups.filter(g=>g.name.startsWith('fleet-')).length,7)
  assert.equal(config.roads.xs.length,config.track.CityColumns+1)
  assert.ok(config.blocks.length>50)
})
test('passenger boards, delivers, earns money, clears quota, advances and fails next shift',()=>{
  const g=make('city')
  let pit=false,end=false
  g.pit=()=>pit=true;g.end=()=>end=true
  step(g,185)
  for(let i=0;g.cash<g.quota&&i<15;i++){
    assert.equal(g.target.label,'PICKUP')
    const before=g.cash
    Object.assign(g.player,{x:g.target.x,z:g.target.z})
    step(g,165)
    assert.ok(g.fare?.active)
    assert.equal(g.target.label,'DROP OFF')
    Object.assign(g.player,{x:g.target.x,z:g.target.z})
    step(g,35)
    assert.ok(g.cash>before)
    assert.ok(!g.fare?.active)
  }
  step(g,11000)
  assert.ok(pit&&!end)
  nextShift(g)
  assert.equal(g.quota,config.taxi.WinningCashTarget+config.taxi.EndlessQuotaStep)
  step(g,11200)
  assert.ok(end)
})
test('six rivals can drive an entire shift',()=>{
  const g=make('city',6)
  step(g,11200)
  assert.equal(g.cars.length,7)
  assert.ok(g.cars.every(c=>Number.isFinite(c.x+c.z)))
  assert.ok(g.cars.some(c=>c.kind==='rival' && c.score>0))
})
test('daily layout repeatability and bounded highway stream',()=>{
  const g=make('daily')
  assert.deepEqual(g.cars,make('daily').cars)
  for(let i=0;i<18000;i++){
    g.player.hp=100
    g.player.z+=.56
    tickRoad(g,1/60)
    assert.ok(g.cars.length<75 && g.items.length<16)
  }
  assert.ok(g.distance>10000 && g.score>0)
  assert.equal(g.cars.filter(c=>c.kind==='rival').length,config.road.MaxRivals)
  let ended=false
  g.end=()=>ended=true
  g.player.hp=0;tickRoad(g,1/60)
  assert.ok(ended)
})
test('stage 01 WASM progression and FareV2 formulas run cleanly',()=>{
  assert.equal(forces.FareV2(0,2,5,0,false,true,5,1.0),320)
  assert.equal(forces.FareV2(0,2,5,0,false,true,8,1.0),320)
  assert.equal(forces.FareV2(1,2,0,0,false,false,0,1.25),413)
  assert.equal(forces.XpForRank(1),250)
  assert.equal(forces.XpForRank(2),425)
  assert.equal(forces.RankFromXp(0),1)
  assert.equal(forces.RankFromXp(249),1)
  assert.equal(forces.RankFromXp(250),2)
  assert.equal(forces.RankFromXp(675),3)
  assert.equal(forces.XpIntoRank(250),0)
  assert.equal(forces.ComputeEndlessXp(300,2,5),150)
  assert.equal(forces.ComputeEndlessScrap(400,2),40)
  assert.equal(forces.ComputeCityXp(1,1,1,1,1,1,1,2),495)
  assert.equal(forces.ComputeCityScrap(1,1,1,2),75)
})
test('stage 01 city emp shunt, rival wreck bounty, rescued fare, and brawl bonus',()=>{
  const s1Config={...config,fare:forces.FareV2}
  const g=create(s1Config,'city',20261214,{vehicle:0,rivals:2},{notice(){},end(){},pit(){}})
  const emps=g.items.filter(it=>it.kind==='emp_shunt'&&it.active)
  assert.equal(emps.length,4)
  g._city.phase='active';g._city.countdown=0;g.countdown=0
  g.player.x=emps[0].x;g.player.z=emps[0].z
  tickCity(g,1/60)
  assert.equal(g.player.weapon?.type,'emp_shunt')
  const rival=g.cars.find(c=>c.kind==='rival')
  assert.ok(rival)
  rival.x=g.player.x+4;rival.z=g.player.z
  rival.ai.fare={distance:'near',wealth:'low',archetype:'vip',maxDamage:25,groupSize:1,loadTime:2}
  g.input={gas:0,steer:0,drift:false,boost:false,fire:true}
  tick(g,1/60,forces)
  assert.ok(rival.hp<=75)
  assert.ok(rival.stunTimer>0)
  assert.equal(g.player.weapon,null)
  damageRival(g,rival,999,'player')
  assert.equal(g._city.rivalsWrecked,1)
  const bounty=g.items.find(it=>it.kind==='bounty'&&it.active)
  const rescued=g.items.find(it=>it.kind==='pickup_marker'&&it.rescued)
  assert.ok(bounty)
  assert.ok(rescued)
  assert.notEqual(rescued.wealth,'low')
  g.player.x=bounty.x;g.player.z=bounty.z
  tickCity(g,1/60)
  assert.ok(g.score>=125)
  assert.ok(g.player.boost>=0.35)
  assert.equal(g._city.bountiesCollected,1)
  g._city.activeFare={distance:'near',groupSize:1,archetype:'thrill',wealth:'low',maxDamage:70,rescued:false}
  g._city.brawlEvents=0
  tickCity(g,1/60)
  const beforeBrawl=g.fare.payoutPreview
  recordBrawl(g)
  tickCity(g,1/60)
  assert.equal(g.fare.payoutPreview,beforeBrawl+40)
})
test('stage 01 road initializes takedown and near-miss counters',()=>{
  const rg=make('road')
  assert.equal(rg.takedowns,0)
  assert.equal(rg.nearMisses,0)
})
test('stage 02 WASM skill drafts, cab mastery, unlock rules, and FareV3 work accurately',()=>{
  assert.ok(Array.isArray(config.skills) && config.skills.length===12)
  assert.ok(Array.isArray(config.cabPerks) && config.cabPerks.length===6)
  const shift1A=JSON.parse(forces.RollPitSkillsJson(1337,1,0,1,''))
  const shift1B=JSON.parse(forces.RollPitSkillsJson(1337,1,0,1,''))
  assert.deepEqual(shift1A,shift1B)
  assert.equal(shift1A[0],'armor_plating')
  const shift1Reroll=JSON.parse(forces.RollPitSkillsJson(1337,1,1,5,''))
  assert.equal(shift1Reroll.length,3)
  assert.notDeepEqual(shift1A,shift1Reroll)
  assert.equal(forces.ComputeCabMasteryLevel(0),1)
  assert.equal(forces.ComputeCabMasteryLevel(300),2)
  assert.equal(forces.ComputeCabMasteryLevel(900),3)
  assert.equal(forces.ComputeCabMasteryLevel(2000),4)
  assert.equal(forces.ComputeCabMasteryLevel(4000),5)
  assert.equal(forces.CabMasteryXpForLevel(4),2000)
  assert.equal(forces.SurgeMultiplier(0),1)
  assert.equal(forces.SurgeMultiplier(3),2)
  assert.equal(forces.RepairCostWithPerks(20,2,120,50,0,false),120)
  assert.equal(forces.RepairCostWithPerks(20,2,120,50,5,false),60)
  assert.equal(forces.RepairCostWithPerks(20,2,120,50,5,true),30)
  assert.equal(forces.CheckVehicleUnlock(1,0,0,2),true)
  assert.equal(forces.CheckVehicleUnlock(4,0,0,7),true)
  assert.equal(forces.CheckVehicleUnlock(4,8500,0,1),true)
  assert.equal(forces.CheckVehicleUnlock(4,0,0,6),false)
  assert.ok(forces.FareV3(1,1,20,0,false,true,0,1,2.0,2.5,1,0)>forces.FareV2(1,1,20,0,false,true,0,1))
})
test('stage 02 nextShift persistence, surge meter, double_fare_rig, bounty_scanner, auto_flare, overclocked, and crown vic repair work in city and road',()=>{
  const s2Config={...config,fare:forces.FareV3,fareV3:forces.FareV3}
  const g=create(s2Config,'city',20261214,{vehicle:5,rivals:2,masteryLevel:4},{notice(){},end(){},pit(){}})
  assert.ok(g.player.boost>=0.35)
  g._city.phase='active';g._city.countdown=0;g.countdown=0
  g.player.skills=['surge_meter','double_fare_rig','bounty_scanner','auto_flare','overclocked_ordnance']
  g.player.autoFlare=true
  g.player.hp=50
  tickCity(g,1/60)
  assert.equal(g.repairShop.cost,60)
  assert.equal(tryConsumeAutoFlare(g),true)
  assert.equal(tryConsumeAutoFlare(g),false)

  // Overclocked weapon ammo + 0.32s reload + Bounty Scanner 1.5x bounty
  const wp=g.items.find(it=>it.kind==='weapon'&&it.active)
  assert.ok(wp)
  g.player.x=wp.x;g.player.z=wp.z
  tickCity(g,1/60)
  assert.equal(g.player.weapon.ammo,9)
  const rival=g.cars.find(c=>c.kind==='rival')
  assert.ok(rival)
  damageRival(g,rival,999,'player')
  const bounty=g.items.find(it=>it.kind==='bounty'&&it.active)
  assert.ok(bounty)
  const scoreBeforeBounty=g.score
  g.player.x=bounty.x;g.player.z=bounty.z
  tickCity(g,1/60)
  assert.equal(g.score-scoreBeforeBounty,188)
  assert.ok(g._city.scannerBonusScrap>=13)

  // Double-Stack Trunk queues 2nd fare and promotes immediately upon drop-off
  const pk1=g._city.pickups.find(pk=>pk.active)
  const pk2=g._city.pickups.find(pk=>pk.active&&pk!==pk1)
  assert.ok(pk1&&pk2)
  Object.assign(g.player,{x:pk1.pos.x,z:pk1.pos.z,speed:0})
  step(g,200)
  assert.ok(g.fare?.active)
  Object.assign(g.player,{x:pk2.pos.x,z:pk2.pos.z,speed:0})
  step(g,200)
  assert.equal(g.player.trunkFares.length,1)
  Object.assign(g.player,{x:g.target.x,z:g.target.z,speed:0})
  step(g,40)
  assert.equal(g.player.surgeStreak,1)
  assert.equal(g.player.trunkFares.length,0)
  assert.ok(g.fare?.active)

  // nextShift preserves skills/surge/masteryLevel & re-arms autoFlare
  nextShift(g)
  assert.deepEqual(g.player.skills,['surge_meter','double_fare_rig','bounty_scanner','auto_flare','overclocked_ordnance'])
  assert.equal(g.player.surgeStreak,1)
  assert.equal(g.player.autoFlare,true)
  assert.equal(g.player.trunkFares.length,0)
  assert.equal(g.player.masteryLevel,4)

  const rg=create(s2Config,'road',20261214,{vehicle:3,rivals:0,masteryLevel:4},{notice(){},end(){},pit(){}})
  assert.ok(rg.player.boost>=0.35)
})

test('stage 03 districts, permits, rival archetypes, heat, interceptor, and highway sectors',()=>{
  assert.equal(classifyDistrict(0,0,180,180),0)
  assert.equal(classifyDistrict(-100,0,180,180),1)
  assert.equal(classifyDistrict(100,50,180,180),2)
  assert.equal(classifyDistrict(160,0,180,180),3)
  assert.equal(districtBonusRate(0),1.0)
  assert.equal(districtBonusRate(1),1.2)
  assert.equal(districtBonusRate(2),1.25)
  assert.equal(districtBonusRate(3),1.35)
  assert.equal(pickRivalArchetype(1,0,1),0)
  assert.ok(pickRivalArchetype(2,2,1)>=1)

  const g=create(config,'city',20261219,{vehicle:0,rivals:2,permits:['permit_downtown','permit_harbor','permit_docks']},{notice(){},end(){},pit(){}})
  step(g,200)
  g.shift=2
  addCityHeat(g,100)
  assert.equal(g.heat,100)
  const interceptor=g.cars.find(c=>c.isInterceptor) || spawnMetroInterceptor(g)
  assert.ok(interceptor)
  damageRival(g,interceptor,999,'player')
  assert.equal(g.heat,0)
  assert.equal(g._city.interceptorsWrecked,1)

  const rg=create(config,'road',20261219,{vehicle:0,rivals:0},{notice(){},end(){},pit(){}})
  rg.countdown=0
  rg.player.z=config.road.StartZ+1100
  tickRoad(rg,1/60)
  assert.equal(rg.sector,1)
})



