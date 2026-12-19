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
  const rawMastery=Array.isArray(rec.cabMastery)?rec.cabMastery:[]
  const cabMastery=Array.from({length:6},(_,i)=>Math.max(0,Math.floor(Number(rawMastery[i])||0)))
  const rawDistrict=Array.isArray(rec.districtFares)?rec.districtFares:[]
  const districtFares=Array.from({length:4},(_,i)=>Math.max(0,Math.floor(Number(rawDistrict[i])||0)))
  const rawPermits=Array.isArray(rec.permits)?rec.permits.filter(p=>typeof p==='string'&&p.trim()):[]
  const permits=rawPermits.includes('permit_downtown')?rawPermits:['permit_downtown',...rawPermits]
  return {
    cash:Math.max(0,rec.cash||0),
    shift:Math.max(1,rec.shift||1),
    distance:Math.max(0,rec.distance||0),
    seeds:rec.seeds&&typeof rec.seeds==='object'?rec.seeds:{},
    fares:Math.max(0,rec.fares||0),
    schemaVersion:7,
    xp:Math.max(0,rec.xp||0),
    rank:Math.max(1,rec.rank||1),
    scrap:Math.max(0,rec.scrap||0),
    rivalsWrecked:Math.max(0,rec.rivalsWrecked||0),
    endlessTakedowns:Math.max(0,rec.endlessTakedowns||0),
    cabMastery,
    draftsBought:Math.max(0,rec.draftsBought||0),
    permits,
    districtFares,
    interceptorsWrecked:Math.max(0,rec.interceptorsWrecked||0),
    neon:Math.max(0,Math.floor(Number(rec.neon)||0)),
    tech:Math.max(0,Math.floor(Number(rec.tech)||0)),
    crafted:rec.crafted&&typeof rec.crafted==='object'?{...rec.crafted}:{},
    startingWeapon:typeof rec.startingWeapon==='string'?rec.startingWeapon:'',
    achievements:Array.isArray(rec.achievements)?rec.achievements:[],
    dailySeed:Math.max(0,Math.floor(Number(rec.dailySeed)||0)),
    dailyProgress:Array.isArray(rec.dailyProgress)?rec.dailyProgress.slice(0,3):[0,0,0],
    cosmetics:Array.isArray(rec.cosmetics)&&rec.cosmetics.length?rec.cosmetics:['taxi_yellow','midnight_blue','ivory','classic_taxi','topper_none','underglow_none','sparks','badge_rookie_meter'],
    pityCounter:Math.max(0,Math.floor(Number(rec.pityCounter)||0)),
    rollNonce:Math.max(0,Math.floor(Number(rec.rollNonce)||0)),
    equippedBadge:typeof rec.equippedBadge==='string'?rec.equippedBadge:'badge_rookie_meter',
    goldenFares:Math.max(0,Math.floor(Number(rec.goldenFares)||0)),
    aceRivals:Math.max(0,Math.floor(Number(rec.aceRivals)||0)),
    bossShifts:Math.max(0,Math.floor(Number(rec.bossShifts)||0)),
    coopsCleared:Math.max(0,Math.floor(Number(rec.coopsCleared)||0)),
    dailyCity:rec.dailyCity&&typeof rec.dailyCity==='object'?{...rec.dailyCity}:{},
    splits:rec.splits&&typeof rec.splits==='object'?{...rec.splits}:{},
  }
}
const WEAPON_CATALOG=[
  {Id:'oil_slick',Name:'OIL SLICK DROPPER',DropHint:'Scrap: Enforcers/Docks · Neon: Harbor',CraftScrap:100,CraftNeon:40,CraftTech:0,UpgradeScrap:150,UpgradeNeon:0,UpgradeTech:60,AmmoMk1:4,AmmoMk2:6,DamageMk1:20,DamageMk2:25},
  {Id:'emp_horn',Name:'EMP HORN',DropHint:'Scrap: Docks · Neon: Harbor/Highway',CraftScrap:80,CraftNeon:90,CraftTech:0,UpgradeScrap:0,UpgradeNeon:120,UpgradeTech:80,AmmoMk1:3,AmmoMk2:4,DamageMk1:30,DamageMk2:35},
  {Id:'side_flak',Name:'SIDE-WINDOW FLAK',DropHint:'Scrap: Docks · Tech: Gunners/Ringway',CraftScrap:140,CraftNeon:0,CraftTech:60,UpgradeScrap:200,UpgradeNeon:0,UpgradeTech:120,AmmoMk1:6,AmmoMk2:9,DamageMk1:35,DamageMk2:45},
  {Id:'magnet_harpoon',Name:'BOUNTY HARPOON',DropHint:'Neon: Harbor · Tech: Gunners/Interceptors',CraftScrap:0,CraftNeon:100,CraftTech:100,UpgradeScrap:0,UpgradeNeon:160,UpgradeTech:160,AmmoMk1:3,AmmoMk2:4,DamageMk1:25,DamageMk2:35},
]
const DISTRICT_NAMES=['DOWNTOWN CORE','NEON HARBOR','INDUSTRIAL DOCKS','LOCKDOWN RINGWAY']
const SECTOR_NAMES=['DOWNTOWN EXPRESSWAY','WATERFRONT CAUSEWAY','INDUSTRIAL VIADUCT','LOCKDOWN TUNNEL']
const PERMIT_CATALOG=[
  {Id:'permit_downtown',DistrictIndex:0,Name:'DOWNTOWN STANDARD',RequiredRank:1,ScrapCost:0,PerkSummary:'Core metro fares and Hustler dispatch.'},
  {Id:'permit_harbor',DistrictIndex:1,Name:'WATERFRONT CONCIERGE',RequiredRank:3,ScrapCost:120,PerkSummary:'+20% Neon Harbor fares, high-VIP rate, +15% wet-drift bonus.'},
  {Id:'permit_docks',DistrictIndex:2,Name:'NIGHT-HAUL CONTRABAND',RequiredRank:5,ScrapCost:220,PerkSummary:'+25% Industrial Docks express fares, +35 Scrap, extra Docks crates.'},
  {Id:'permit_ringway',DistrictIndex:3,Name:'LOCKDOWN INTERCEPTOR',RequiredRank:7,ScrapCost:350,PerkSummary:'+35% Ringway fares, extra Rocket pickups & Interceptor bounties.'},
]
const SKILL_CATALOG=[
  {Id:'armor_plating',Name:'ARMOR PLATING',ShortTag:'ARM',Description:'-25% hull damage & crash panic',RequiredRank:1,Cost:200,Consumable:false},
  {Id:'nitrous_pack',Name:'NITROUS PACK',ShortTag:'NOS',Description:'+3 Nitrous charges (+100% boost)',RequiredRank:1,Cost:150,Consumable:true},
  {Id:'fare_radar',Name:'FARE RADAR',ShortTag:'RDR',Description:'Prioritizes VIP & high-wealth fares',RequiredRank:1,Cost:150,Consumable:false},
  {Id:'velvet_suspension',Name:'VELVET SUSPENSION',ShortTag:'VLV',Description:'-50% drift & light-bump panic',RequiredRank:1,Cost:175,Consumable:false},
  {Id:'ramming_plow',Name:'RAMMING PLOW',ShortTag:'RAM',Description:'Boost rams deal 35 dmg & stun Rivals',RequiredRank:3,Cost:225,Consumable:false},
  {Id:'drift_capacitor',Name:'DRIFT CAPACITOR',ShortTag:'CAP',Description:'4s of drift charges +1 Nitrous',RequiredRank:3,Cost:200,Consumable:false},
  {Id:'surge_meter',Name:'SURGE METER',ShortTag:'SRG',Description:'Clean fare streak builds up to 2.0x payout',RequiredRank:3,Cost:225,Consumable:false},
  {Id:'bounty_scanner',Name:'BOUNTY SCANNER',ShortTag:'BNT',Description:'+50% Rival bounty cash & Scrap',RequiredRank:3,Cost:175,Consumable:false},
  {Id:'auto_flare',Name:'AUTO-FLARE POD',ShortTag:'FLR',Description:'Blocks 1st rocket hit per Shift',RequiredRank:5,Cost:275,Consumable:false},
  {Id:'double_fare_rig',Name:'DOUBLE-STACK TRUNK',ShortTag:'2X',Description:'Hold 2 fares in queue simultaneously',RequiredRank:5,Cost:300,Consumable:false},
  {Id:'turbo_bay_pass',Name:'EXPRESS PIT PASS',ShortTag:'PIT',Description:'Repair bays finish in 1.2s at 50% off',RequiredRank:5,Cost:200,Consumable:false},
  {Id:'overclocked_ordnance',Name:'OVERCLOCKED BARRELS',ShortTag:'OVC',Description:'+50% weapon ammo, -35% cooldown',RequiredRank:5,Cost:250,Consumable:false},
]
const CAB_PERKS=[
  {VehicleIndex:0,PerkName:'METER HUSTLE',Summary:'+15% fare base when boarding within 15s of drop-off'},
  {VehicleIndex:1,PerkName:'STEEL BUMPER',Summary:'Glance-immune; +50% ram knockback & +10 ram dmg'},
  {VehicleIndex:2,PerkName:'APEX DRIFTER',Summary:'+20% drift exit surge; 2.5x ThrillSeeker tips'},
  {VehicleIndex:3,PerkName:'SLIPSTREAM PHASE',Summary:'Near-misses grant +18% top speed for 2.0s'},
  {VehicleIndex:4,PerkName:'VIP LOUNGE',Summary:'VIPs cannot bail above 40% HP; +25% VIP clean bonus'},
  {VehicleIndex:5,PerkName:'OLD-SCHOOL GRIT',Summary:'-50% repair cost; +10% tip per 25% hull missing'},
]
const MASTERY_THRESHOLDS=[0,300,900,2000,4000]
function masteryLevel(xp){
  if(forces?.ComputeCabMasteryLevel)return forces.ComputeCabMasteryLevel(xp)
  const safe=Math.max(0,xp||0)
  for(let i=MASTERY_THRESHOLDS.length-1;i>=0;i--)if(safe>=MASTERY_THRESHOLDS[i])return i+1
  return 1
}
function nextMasteryThreshold(lv){
  return lv>=5?MASTERY_THRESHOLDS[4]:MASTERY_THRESHOLDS[Math.min(4,Math.max(1,lv))]
}
function rollPitDraft(seed,shift,rerolls,rank,ownedIds){
  if(forces?.RollPitSkillsJson){
    try{return JSON.parse(forces.RollPitSkillsJson(seed,shift,rerolls,rank,(ownedIds||[]).join(',')))}catch{}
  }
  const catalog=config?.skills?.length?config.skills:SKILL_CATALOG
  const owned=new Set((ownedIds||[]).map(x=>String(x||'').trim()).filter(Boolean))
  let ownedPassives=0
  for(const id of owned){const s=catalog.find(x=>x.Id===id);if(s&&!s.Consumable)ownedPassives++}
  const r=Math.max(1,rank||1),sh=Math.max(1,shift||1),rr=Math.max(0,rerolls||0)
  const pinArmor=sh===1&&rr===0&&!owned.has('armor_plating')&&ownedPassives<5
  const eligible=[]
  for(const s of catalog){
    if(s.RequiredRank>r)continue
    if(!s.Consumable&&(owned.has(s.Id)||ownedPassives>=5))continue
    if(pinArmor&&s.Id==='armor_plating')continue
    eligible.push(s)
  }
  let state=(Math.imul(seed>>>0,0x9E3779B9)^Math.imul(sh>>>0,0x85EBCA6B)^Math.imul((rr+1)>>>0,0xC2B2AE35))>>>0
  if(!state)state=0x6D2B79F5
  const nextUInt=()=>{
    state=(state+0x9E3779B9)>>>0
    let z=state
    z=Math.imul((z^(z>>>16))>>>0,0x85EBCA6B)>>>0
    z=Math.imul((z^(z>>>13))>>>0,0xC2B2AE35)>>>0
    return (z^(z>>>16))>>>0
  }
  for(let i=eligible.length-1;i>0;i--){
    const j=nextUInt()%(i+1)
    ;[eligible[i],eligible[j]]=[eligible[j],eligible[i]]
  }
  const out=[]
  if(pinArmor)out.push('armor_plating')
  for(let i=0;i<eligible.length&&out.length<3;i++)out.push(eligible[i].Id)
  if(out.length<3&&!out.includes('nitrous_pack'))out.push('nitrous_pack')
  return out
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
    earnedXp=(forces?.ComputeEndlessXp?forces.ComputeEndlessXp(dist,td,nm):Math.floor(dist/15)+td*45+Math.min(80,nm)*8)+(g.road?.bonusXp||0)
    earnedScrap=(forces?.ComputeEndlessScrap?forces.ComputeEndlessScrap(dist,td):Math.floor(dist/40)+td*15)+(g.road?.bonusScrap||0)
    records.neon=(records.neon||0)+(g.road?.neonCells||0)
    records.tech=(records.tech||0)+(g.road?.tech||0)
    records.endlessTakedowns+=td
  }else if(g._city){
    const s=g._city
    const cs=shiftCleared?g.shift:1,ce=shiftCleared?g.shift:0
    let shiftXp=0,shiftScrap=0
    for(let sh=Math.max(1,cs);sh<=ce;sh++){shiftXp+=150*sh;shiftScrap+=30*sh}
    earnedXp=(forces?.ComputeCityXp
      ?forces.ComputeCityXp(s.nearFares||0,s.modFares||0,s.farFares||0,s.cleanVips||0,cs,ce,s.bountiesCollected||0,s.cratesBroken||0)
      :((s.nearFares||0)*40+(s.modFares||0)*75+(s.farFares||0)*120+(s.cleanVips||0)*30+shiftXp+(s.bountiesCollected||0)*60+(s.cratesBroken||0)*10))+(s.extraBonusXp||0)
    earnedScrap=(forces?.ComputeCityScrap
      ?forces.ComputeCityScrap(cs,ce,s.bountiesCollected||0,s.cratesBroken||0)
      :(shiftScrap+(s.bountiesCollected||0)*25+(s.cratesBroken||0)*10))+(s.scannerBonusScrap||0)+(s.extraBonusScrap||0)
    records.neon=(records.neon||0)+(s.neonCells||0)
    records.tech=(records.tech||0)+(s.tech||0)+(shiftCleared&&g.shift>=3?25:0)
    records.rivalsWrecked+=s.rivalsWrecked||0
    records.interceptorsWrecked=(records.interceptorsWrecked||0)+(s.interceptorsWrecked||0)
    if(Array.isArray(s.districtFares))for(let i=0;i<4;i++)records.districtFares[i]=(records.districtFares[i]||0)+(s.districtFares[i]||0)
  }
  records.xp+=earnedXp
  records.scrap+=earnedScrap
  const vIdx=Math.max(0,Math.min(5,(g.player?.vehicle??settings.vehicle??0)|0))
  records.cabMastery[vIdx]=(records.cabMastery[vIdx]||0)+earnedXp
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
  if(forces?.CheckVehicleUnlock)return forces.CheckVehicleUnlock(i,records.cash,records.distance,records.rank)
  const req=config.cars[i].unlock
  if(!req.RequiredCash&&!req.RequiredEndlessDistance&&(req.RequiredRank||1)<=1)return true
  const statMet=(req.RequiredCash>0&&records.cash>=req.RequiredCash)||(req.RequiredEndlessDistance>0&&records.distance>=req.RequiredEndlessDistance)
  const rankMet=(req.RequiredRank||1)>1&&records.rank>=req.RequiredRank
  return statMet||rankMet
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
  button('Permits',permitsMenu,false,links)
  button('Chop Shop',chopShop,false,links)
  button('Online',online,false,links)
  const more=row()
  button('Challenges',challengesMenu,false,more)
  button('Records',stats,false,more)
  button('Settings',options,false,more)
  info('WASD / Arrows  ·  Space drift  ·  Shift boost')
}
function challengesMenu(){
  setScreen('challenges')
  const list=config.achievements?.all||[]
  const owned=Array.isArray(records.achievements)?records.achievements:[]
  panel.innerHTML='<small>ACHIEVEMENTS &amp; DAILY CONTRACTS</small><h2>CHALLENGES</h2>'
  info('UNLOCKED '+owned.length+'/'+list.length+'  ·  PITY '+(records.pityCounter||0)+'/8')
  for(const a of list.slice(0,8)){
    const id=a.Id||a.id
    const done=owned.includes(id)
    info((done?'★ ':'○ ')+(a.Title||a.title)+' — '+(a.Description||a.description))
  }
  back()
}
function chopShop(){
  setScreen('chop_shop')
  const catalog=config.weapons?.craftables?.length?config.weapons.craftables:WEAPON_CATALOG
  panel.innerHTML='<small>CHOP-SHOP ARMORY</small><h2>CRAFT &amp; LOADOUT</h2>'
  info('SCRAP '+records.scrap+'  ·  NEON '+records.neon+'  ·  TECH '+records.tech)
  for(const w of catalog){
    const id=w.Id||w.id
    const name=w.Name||w.name
    const tier=Math.max(0,Math.min(2,records.crafted?.[id]||0))
    const cs=tier<=0?(w.CraftScrap??0):(w.UpgradeScrap??0)
    const cn=tier<=0?(w.CraftNeon??0):(w.UpgradeNeon??0)
    const ct=tier<=0?(w.CraftTech??0):(w.UpgradeTech??0)
    const canBuy=tier<2 && (forces?.CanCraftWeapon?forces.CanCraftWeapon(id,tier,records.scrap,records.neon,records.tech):(records.scrap>=cs&&records.neon>=cn&&records.tech>=ct))
    const label=tier>=2?name+' · MK.II':tier===1?'UPGRADE '+name+' ('+cs+'S/'+cn+'N/'+ct+'T)':'CRAFT '+name+' ('+cs+'S/'+cn+'N/'+ct+'T)'
    button(label,()=>{
      if(!canBuy)return
      records.scrap-=cs;records.neon-=cn;records.tech-=ct
      records.crafted={...(records.crafted||{}),[id]:tier<=0?1:2}
      save();chopShop()
    },canBuy,panel,!canBuy)
    if(tier>=1){
      const eq=records.startingWeapon===id
      button(eq?'EQUIPPED AS START':'Equip '+name+' as Start',()=>{
        records.startingWeapon=id;save();chopShop()
      },false,panel,eq)
    }
  }
  back()
}
function permitsMenu(){
  setScreen('permits')
  const catalog=config.permits?.length?config.permits:PERMIT_CATALOG
  panel.innerHTML='<small>DISPATCHER LICENSING</small><h2>PERMITS</h2>'
  info('RANK '+records.rank+'  ·  '+records.scrap+' SCRAP')
  for(const pm of catalog){
    const id=pm.Id||pm.id
    const name=pm.Name||pm.name
    const reqRank=pm.RequiredRank??pm.requiredRank??1
    const cost=pm.ScrapCost??pm.scrapCost??0
    const summary=pm.PerkSummary||pm.perkSummary||''
    const owned=Array.isArray(records.permits)&&records.permits.includes(id)
    const canBuy=!owned && records.rank>=reqRank && records.scrap>=cost
    const label=owned?name+' · OWNED':name+' ('+cost+' SCRAP · RK '+reqRank+')'
    button(label,()=>{
      if(!canBuy)return
      records.scrap-=cost
      records.permits=[...new Set([...(records.permits||['permit_downtown']),id])]
      save()
      permitsMenu()
    },canBuy,panel,!canBuy)
    if(summary)info(summary)
  }
  back()
}
function garage(i){
  g.player.vehicle=i
  view.loadCar(i)
  setScreen('garage')
  const car=config.cars[i]
  const perks=config.cabPerks?.length?config.cabPerks:CAB_PERKS
  const perk=perks[i]||CAB_PERKS[i]||CAB_PERKS[0]
  const mxp=records.cabMastery?.[i]||0
  const mlv=masteryLevel(mxp)
  const star=mlv>=3?'★ ':''
  panel.innerHTML='<small>GARAGE  /  0'+(i+1)+' OF 0'+config.cars.length+'</small><h2>'+star+car.Name+'</h2>'
  info(car.Subtitle+' · '+Math.round(car.MaxSpeed*3.6)+' KM/H')
  info(perk.PerkName+' · '+perk.Summary)
  info(mlv>=5?('MASTERY LV 5 MAX ('+mxp+' XP)'):('MASTERY LV '+mlv+' ('+mxp+'/'+nextMasteryThreshold(mlv)+' XP)'))
  const r=row(),n=config.cars.length
  button('← Previous',()=>garage((i+n-1)%n),false,r)
  button('Next →',()=>garage((i+1)%n),false,r)
  if(i===5){
    const colors=row()
    for(const c of ['','midnight','ivory'])button(c||'yellow',()=>{settings.paint=c;save();garage(i)},c===settings.paint,colors)
    option('Roof sign','sign')
  }
  button(unlocked(i)?'Select cab':('LOCKED: '+car.unlock.Description),()=>{settings.vehicle=i;save();home()},true,panel,!unlocked(i))
  back()
}
function stats(){
  setScreen('records')
  const xpInfo=xpIntoRank(records.xp)
  panel.innerHTML='<small>DISPATCH LOG</small><h2>Records</h2>'
  info('Dispatch Rank    '+records.rank)
  info('Dispatch XP    '+records.xp+' ('+xpInfo.into+'/'+xpInfo.need+')')
  info('Scrap    '+records.scrap)
  info('Skills Drafted    '+(records.draftsBought||0))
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
  const vIdx=Math.max(0,Math.min(5,settings.vehicle|0))
  const mLv=masteryLevel(records.cabMastery?.[vIdx]||0)
  g=create(config,mode,seed,{...settings,masteryLevel:mLv,permits:[...(records.permits||['permit_downtown'])],crafted:{...(records.crafted||{})},startingWeapon:records.startingWeapon||''},{notice,end:finish,pit:()=>finish('shift',g.mode!=='online')})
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
  const p=g.player
  const catalog=config.skills?.length?config.skills:SKILL_CATALOG
  const owned=Array.isArray(p.skills)?p.skills:[]
  const passiveCount=owned.filter(id=>!catalog.find(s=>s.Id===id)?.Consumable).length
  const rerolls=g._city?.rerolls||0
  const draft=rollPitDraft(g.seed,g.shift,rerolls,records.rank,owned)
  const repairCost=p.vehicle===5?50:100
  panel.innerHTML='<small>SHIFT '+g.shift+' CLEARED</small><h2>Pit stop</h2>'
  info('$'+balance+' available  ·  '+Math.round(p.hp)+'% health  ·  '+passiveCount+'/5 skills')
  if(prog)info('+'+prog.earnedXp+' XP  ·  +'+prog.earnedScrap+' SCRAP'+(prog.rankedUp?'  ·  ★ RANK UP → RANK '+prog.newRank+'!':''))
  button('Repair  $'+repairCost,()=>{balance-=repairCost;p.hp=100;pitMenu(prog)},false,panel,balance<repairCost||p.hp>=100)
  for(const id of draft){
    const s=catalog.find(x=>x.Id===id)
    if(!s)continue
    const isOwned=!s.Consumable&&owned.includes(s.Id)
    const atCap=!s.Consumable&&!isOwned&&passiveCount>=5
    const boostFull=s.Id==='nitrous_pack'&&p.boost>=1
    const disabled=isOwned||atCap||boostFull||balance<s.Cost
    const label=isOwned?(s.Name+' · INSTALLED'):atCap?(s.Name+' · MAX 5 SKILLS'):boostFull?(s.Name+' · FULL'):(s.Name+'  $'+s.Cost+' — '+s.Description)
    button(label,()=>{
      balance-=s.Cost
      if(s.Id==='nitrous_pack')p.boost=1
      else{
        p.skills=[...(p.skills||[]),s.Id]
        if(s.Id==='armor_plating')p.armor=true
        if(s.Id==='fare_radar')p.radar=true
        if(s.Id==='auto_flare')p.autoFlare=true
      }
      records.draftsBought=(records.draftsBought||0)+1
      save()
      pitMenu(prog)
    },false,panel,disabled)
  }
  button('Reroll Skills  $75',()=>{
    balance-=75
    if(g._city)g._city.rerolls=(g._city.rerolls||0)+1
    pitMenu(prog)
  },false,panel,balance<75)
  button('Next shift',()=>{nextShift(g);setScreen('play')},true)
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
  const catalog=config.skills?.length?config.skills:SKILL_CATALOG
  const tags=road?[]:(p.skills||[]).map(id=>{
    let tag=catalog.find(s=>s.Id===id)?.ShortTag||id.toUpperCase()
    if(id==='surge_meter'&&(p.surgeStreak||0)>0)tag+=' '+[1,1.25,1.5,2][Math.min(3,p.surgeStreak)]+'x'
    if(id==='double_fare_rig'&&p.trunkFares?.length)tag+=':2X'
    return tag
  })
  if((p.masteryLevel||1)>=2)tags.push((p.masteryLevel>=3?'★ LV':'LV')+p.masteryLevel)
  stats.innerHTML='<b>'+Math.round(Math.abs(p.speed)*3.6)+'</b> KM/H<br>HP <meter max="100" value="'+p.hp+'"></meter><br>NS <meter value="'+p.boost+'"></meter>'+(p.weapon?'<br>F · '+wLabel+' '+p.weapon.ammo:'')+(tags.length?'<br><small>'+tags.join(' · ')+'</small>':'')
  $('#message').textContent=g.countdown>0?Math.ceil(g.countdown):performance.now()<until?flash:''
  const aim=$('#objective')
  map.hidden=road
  if(road){
    const sName=SECTOR_NAMES[Math.max(0,Math.min(3,g.sector|0))]||'Neon Causeway'
    aim.textContent=(g.mode==='daily'?'DAILY  /  '+g.seed:'ENDLESS ROAD')+' · '+sName.toUpperCase()
    return
  }
  const dName=DISTRICT_NAMES[Math.max(0,Math.min(3,g.currentDistrict|0))]||'Downtown Core'
  const heatPct=Math.round(g.heat||0)
  const dTag=heatPct>0?dName.toUpperCase()+' · HEAT '+heatPct+'%':dName.toUpperCase()
  if(g.repairShop && Math.hypot(p.x-g.repairShop.x,p.z-g.repairShop.z)<6 && p.hp<100){
    $('#message').textContent=g.repairShop.busy?'Repairing…':'E · Repair $'+Math.round(g.repairShop.cost)
  }
  const t=g.target
  if(t){
    const a=Math.atan2(t.x-p.x,t.z-p.z)
    aim.innerHTML='<small>'+dTag+'</small><br><span style="transform:rotate('+(p.yaw-a)+'rad)">↑</span> '+t.label+' · '+Math.round(Math.hypot(t.x-p.x,t.z-p.z))+' m'
    if(g.fare?.active)aim.innerHTML+='<br>$'+g.fare.payoutPreview+' · PANIC '+Math.round(g.panic*100)+'%'
    if(g.fare?.boarding)aim.innerHTML+='<br>BOARDING '+Math.round(p.boardingProgress*100)+'%'
  }else aim.innerHTML='<small>'+dTag+'</small><br>Find a passenger'
  ctx.clearRect(0,0,276,190)
  ctx.fillStyle='#60547e'
  for(const x of g.roads.xs)ctx.fillRect(134-x,8,8,175)
  for(const z of g.roads.zs)ctx.fillRect(9,91-z,258,8)
  function dot(o,color,r){ctx.beginPath();ctx.fillStyle=color;ctx.arc(138-o.x,95-o.z,r,0,Math.PI*2);ctx.fill()}
  const hasScanner=!!p.skills?.includes('bounty_scanner')
  const pulse=hasScanner?(6+Math.sin(performance.now()/120)*1.5):4
  for(const c of g.cars){
    if(c!==p && hasScanner && c.kind==='rival' && c.ai?.fare)dot(c,'#ff00d4',pulse)
    else dot(c,'#ff4771',4)
  }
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
  config.fareV3=forces.FareV3||null
  config.fare=forces.FareV3||forces.FareV2||((d,p,t,pa,v,th)=>forces.Fare(d,p,t,pa,v,th))
  records.rank=rankFromXp(records.xp)
  if(!unlocked(settings.vehicle))settings.vehicle=0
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
