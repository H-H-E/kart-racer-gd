import {makeView} from './view.js'
import {create,tick,highway,daily,reset,nextShift} from './game.js'
import {AudioBus} from './audio.js'
import {Input} from './input.js'
import {Room} from './network.js'

const $=s=>document.querySelector(s)
const panel=$('#panel'),main=$('main'),hud=$('#hud'),map=$('#map'),ctx=map.getContext('2d')
const audio=new AudioBus(),input=new Input(action)
const store='pain.taxi.v1'
function migrateRecords(r){
  const rec=r&&typeof r==='object'?r:{}
  return {
    cash:Math.max(0,rec.cash||0),
    shift:Math.max(1,rec.shift||1),
    distance:Math.max(0,rec.distance||0),
    seeds:rec.seeds&&typeof rec.seeds==='object'?rec.seeds:{},
    fares:Math.max(0,rec.fares||0),
    schemaVersion:2,
    xp:Math.max(0,rec.xp||0),
    rank:Math.max(1,rec.rank||1),
    scrap:Math.max(0,rec.scrap||0),
    rivalsWrecked:Math.max(0,rec.rivalsWrecked||0),
    endlessTakedowns:Math.max(0,rec.endlessTakedowns||0),
  }
}
function xpForRank(rank){
  if(forces?.XpForRank)return forces.XpForRank(rank)
  const r=Math.max(1,rank),d=r-1
  return 250+d*150+d*d*25
}
function rankFromXp(totalXp){
  if(forces?.RankFromXp)return forces.RankFromXp(totalXp)
  let rem=Math.max(0,totalXp),rank=1
  while(true){const need=xpForRank(rank);if(rem<need)return rank;rem-=need;rank++}
}
function xpIntoRank(totalXp){
  let rem=Math.max(0,totalXp),rank=1
  while(true){
    const need=xpForRank(rank)
    if(rem<need)return {rank,into:forces?.XpIntoRank?forces.XpIntoRank(totalXp):rem,need}
    rem-=need;rank++
  }
}
const saved=(()=>{try{return JSON.parse(localStorage.getItem(store)||'{}')}catch{return {}}})()
const settings={vehicle:0,paint:'',sign:true,rivals:2,pixel:innerWidth>1200?2:1,camera:false,reduced:false,volume:.55,music:.48,effects:.8,muted:false,
  ...saved,records:migrateRecords(saved?.records)}
const records=settings.records
records.rank=rankFromXp(records.xp)
function bankProgression(shiftCleared){
  if(!g||g.mode==='menu'||g._progressionBanked)return g?._lastProgression||null
  g._progressionBanked=true
  const oldRank=rankFromXp(records.xp)
  let earnedXp=0,earnedScrap=0
  if(highway(g)){
    const dist=Math.floor(g.distance||0),td=g.takedowns||0,nm=g.nearMisses||0
    earnedXp=forces?.ComputeEndlessXp?forces.ComputeEndlessXp(dist,td,nm):Math.floor(dist/15)+td*45+Math.min(80,nm)*8
    earnedScrap=forces?.ComputeEndlessScrap?forces.ComputeEndlessScrap(dist,td):Math.floor(dist/40)+td*15
    records.endlessTakedowns+=td
  }else if(g._city){
    const s=g._city
    const cs=shiftCleared?g.shift:1,ce=shiftCleared?g.shift:0
    let shiftXp=0,shiftScrap=0
    for(let sh=Math.max(1,cs);sh<=ce;sh++){shiftXp+=150*sh;shiftScrap+=30*sh}
    earnedXp=forces?.ComputeCityXp
      ?forces.ComputeCityXp(s.nearFares||0,s.modFares||0,s.farFares||0,s.cleanVips||0,cs,ce,s.bountiesCollected||0,s.cratesBroken||0)
      :((s.nearFares||0)*40+(s.modFares||0)*75+(s.farFares||0)*120+(s.cleanVips||0)*30+shiftXp+(s.bountiesCollected||0)*60+(s.cratesBroken||0)*10)
    earnedScrap=forces?.ComputeCityScrap
      ?forces.ComputeCityScrap(cs,ce,s.bountiesCollected||0,s.cratesBroken||0)
      :(shiftScrap+(s.bountiesCollected||0)*25+(s.cratesBroken||0)*10)
    records.rivalsWrecked+=s.rivalsWrecked||0
  }
  records.xp+=earnedXp
  records.scrap+=earnedScrap
  const newRank=rankFromXp(records.xp)
  records.rank=newRank
  save()
  return g._lastProgression={earnedXp,earnedScrap,oldRank,newRank,rankedUp:newRank>oldRank}
}
function save(){
  localStorage.setItem(store,JSON.stringify(settings))
  audio.station=settings.station
  audio.volume(settings.muted?0:settings.volume,settings.music,settings.effects)
}
let g,screen='loading',config,view,forces,room,flash='',until=0,balance=0
const unlocked=i=>{
  const req=config.cars[i].unlock
  return records.cash>=req.RequiredCash && records.distance>=req.RequiredEndlessDistance
}
function notice(text,key){
  if(text){flash=text;until=performance.now()+1300}
  if(key==='fare_complete')records.fares++
  if(key)audio.play(({fare_complete:'cash',pickup_enter:'pickup',boarding_complete:'pickup',pickup_item:'pickup',repair_done:'repair',crate_break:'cash'})[key]||key)
}
function setScreen(name){
  screen=name
  main.hidden=name==='play'
  hud.hidden=!main.hidden
  main.className=name==='home'||name==='garage'?'':'detail'
  input.clear()
  input.show(main.hidden)
  panel.innerHTML=''
  main.scrollTop=0
}
function button(label,onClick,primary=false,parent=panel,disabled=false){
  const b=document.createElement('button')
  b.textContent=label
  b.className=primary?'primary':''
  b.disabled=disabled
  b.onclick=()=>{audio.unlock();audio.play('click');onClick()}
  parent.append(b)
  return b
}
function row(){const el=document.createElement('div');el.className='row';panel.append(el);return el}
function info(text){const el=document.createElement('p');el.textContent=text;panel.append(el);return el}
const back=()=>button('Back',home)
function home(){
  room?.close();room=null
  g=create(config,'menu',0,settings,{notice})
  g.player.z=config.roads.zs[0]
  setScreen('home')
  panel.innerHTML='<h1>PAIN<br><em>TAXI</em></h1><div class="checker"></div><small>'+config.cars[settings.vehicle].Name+'  /  '+settings.rivals+' RIVALS</small>'
  const xpInfo=xpIntoRank(records.xp)
  info('RANK '+records.rank+'  ·  '+xpInfo.into+'/'+xpInfo.need+' XP  ·  '+records.scrap+' SCRAP')
  button('Downtown Shift  →',()=>start('city'),true)
  const modes=row()
  button('Endless Road',()=>start('road'),false,modes)
  button('Daily Road',()=>start('daily',daily()),false,modes)
  const links=row()
  button('Garage',()=>garage(settings.vehicle),false,links)
  button('Online',online,false,links)
  const more=row()
  button('Records',stats,false,more)
  button('Settings',options,false,more)
  info('WASD / Arrows  ·  Space drift  ·  Shift boost')
}
function garage(i){
  g.player.vehicle=i
  view.loadCar(i)
  setScreen('garage')
  const car=config.cars[i]
  panel.innerHTML='<small>GARAGE  /  0'+(i+1)+' OF 0'+config.cars.length+'</small><h2>'+car.Name+'</h2>'
  info(car.Subtitle+' · '+Math.round(car.MaxSpeed*3.6)+' KM/H')
  const r=row(),n=config.cars.length
  button('← Previous',()=>garage((i+n-1)%n),false,r)
  button('Next →',()=>garage((i+1)%n),false,r)
  if(i===5){
    const colors=row()
    for(const c of ['','midnight','ivory'])button(c||'yellow',()=>{settings.paint=c;save();garage(i)},c===settings.paint,colors)
    option('Roof sign','sign')
  }
  button(unlocked(i)?'Select cab':car.unlock.Description,()=>{settings.vehicle=i;save();home()},true,panel,!unlocked(i))
  back()
}
function stats(){
  setScreen('records')
  const xpInfo=xpIntoRank(records.xp)
  panel.innerHTML='<small>DISPATCH LOG</small><h2>Records</h2>'
  info('Dispatch Rank    '+records.rank)
  info('Dispatch XP    '+records.xp+' ('+xpInfo.into+'/'+xpInfo.need+')')
  info('Scrap    '+records.scrap)
  info('Rivals Wrecked    '+records.rivalsWrecked)
  info('Endless Takedowns    '+records.endlessTakedowns)
  info('Highest shift    '+records.shift)
  info('Top run    $'+records.cash)
  info('Fares delivered    '+records.fares)
  info('Endless Road    '+records.distance+' m')
  info('Daily Road    '+(records.seeds[daily()]||0)+' m')
  const seed=document.createElement('input')
  seed.type='number';seed.min=1;seed.max=2147483647;seed.value=daily();panel.append(seed)
  button('Replay seed',()=>{if(seed.checkValidity()&&seed.value)start('road',+seed.value)},true)
  back()
}
function option(name,key,min=0,max=1,step=.05){
  const label=document.createElement('label'),el=document.createElement('input')
  const check=typeof settings[key]==='boolean'
  function update(){label.firstChild.nodeValue=name+(check?'':'  '+(max===1?Math.round(settings[key]*100)+'%':settings[key]))}
  label.append(document.createTextNode(' '),el)
  el.type=check?'checkbox':'range';el.min=min;el.max=max;el.step=step
  if(check)el.checked=settings[key];else el.value=settings[key]
  el.oninput=()=>{settings[key]=check?el.checked:+el.value;save();update()}
  update();panel.append(label)
}
function options(){
  setScreen('settings')
  panel.innerHTML='<h2>Settings</h2>'
  option('Rivals','rivals',0,6,1);option('Pixel size','pixel',1,4,1)
  option('High camera','camera');option('Reduced motion','reduced')
  option('Master','volume');option('Music','music');option('Effects','effects')
  const stations=['Soundtrack','Exact Change','Don’t Close Yet']
  const radio=button('Radio / '+(settings.station||stations[0]),()=>{
    settings.station=stations[(stations.indexOf(settings.station||stations[0])+1)%stations.length]
    radio.textContent='Radio / '+settings.station;save()
  })
  button('Controls',controls);back()
}
function controls(){
  setScreen('controls')
  panel.innerHTML='<h2>Controls</h2><small>Choose an action, then press a key</small>'
  for(const [id,key] of Object.entries(input.bindings)){
    const b=button(id.replaceAll('_',' ')+'   /   '+key,()=>{
      b.textContent='Press a key…'
      window.addEventListener('keydown',e=>{
        e.stopImmediatePropagation();e.preventDefault()
        input.remap(id,e.code);controls()
      },{capture:true,once:true})
    })
  }
  button('Back',options)
}
function online(){
  setScreen('online')
  panel.innerHTML='<small>ONLINE  /  WEB ROOMS</small><h2>Multiplayer</h2>'
  const code=document.createElement('input')
  code.placeholder='Room code';code.maxLength=16;code.autocomplete='off'
  panel.append(code)
  const status=info('Join a room or host a downtown shift.')
  status.id='roomCode'
  async function connect(host){
    room?.close()
    const r=room=new Room()
    r.onStart=seed=>{if(room===r&&screen==='online')start('online',seed)}
    r.onStatus=text=>{status.textContent=text}
    try{
      if(host){
        const id=await r.host()
        if(room!==r)return
        code.value=id;code.readOnly=true
        status.textContent='Share this room code with the other drivers.'
        button('Start shift',()=>{
          const seed=daily()
          r.start(seed)
          if(screen==='online')start('online',seed)
        },true)
      }else if(code.value.trim())await r.join(code.value.trim())
    }catch(e){status.textContent='Connection failed. '+e.message}
  }
  button('Join',()=>connect(false));button('Host room',()=>connect(true),true);back()
}
function start(mode,seed=Math.floor(Math.random()*2147483646)+1){
  balance=0;until=0
  g=create(config,mode,seed,settings,{notice,end:finish,pit:()=>finish('shift',g.mode!=='online')})
  setScreen('play')
  audio.play('countdown')
}
function pause(){
  if(screen==='paused'){setScreen('play');return}
  if(screen!=='play')return
  if(g.mode==='online'){
    notice('Online • Esc again to leave')
    if(g.leave>performance.now()){bankProgression(false);home()}
    else g.leave=performance.now()+2000
    return
  }
  setScreen('paused');panel.innerHTML='<h2>Paused</h2>'
  button('Resume',pause,true)
  button('Restart',()=>{bankProgression(false);start(g.mode,g.seed)})
  button('Menu',()=>{bankProgression(false);home()})
}
function finish(reason,pit=false){
  if(screen!=='play')return
  const dist=Math.floor(g.distance||0)
  records.distance=Math.max(records.distance,dist)
  if(highway(g))records.seeds[g.seed]=Math.max(records.seeds[g.seed]||0,dist)
  records.cash=Math.max(records.cash,g.total)
  records.shift=Math.max(records.shift,g.shift)
  balance+=g.cash
  const prog=bankProgression(pit)
  save();audio.play(pit?'cash':'end')
  if(pit)return pitMenu(prog)
  setScreen('end')
  panel.innerHTML='<h2>Shift over</h2>'
  if(highway(g))info(dist+' m  ·  '+Math.floor(g.score)+' pts  ·  Seed '+g.seed)
  else info('Shift '+g.shift+'  ·  $'+g.total+' earned')
  if(prog)info('+'+prog.earnedXp+' XP  ·  +'+prog.earnedScrap+' SCRAP'+(prog.rankedUp?'  ·  ★ RANK UP → RANK '+prog.newRank+'!':''))
  if(g.mode==='online'){
    for(const c of g.cars)info((c===g.player?'You':'Driver')+'  $'+(c===g.player?g.score:c.score||0))
    room?.close()
  }else button('Retry',()=>start(g.mode,g.seed),true)
  button('Menu',home)
}
function pitMenu(prog=g?._lastProgression){
  setScreen('pit')
  panel.innerHTML='<small>SHIFT '+g.shift+' CLEARED</small><h2>Pit stop</h2>'
  info('$'+balance+' available  ·  '+Math.round(g.player.hp)+'% health')
  if(prog)info('+'+prog.earnedXp+' XP  ·  +'+prog.earnedScrap+' SCRAP'+(prog.rankedUp?'  ·  ★ RANK UP → RANK '+prog.newRank+'!':''))
  for(const [name,cost,key,val] of [['Repair',100,'hp',100],['Armor',200,'armor',true],['Nitrous',150,'boost',1],['Radar',150,'radar',true]]){
    button(name+'  $'+cost,()=>{balance-=cost;g.player[key]=val;pitMenu(prog)},false,panel,balance<cost||g.player[key]===val)
  }
  button('Next shift',()=>{nextShift(g);g._city.hasRadar=g.player.radar;setScreen('play')},true)
  button('Menu',home)
}
function action(a){
  if(a==='pause')screen==='play'||screen==='paused'?pause():home()
  if(a==='start' && screen==='home'){audio.unlock();start('city')}
  if(a==='camera'){settings.camera=!settings.camera;save()}
  if(a==='reset'&&screen==='play')reset(g)
  if(a==='mute'){settings.muted=!settings.muted;save()}
}
$('#pause').onclick=pause
window.addEventListener('blur',()=>{if(screen==='play'&&g.mode!=='online')pause()})

function hudFrame(){
  const p=g.player,road=highway(g)
  $('#score').innerHTML=road?'<b>'+Math.floor(g.distance||0)+' m</b><br>'+Math.floor(g.score)+' PTS ×'+Math.floor(g.multiplier||1):
    '<b>$'+g.cash+' / '+g.quota+'</b><br>SHIFT '+g.shift+' · '+Math.ceil(g.remaining)+'s'
  const stats=$('#speed')
  const wLabel=p.weapon?(p.weapon.type==='emp_shunt'?'EMP SHUNT':p.weapon.type):''
  stats.innerHTML='<b>'+Math.round(Math.abs(p.speed)*3.6)+'</b> KM/H<br>HP <meter max="100" value="'+p.hp+'"></meter><br>NS <meter value="'+p.boost+'"></meter>'+(p.weapon?'<br>F · '+wLabel+' '+p.weapon.ammo:'')
  $('#message').textContent=g.countdown>0?Math.ceil(g.countdown):performance.now()<until?flash:''
  const aim=$('#objective')
  map.hidden=road
  if(road){aim.textContent=g.mode==='daily'?'DAILY  /  '+g.seed:'ENDLESS ROAD';return}
  if(g.repairShop && Math.hypot(p.x-g.repairShop.x,p.z-g.repairShop.z)<6 && p.hp<100){
    $('#message').textContent=g.repairShop.busy?'Repairing…':'E · Repair $'+Math.round(g.repairShop.cost)
  }
  const t=g.target
  if(t){
    const a=Math.atan2(t.x-p.x,t.z-p.z)
    aim.innerHTML='<span style="transform:rotate('+(p.yaw-a)+'rad)">↑</span> '+t.label+' · '+Math.round(Math.hypot(t.x-p.x,t.z-p.z))+' m'
    if(g.fare?.active)aim.innerHTML+='<br>$'+g.fare.payoutPreview+' · PANIC '+Math.round(g.panic*100)+'%'
    if(g.fare?.boarding)aim.innerHTML+='<br>BOARDING '+Math.round(p.boardingProgress*100)+'%'
  }else aim.textContent='Find a passenger'
  ctx.clearRect(0,0,276,190)
  ctx.fillStyle='#60547e'
  for(const x of g.roads.xs)ctx.fillRect(134-x,8,8,175)
  for(const z of g.roads.zs)ctx.fillRect(9,91-z,258,8)
  function dot(o,color,r){ctx.beginPath();ctx.fillStyle=color;ctx.arc(138-o.x,95-o.z,r,0,Math.PI*2);ctx.fill()}
  for(const c of g.cars)dot(c,'#ff4771',4)
  for(const o of g.items){
    if(!o.active)continue
    if(o.kind==='pickup_marker')dot(o,o.rescued?'#00e5ff':'#ffcf00',o.rescued?5:4)
    else if(o.kind==='bounty')dot(o,'#ffd700',5)
  }
  for(const shop of config.shops)dot(shop,'#50dcff',5)
  if(t)dot(t,'#24ffa1',7)
  dot(p,'white',6)
}
async function boot(){
  const core=import(/* @vite-ignore */ '/core/main.js')
  config=await fetch('/game/config.json').then(r=>r.json())
  if(!unlocked(settings.vehicle))settings.vehicle=0
  ;[view,{forces}]=await Promise.all([makeView($('#world'),config,settings.vehicle),core])
  config.fare=forces.FareV2||((d,p,t,pa,v,th)=>forces.Fare(d,p,t,pa,v,th))
  records.rank=rankFromXp(records.xp)
  save();home()
  let last=performance.now(),debt=0,lastHud=0
  function frame(now){
    const delta=Math.min(Math.max((now-last)/1000,0),.12);last=now
    const controls=input.read()
    if(screen==='play'){
      g.input=controls
      debt+=delta
      while(debt>=1/60&&screen==='play'){
        tick(g,1/60,forces)
        if(g.mode==='online')room.tick(g,1/60)
        debt-=1/60
      }
      if(now-lastHud>=60){hudFrame();lastHud=now}
    }else debt=0
    const stats=view.render(g,delta,g.mode==='menu',settings)
    audio.update(Math.abs(g.player.speed),g.player.drifting,g.player.boosting,screen==='play'?(highway(g)?'road':'city'):screen==='paused'||screen==='end'?screen:'menu')
    if(import.meta.env.MODE==='test')window.probe={g,stats,screen,tick:()=>tick(g,1/60,forces),start}
    requestAnimationFrame(frame)
  }
  requestAnimationFrame(frame)
}
boot().catch(e=>{console.error(e);panel.textContent='Unable to load PAIN TAXI. '+e.message})
