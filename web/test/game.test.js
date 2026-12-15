import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync,statSync} from 'node:fs'
import {create, nextShift} from '../src/game.js'
import {tickCity} from '../src/city.js'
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
