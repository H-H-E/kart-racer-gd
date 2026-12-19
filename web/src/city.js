/**
 * City / taxi mode simulation (no DOM, no rendering).
 * Parity target: TaxiMode.cs + GameManager.cs fare/shift logic.
 *
 * Exports:
 *   initCity(g)
 *   tickCity(g, dtSeconds)
 *
 * Shared g interface (parent-owned rendering/input/driving/player collision vs buildings):
 *   g = { mode, seed, player, cars, items, blocks, roads:{xs,zs}, rng,
 *         config:{road:{...}, taxi:{PascalCase...}}, time, remaining, score, cash, total,
 *         quota, shift, target, notice(text,soundKey), end(reason), pit(),
 *         input:{gas,steer,drift,boost,fire,repair} }
 * car = { x,z,yaw,speed,hp,boost,drifting,vehicle,kind,color }
 * Items: {x,z,kind:string,active:boolean,...}  Target: {x,z,label}
 *
 * Added/owned fields (documented for parent):
 *   g.panic 0..1 (player panic meter normalized)
 *   g.fare  {active,boarding,boardingProgress,settleProgress,archetype,wealth,distance,groupSize,payoutPreview} | null
 *   g.shiftState 'countdown'|'active'|'intermission'|'finished'
 *   g.countdown remaining countdown seconds
 *   g.repairShop {x,z,radius,active,busy,progress,cost,label}
 *   g.total cumulative cash across shifts (parent may read; preserved across pit re-init)
 *   g.cash this shift cash (mirrors g.score)
 *   g.quota current shift quota
 *   g.shift shift number (1-based; parent increments before re-init after pit)
 *   g.rivals desired rival count (forced to 0 online)
 *   g._city internal state
 *
 * Item kinds emitted: pickup_marker, dropoff_marker, repair_shop, crate, nitro, armor, radar, cash, weapon
 * Sound keys emitted via g.notice(text,soundKey): pickup_enter, boarding_complete, fare_complete,
 *   passenger_bailout, crash, repair_start, repair_done, repair_denied, crate_break, pickup_item,
 *   shift_complete, shift_failed, countdown, rival_steal
 */

const TAU = Math.PI * 2;

const DEFAULT_TAXI = {
  MatchDurationSeconds: 180,
  CountdownSeconds: 3,
  WinningCashTarget: 750,
  EndlessQuotaStep: 250,
  MaxActiveCustomers: 5,
  MaxRivals: 6,
  RivalBaseCount: 2,
  BaseFare: 50,
  ModerateFare: 150,
  FarFare: 300,
  VipMultiplier: 1.5,
  CleanPanicThreshold: 25,
  CleanBonusRate: 0.1,
  PanicPenaltyRate: 0.4,
  DropoffSettleSeconds: 0.5,
  DropoffSettleSpeed: 2.2,
  DropoffRadius: 6.0,
  PickupRadius: 5.0,
  PickupStopSpeed: 0.8,
  BoardingDecayRate: 2.0,
  RepairDuration: 3.0,
  RepairBaseFee: 25,
  RepairPerHp: 1,
  RepairMaxCost: 200,
  RepairStopSpeed: 2.5,
  RepairRadius: 6.0,
  CrateCount: 6,
  ArcadePickupCount: 5,
  PanicCrashGain: 18,
  PanicDriftGain: 10,
  PanicDecayPerSec: 4,
  RivalSpeed: 18,
  RivalPickupRadius: 5.0,
  RivalDropoffRadius: 6.0,
};

function cfg(g) {
  return { ...DEFAULT_TAXI, ...(g.config && g.config.taxi ? g.config.taxi : {}) };
}

function clamp(v, a, b) { return Math.max(a, Math.min(b, v)); }
function dist2(ax, az, bx, bz) { return Math.hypot(ax - bx, az - bz); }
function angleNorm(a) {
  while (a > Math.PI) a -= TAU;
  while (a < -Math.PI) a += TAU;
  return a;
}

function rng(g) {
  return typeof g.rng === 'function' ? g.rng() : Math.random();
}
function randRange(g, min, max) { return min + (max - min) * rng(g); }
function randInt(g, min, max) { return Math.floor(randRange(g, min, max + 1)); }
function pick(g, arr) { return arr[Math.floor(rng(g) * arr.length)]; }

function makeRng(seed) {
  let s = (seed >>> 0) || 1;
  return () => {
    s ^= s << 13; s >>>= 0;
    s ^= s >>> 17; s >>>= 0;
    s ^= s << 5; s >>>= 0;
    return (s >>> 0) / 4294967296;
  };
}

function ensureRoads(g) {
  if (!g.roads) g.roads = { xs: [0], zs: [0] };
  if (!Array.isArray(g.roads.xs) || g.roads.xs.length === 0) g.roads.xs = [0];
  if (!Array.isArray(g.roads.zs) || g.roads.zs.length === 0) g.roads.zs = [0];
  g.roads.xs = [...g.roads.xs].sort((a, b) => a - b);
  g.roads.zs = [...g.roads.zs].sort((a, b) => a - b);
}

function intersections(g) {
  const out = [];
  for (const x of g.roads.xs) for (const z of g.roads.zs) out.push({ x, z });
  return out;
}

function nearestIntersection(g, x, z) {
  let best = { x: g.roads.xs[0] || 0, z: g.roads.zs[0] || 0 };
  let bd = Infinity;
  for (const ix of g.roads.xs) {
    for (const iz of g.roads.zs) {
      const d = (ix - x) * (ix - x) + (iz - z) * (iz - z);
      if (d < bd) { bd = d; best = { x: ix, z: iz }; }
    }
  }
  return best;
}

function nearestIndex(arr, v) {
  let bi = 0;
  let bd = Infinity;
  for (let i = 0; i < arr.length; i++) {
    const d = Math.abs(arr[i] - v);
    if (d < bd) { bd = d; bi = i; }
  }
  return bi;
}

function buildStreetRoute(g, from, to) {
  const route = [];
  if (!g.roads.xs.length || !g.roads.zs.length) { route.push({ x: to.x, z: to.z }); return route; }
  let ci = nearestIndex(g.roads.xs, from.x);
  let ri = nearestIndex(g.roads.zs, from.z);
  const tci = nearestIndex(g.roads.xs, to.x);
  const tri = nearestIndex(g.roads.zs, to.z);
  const travelRowsFirst = Math.abs(from.z - g.roads.zs[ri]) <= Math.abs(from.x - g.roads.xs[ci]);
  const push = (cIdx, rIdx) => route.push({ x: g.roads.xs[cIdx], z: g.roads.zs[rIdx] });
  if (travelRowsFirst) {
    const dr = Math.sign(tri - ri);
    while (ri !== tri) { ri += dr; push(ci, ri); }
    const dc = Math.sign(tci - ci);
    while (ci !== tci) { ci += dc; push(ci, ri); }
  } else {
    const dc = Math.sign(tci - ci);
    while (ci !== tci) { ci += dc; push(ci, ri); }
    const dr = Math.sign(tri - ri);
    while (ri !== tri) { ri += dr; push(ci, ri); }
  }
  const last = route[route.length - 1];
  if (!last || (last.x - to.x) * (last.x - to.x) + (last.z - to.z) * (last.z - to.z) > 0.25) {
    route.push({ x: to.x, z: to.z });
  }
  return route;
}

function wealthColor(wealth) {
  if (wealth === 'high') return 0xed297f;
  if (wealth === 'medium') return 0x19dbe8;
  return 0xf5b72e;
}

function archetypeLabel(archetype, groupSize) {
  if (archetype === 'vip') return '★ VIP';
  if (archetype === 'thrill') return '⚡ THRILL';
  if (archetype === 'commuter') return `👥 GROUP (${groupSize})`;
  return 'FARE';
}

const DISTRICT_NAMES = ['DOWNTOWN CORE', 'NEON HARBOR', 'INDUSTRIAL DOCKS', 'LOCKDOWN RINGWAY'];
const PERMIT_BY_DISTRICT = ['permit_downtown', 'permit_harbor', 'permit_docks', 'permit_ringway'];
const RIVAL_SPECS = [
  { id: 0, name: 'Hustler', hp: 80, speedScale: 1.12, ramDmgMult: 0.85, cashMult: 1.0, scrapMult: 1.0, color: 0x19dbe8 },
  { id: 1, name: 'Enforcer', hp: 150, speedScale: 0.92, ramDmgMult: 1.4, cashMult: 1.2, scrapMult: 2.0, color: 0xff5a1f },
  { id: 2, name: 'Gunner', hp: 95, speedScale: 1.05, ramDmgMult: 1.0, cashMult: 1.2, scrapMult: 1.0, color: 0xf7cb53 },
  { id: 3, name: 'Metro Interceptor', hp: 130, speedScale: 1.20, ramDmgMult: 1.25, cashMult: 2.0, scrapMult: 2.0, color: 0x111827 },
];

export function classifyDistrict(x, z, maxHalfX = 180, maxHalfZ = 180) {
  const hx = Math.max(40, Number(maxHalfX) || 180);
  const hz = Math.max(40, Number(maxHalfZ) || 180);
  const nx = Number(x) || 0;
  const nz = Number(z) || 0;
  if (Math.abs(nx) >= 0.78 * hx || Math.abs(nz) >= 0.78 * hz) return 3; // Ringway
  if (nx < -0.15 * hx) return 1; // Harbor
  if (nx > 0.15 * hx && nz > 0) return 2; // Docks
  return 0; // Downtown
}

export function districtBonusRate(districtIndex) {
  switch (districtIndex | 0) {
    case 1: return 1.20;
    case 2: return 1.25;
    case 3: return 1.35;
    default: return 1.0;
  }
}

export function hasPermitForDistrict(g, districtIndex) {
  const d = districtIndex | 0;
  if (d <= 0) return true;
  const permitId = PERMIT_BY_DISTRICT[d];
  const permits = g?.player?.permits;
  return Array.isArray(permits) && permits.includes(permitId);
}

export function pickRivalArchetype(shift, districtIndex, index = 0) {
  const s = Math.max(1, Number(shift) || 1);
  if (s <= 1 && districtIndex === 0) return 0; // Hustler only in Shift 1 Downtown
  if (districtIndex === 3) return index % 3 === 0 ? 0 : index % 3 === 1 ? 1 : 2;
  if (s >= 3 || districtIndex === 2) return index % 3 === 0 ? 0 : index % 3 === 1 ? 1 : 2;
  if (s === 2 || districtIndex === 1) return index % 2 === 0 ? 0 : 1;
  return 0;
}

function makeCustomer(g, pos) {
  const c = cfg(g);
  const d = dist2(pos.x, pos.z, 0, 0);
  const dims = g?.config?.districts || {};
  const district = classifyDistrict(pos.x, pos.z, dims.maxHalfX || 180, dims.maxHalfZ || 180);
  let distance = 'near';
  let wealth = 'low';
  let maxDamage = 80;
  let baseFare = c.BaseFare;
  if (d >= 125) { distance = 'far'; wealth = 'high'; maxDamage = 30; baseFare = c.FarFare; }
  else if (d >= 90) { distance = 'moderate'; wealth = 'medium'; maxDamage = 50; baseFare = c.ModerateFare; }

  let groupSize = randInt(g, 1, 3);
  let archetype = 'standard';
  let loadTime = 1.0 + groupSize * 0.5;
  const roll = rng(g);
  if (wealth === 'high' || roll < 0.25) {
    archetype = 'vip'; maxDamage = 25; loadTime = 2.0;
  } else if (roll < 0.55) {
    archetype = 'thrill'; maxDamage = 70; loadTime = 1.0;
  } else if (groupSize >= 2 || roll < 0.80) {
    archetype = 'commuter'; groupSize = Math.max(2, groupSize); loadTime = 2.5;
  }
  const golden = (g.shift || 1) >= 2 && rng(g) < 0.12;
  return { distance, wealth, archetype, maxDamage, groupSize, loadTime, baseFare, district, golden };
}

function hasSkill(g, id) {
  return Array.isArray(g?.player?.skills) && g.player.skills.includes(id);
}

function getRepairDuration(g) {
  return hasSkill(g, 'turbo_bay_pass') ? 1.2 : cfg(g).RepairDuration;
}

function computePayout(g, fare, panic, styleTip) {
  const distance = fare.distance === 'far' ? 2 : fare.distance === 'moderate' ? 1 : 0;
  const brawlEvents = g?._city?.brawlEvents || 0;
  const rescuedMult = fare.rescued ? (g?.config?.progression?.RescuedFareMultiplier || 1.25) : 1;
  const goldenMult = fare.golden ? 2.0 : 1.0;
  const p = g?.player;
  const masteryLv = Math.max(1, p?.masteryLevel || 1);
  const masteryBonus = masteryLv >= 5 ? 0.05 : masteryLv >= 2 ? 0.03 : 0;
  const surgeMult = hasSkill(g, 'surge_meter') ? [1, 1.25, 1.5, 2][clamp(p?.surgeStreak || 0, 0, 3)] : 1;
  const hustleMult = fare.meterHustle ? 1.15 : 1;
  const fareDistrict = fare.district | 0;
  const permitMult = hasPermitForDistrict(g, fareDistrict) ? districtBonusRate(fareDistrict) : 1.0;
  const tipMult = hasPermitForDistrict(g, 1) ? 1.20 : 1.0;
  const baseMult = hustleMult * surgeMult * (1 + masteryBonus) * permitMult * goldenMult;
  const thrillTipMult = (p?.vehicle === 2 ? 2.5 : 2.0) * tipMult;
  const vipCleanMult = p?.vehicle === 4 ? 1.25 : 1.0;
  const hp = Number.isFinite(p?.hp) ? p.hp : 100;
  const battleScarredRate = p?.vehicle === 5 ? Math.min(3, Math.floor((100 - clamp(hp, 0, 100)) / 25)) * 0.1 : 0;
  const fareFn = g.config.fareV3 || g.config.fare;
  return {
    finalPayout: fareFn(
      distance,
      fare.groupSize,
      Math.floor((styleTip || 0) * tipMult),
      panic,
      fare.archetype === 'vip',
      fare.archetype === 'thrill',
      brawlEvents,
      rescuedMult,
      baseMult,
      thrillTipMult,
      vipCleanMult,
      battleScarredRate,
    ),
  };
}

function ensurePlayerCar(g) {
  if (g.player) return g.player;
  g.player = (g.cars || []).find(car => car.kind === 'player') || {
    x: 0, z: 0, yaw: 0, speed: 0, hp: 100, boost: 0, drifting: false, vehicle: 0, kind: 'player', color: 0xffcc00,
  };
  if (!Array.isArray(g.cars)) g.cars = [];
  if (!g.cars.includes(g.player)) g.cars.unshift(g.player);
  return g.player;
}

function makeRival(g, index) {
  const spawn = pickSpawnIntersection(g, index + 1);
  const dims = g?.config?.districts || {};
  const district = classifyDistrict(spawn.x, spawn.z, dims.maxHalfX || 180, dims.maxHalfZ || 180);
  const archetype = pickRivalArchetype(g.shift || 1, district, index);
  const spec = RIVAL_SPECS[archetype] || RIVAL_SPECS[0];
  return {
    x: spawn.x,
    z: spawn.z,
    yaw: 0,
    speed: 0,
    hp: spec.hp,
    maxHp: spec.hp,
    boost: 0,
    drifting: false,
    vehicle: 0,
    kind: 'rival',
    archetype,
    speedScale: spec.speedScale,
    ramDmgMult: spec.ramDmgMult,
    gunnerCd: 2.0 + index * 0.5,
    color: spec.color,
    stunTimer: 0,
    lastAttacker: null,
    lastAttackTime: 0,
    _ramCooldown: 0,
    ai: {
      state: 'seek_pickup', // seek_pickup | to_pickup | to_dropoff
      target: null,
      route: [],
      routeIndex: 0,
      boarding: 0,
      settle: 0,
      fare: null,
      pickupId: null,
    },
  };
}

function pickSpawnIntersection(g, slot) {
  const pts = intersections(g);
  if (!pts.length) return { x: (slot - 1) * 3.4, z: -12 };
  pts.sort((a, b) => (a.x * a.x + a.z * a.z) - (b.x * b.x + b.z * b.z));
  const available = pts.filter(pos=>dist2(pos.x,pos.z,g.player.x,g.player.z)>6);
  return available[slot % available.length] ?? pts[0];
}

function clearRivals(g) {
  g.cars = (g.cars || []).filter(car => car && car.kind !== 'rival');
}

function spawnRivals(g) {
  clearRivals(g);
  const c = cfg(g);
  const wanted = g.mode === 'online' ? 0 : clamp(Number(g.rivals ?? c.RivalBaseCount), 0, c.MaxRivals);
  g.rivals = wanted;
  for (let i = 0; i < wanted; i++) g.cars.push(makeRival(g, i));
}

function availableIntersections(g, excludePoints, minDistFromOrigin = 35) {
  const pts = intersections(g).filter(p => dist2(p.x, p.z, 0, 0) >= minDistFromOrigin);
  const out = [];
  for (const p of pts) {
    let blocked = false;
    for (const ex of (excludePoints || [])) {
      if (!ex) continue;
      if (dist2(p.x, p.z, ex.x, ex.z) < 1.0) { blocked = true; break; }
    }
    if (!blocked) out.push(p);
  }
  return out.length ? out : (pts.length ? pts : [{ x: 0, z: 0 }]);
}

function pickDestination(g, from, distanceType, excludePoints) {
  let minRange = 35;
  let maxRange = 85;
  if (distanceType === 'moderate') { minRange = 85; maxRange = 175; }
  if (distanceType === 'far') { minRange = 175; maxRange = 500; }
  const all = intersections(g);
  let candidates = all.filter(p => {
    const d = dist2(p.x, p.z, from.x, from.z);
    return d >= minRange && d <= maxRange;
  });
  if (!candidates.length) candidates = all.slice();
  const filtered = candidates.filter(p => !(excludePoints || []).some(ex => ex && dist2(p.x, p.z, ex.x, ex.z) < 1.0));
  const pool = filtered.length ? filtered : candidates;
  return pool.length ? pick(g, pool) : { x: 0, z: 0 };
}

function syncPickupItems(g) {
  const s = g._city;
  g.items = (g.items || []).filter(it => it.kind !== 'pickup_marker' && it.kind !== 'dropoff_marker');
  for (const p of s.pickups) {
    const dIdx = p.district | 0;
    const permitReq = !hasPermitForDistrict(g, dIdx);
    const baseLabel = p.rescued
      ? `★ RESCUED ${archetypeLabel(p.archetype, p.groupSize)}`
      : `${archetypeLabel(p.archetype, p.groupSize)} ${p.distance.toUpperCase()}`;
    g.items.push({
      x: p.pos.x, z: p.pos.z, kind: 'pickup_marker', active: true,
      pickupId: p.id, wealth: p.wealth, archetype: p.archetype, distance: p.distance,
      groupSize: p.groupSize, maxDamage: p.maxDamage, color: wealthColor(p.wealth),
      district: dIdx, permitRequired: permitReq,
      rescued: !!p.rescued,
      label: permitReq ? `PERMIT REQ · ${DISTRICT_NAMES[dIdx] || ''}` : baseLabel,
    });
  }
  for (const [ownerId, d] of Object.entries(s.dropoffs)) {
    if (!d) continue;
    g.items.push({
      x: d.pos.x, z: d.pos.z, kind: 'dropoff_marker', active: true,
      ownerId, wealth: d.wealth, color: wealthColor(d.wealth), label: 'DROP OFF',
    });
  }
}

function spawnPickupZones(g) {
  const c = cfg(g);
  const s = g._city;
  while (s.pickups.length < c.MaxActiveCustomers) {
    const exclude = [
      g.player,
      ...s.pickups.map(p => p.pos),
      ...Object.values(s.dropoffs).map(d => d && d.pos),
      ...s.rivals().map(r => r.ai && r.ai.target),
    ];
    const pos = pick(g, availableIntersections(g, exclude, 35));
    const customer = makeCustomer(g, pos);
    s.pickups.push({ id: ++s.pickupSerial, pos: { x: pos.x, z: pos.z }, active: true, ...customer });
  }
  syncPickupItems(g);
}

function upsertItem(g, item) {
  g.items = g.items || [];
  const idx = g.items.findIndex(it => it.kind === item.kind && it.x === item.x && it.z === item.z);
  if (idx >= 0) g.items[idx] = { ...g.items[idx], ...item };
  else g.items.push(item);
}

function spawnRepairShop(g) {
  const s = g._city;
  const pts = intersections(g).slice().sort((a, b) => dist2(a.x, a.z, 0, 0) - dist2(b.x, b.z, 0, 0));
  const pos = g.config.shops[0] ?? pts[0];
  s.repairShop = { x: pos.x, z: pos.z, radius: cfg(g).RepairRadius, active: true, busy: false, progress: 0, cost: 0, label: 'PIT STOP' };
  for (const site of g.config.shops) upsertItem(g, { ...site, kind: 'repair_shop', active: true, radius: s.repairShop.radius, label: 'REPAIR' });
}

function spawnCratesAndArcade(g) {
  const c = cfg(g);
  const s = g._city;
  const pts = availableIntersections(g, [{ x: 0, z: 0 }, s.repairShop], 20);
  const crateCount = Math.max(0, c.CrateCount | 0);
  for (let i = 0; i < crateCount && pts.length; i++) {
    const p = pts.splice(randInt(g, 0, pts.length - 1), 1)[0];
    const item = { x: p.x + randRange(g, -3, 3), z: p.z + randRange(g, -3, 3), kind: 'crate', active: true, hp: 1, reward: 25 };
    s.crates.push(item);
    g.items.push(item);
  }
  const kinds = ['nitro', 'armor', 'radar', 'cash', 'weapon'];
  const count = Math.max(0, c.ArcadePickupCount | 0);
  for (let i = 0; i < count; i++) {
    const source = pts.length ? pts : intersections(g);
    const p = source.length ? pick(g, source) : { x: randRange(g, -60, 60), z: randRange(g, -60, 60) };
    const kind = kinds[i % kinds.length];
    const item = { x: p.x + randRange(g, -4, 4), z: p.z + randRange(g, -4, 4), kind, active: true, amount: kind === 'cash' ? 100 : 1 };
    s.arcade.push(item);
    g.items.push(item);
  }
  const allIntersections = intersections(g);
  const outerSource = allIntersections.filter(pt => Math.hypot(pt.x, pt.z) >= 90);
  const fallbackSource = allIntersections.slice().sort((a, b) => Math.hypot(b.x, b.z) - Math.hypot(a.x, a.z));
  const empPool = outerSource.length >= 4 ? outerSource.slice() : fallbackSource.slice(0, Math.max(4, fallbackSource.length));
  for (let i = 0; i < 4 && empPool.length; i++) {
    const p = empPool.splice(randInt(g, 0, empPool.length - 1), 1)[0];
    const item = { x: p.x + randRange(g, -2, 2), z: p.z + randRange(g, -2, 2), kind: 'emp_shunt', active: true, amount: 1 };
    s.arcade.push(item);
    g.items.push(item);
  }
}

function resetShiftState(g) {
  const c = cfg(g);
  const s = g._city;
  s.phase = c.CountdownSeconds > 0 ? 'countdown' : 'active';
  s.countdown = Math.max(0, c.CountdownSeconds);
  s.timeRemaining = c.MatchDurationSeconds;
  s.pickups = [];
  s.dropoffs = {};
  s.crates = [];
  s.arcade = [];
  s.bounties = [];
  s.boarding = null;
  s.settle = null;
  s.activeFare = null;
  s.panic = 0;
  s.styleTip = 0;
  s.brawlEvents = 0;
  s.nearFares = 0;
  s.modFares = 0;
  s.farFares = 0;
  s.cleanVips = 0;
  s.bountiesCollected = 0;
  s.rivalsWrecked = 0;
  s.cratesBroken = 0;
  s.repair = { active: false, elapsed: 0, cost: 0 };
  s.lastShiftCash = 0;
  s.pickupSerial = s.pickupSerial || 0;
  s.hasRadar = false;
  s.hasArmor = false;
  s.rerolls = 0;
  s.scannerBonusScrap = 0;
  s.currentDistrict = 0;
  s.districtFares = [0, 0, 0, 0];
  s.heat = 0;
  s.interceptorCd = 0;
  s.interceptorsWrecked = 0;
  s.extraBonusScrap = 0;
  s.extraBonusXp = 0;

  g.items = [];
  g.target = null;
  g.panic = 0;
  g.fare = null;
  g.score = 0;
  g.cash = 0;
  g.remaining = s.timeRemaining;
  g.time = 0;
  g.countdown = s.countdown;
  g.shiftState = s.phase;
  g.currentDistrict = 0;
  g.heat = 0;
  g.quota = c.WinningCashTarget + ((Math.max(1, g.shift || 1) - 1) * c.EndlessQuotaStep);

  ensurePlayerCar(g);
  const p = g.player;
  p.hp = 100;
  p.boost = 0;
  p.drifting = false;
  p.passenger = null;
  p.boardingProgress = 0;
  p.panic = 0;
  p.armor = false;
  p.nitroCharges = 0;
  p.weapon = null;
  p.skills = Array.isArray(p.skills) ? p.skills : [];
  p.permits = Array.isArray(p.permits) && p.permits.length ? p.permits : ['permit_downtown'];
  p.empSlowTimer = 0;
  p.trunkFares = [];
  p.fareCrashed = false;
  p.lastDropoffTime = -1e9;
  const start = nearestIntersection(g, Number(p.x) || 0, Number(p.z) || 0);
  p.x = start.x;
  p.z = start.z;
  p.speed = 0;
  p.yaw = Number.isFinite(p.yaw) ? p.yaw : 0;

  spawnRepairShop(g);
  spawnPickupZones(g);
  spawnCratesAndArcade(g);
  spawnRivals(g);
  syncDerived(g);
}

export function initCity(g) {
  if (!g || typeof g !== 'object') return;
  if (typeof g.seed !== 'number') g.seed = 1;
  if (typeof g.rng !== 'function') g.rng = makeRng(g.seed);
  ensureRoads(g);
  ensurePlayerCar(g);
  if (!Array.isArray(g.cars)) g.cars = [g.player];
  if (!g.cars.includes(g.player)) g.cars.unshift(g.player);
  if (!Array.isArray(g.items)) g.items = [];
  if (!Array.isArray(g.blocks)) g.blocks = [];
  g.mode = g.mode || 'city';
  g.time = Number.isFinite(g.time) ? g.time : 0;
  g.score = Number.isFinite(g.score) ? g.score : 0;
  g.cash = Number.isFinite(g.cash) ? g.cash : 0;
  g.total = Number.isFinite(g.total) ? g.total : 0;
  g.shift = Number.isFinite(g.shift) ? g.shift : 1;
  g.notice = typeof g.notice === 'function' ? g.notice : () => {};
  g.end = typeof g.end === 'function' ? g.end : () => {};
  g.pit = typeof g.pit === 'function' ? g.pit : () => {};

  g._city = {
    phase: 'countdown',
    countdown: 3,
    timeRemaining: 180,
    pickups: [],
    dropoffs: {},
    crates: [],
    arcade: [],
    bounties: [],
    pickupSerial: 0,
    boarding: null,
    settle: null,
    activeFare: null,
    panic: 0,
    styleTip: 0,
    brawlEvents: 0,
    nearFares: 0,
    modFares: 0,
    farFares: 0,
    cleanVips: 0,
    bountiesCollected: 0,
    rivalsWrecked: 0,
    cratesBroken: 0,
    repairShop: null,
    repair: { active: false, elapsed: 0, cost: 0 },
    lastShiftCash: 0,
    hasRadar: false,
    hasArmor: false,
    rerolls: 0,
    scannerBonusScrap: 0,
    currentDistrict: 0,
    districtFares: [0, 0, 0, 0],
    heat: 0,
    interceptorCd: 0,
    interceptorsWrecked: 0,
    extraBonusScrap: 0,
    extraBonusXp: 0,
    pendingNextShift: false,
    rivals() { return (g.cars || []).filter(car => car && car.kind === 'rival'); },
  };

  g.replacePickups = () => spawnPickupZones(g);
  resetShiftState(g);
}

function findPlayerObjective(g) {
  const p = ensurePlayerCar(g);
  const hp = Number.isFinite(p.hp) ? p.hp : 100;
  let best = null;
  let bestScore = -Infinity;
  let blockedByDamage = false;
  const radar = !!(g._city.hasRadar || p.radar || hasSkill(g, 'fare_radar'));
  for (const pickup of g._city.pickups) {
    if (!pickup.active) continue;
    if (hp < 100 - pickup.maxDamage) { blockedByDamage = true; continue; }
    const d = dist2(p.x, p.z, pickup.pos.x, pickup.pos.z);
    let score = -d;
    if (radar) {
      if (pickup.archetype === 'vip') score += 250;
      if (pickup.wealth === 'high') score += 180;
    }
    if (score > bestScore) {
      bestScore = score;
      best = { x: pickup.pos.x, z: pickup.pos.z, label: 'PICKUP', kind: 'pickup' };
    }
  }
  if (best) return best;
  if (blockedByDamage && g._city.repairShop) {
    return { x: g._city.repairShop.x, z: g._city.repairShop.z, label: 'REPAIR', kind: 'repair' };
  }
  return null;
}

function currentPlayerSpeed(g) {
  const p = ensurePlayerCar(g);
  if (Number.isFinite(p.speed)) return Math.abs(p.speed);
  const vx = Number.isFinite(p.vx) ? p.vx : 0;
  const vz = Number.isFinite(p.vz) ? p.vz : 0;
  return Math.hypot(vx, vz);
}

function syncDerived(g) {
  const s = g._city;
  const c = cfg(g);
  g.remaining = s.timeRemaining;
  g.countdown = s.countdown;
  g.shiftState = s.phase;
  g.panic = clamp((s.panic || 0) / 100, 0, 1);
  g.cash = g.score;
  g.quota = c.WinningCashTarget + ((Math.max(1, g.shift || 1) - 1) * c.EndlessQuotaStep);
  const p = g.player;
  if (p) p.panic = s.panic || 0;
  g.repairShop = s.repairShop ? { ...s.repairShop } : null;

  if (s.activeFare) {
    const payout = computePayout(g, s.activeFare, s.panic, s.styleTip);
    g.fare = {
      active: true,
      boarding: false,
      boardingProgress: 0,
      settleProgress: s.settle ? clamp(s.settle.elapsed / c.DropoffSettleSeconds, 0, 1) : 0,
      archetype: s.activeFare.archetype,
      wealth: s.activeFare.wealth,
      distance: s.activeFare.distance,
      groupSize: s.activeFare.groupSize,
      payoutPreview: payout.finalPayout,
    };
    const d = s.dropoffs.player;
    g.target = d ? { x: d.pos.x, z: d.pos.z, label: 'DROP OFF' } : null;
  } else if (s.boarding) {
    const pz = s.boarding.pickup;
    g.fare = {
      active: false,
      boarding: true,
      boardingProgress: clamp(s.boarding.elapsed / Math.max(0.01, pz.loadTime), 0, 1),
      settleProgress: 0,
      archetype: pz.archetype,
      wealth: pz.wealth,
      distance: pz.distance,
      groupSize: pz.groupSize,
      payoutPreview: computePayout(g, pz, s.panic, s.styleTip).finalPayout,
    };
    g.target = { x: pz.pos.x, z: pz.pos.z, label: 'PICKUP' };
  } else {
    g.fare = null;
    const target = findPlayerObjective(g);
    g.target = target ? { x: target.x, z: target.z, label: target.label } : null;
  }
}

function beginBoarding(g, pickup) {
  const s = g._city;
  const p = ensurePlayerCar(g);
  const canQueueTrunk = hasSkill(g, 'double_fare_rig') && (!Array.isArray(p.trunkFares) || p.trunkFares.length === 0);
  if ((s.activeFare && !canQueueTrunk) || s.boarding) return;
  s.boarding = { pickup, elapsed: 0 };
  g.notice(s.activeFare ? 'Queueing 2nd fare...' : 'Boarding passenger...', 'pickup_enter');
}

function completeBoarding(g) {
  const s = g._city;
  const b = s.boarding;
  if (!b) return;
  const pickup = b.pickup;
  const p = ensurePlayerCar(g);
  s.boarding = null;
  s.pickups = s.pickups.filter(pk => pk.id !== pickup.id);

  if (s.activeFare && hasSkill(g, 'double_fare_rig') && (!Array.isArray(p.trunkFares) || p.trunkFares.length === 0)) {
    if (!Array.isArray(p.trunkFares)) p.trunkFares = [];
    p.trunkFares.push({ ...pickup });
    p.boardingProgress = 0;
    g.notice('Trunk fare queued (2/2)', 'boarding_complete');
    spawnPickupZones(g);
    syncPickupItems(g);
    return;
  }

  const destPos = pickDestination(g, pickup.pos, pickup.distance, [
    ...s.pickups.map(pk => pk.pos),
    ...Object.values(s.dropoffs).map(d => d && d.pos),
  ]);
  const hustleActive = p.vehicle === 0 && ((Number(g.time) || 0) - (Number.isFinite(p.lastDropoffTime) ? p.lastDropoffTime : -1e9)) <= 15;
  if (hustleActive) p.lastDropoffTime = -1e9;
  const fare = { ...pickup, meterHustle: hustleActive };
  s.activeFare = fare;
  s.dropoffs.player = { pos: { x: destPos.x, z: destPos.z }, wealth: fare.wealth, owner: 'player' };
  p.passenger = { archetype: fare.archetype, groupSize: fare.groupSize };
  p.fareCrashed = false;
  s.styleTip = 0;
  s.brawlEvents = 0;
  s.panic = clamp(s.panic, 0, 100);
  g.notice(hustleActive ? 'HUSTLE! +15% base fare' : `Passenger aboard (${fare.archetype})`, 'boarding_complete');
  spawnPickupZones(g);
  syncPickupItems(g);
}

function clearPlayerFare(g, promoteTrunk = false) {
  const s = g._city;
  s.activeFare = null;
  s.dropoffs.player = null;
  s.settle = null;
  s.boarding = null;
  s.brawlEvents = 0;
  const p = ensurePlayerCar(g);
  p.passenger = null;
  p.boardingProgress = 0;

  if (promoteTrunk && s.phase === 'active' && Array.isArray(p.trunkFares) && p.trunkFares.length > 0) {
    const nextRaw = p.trunkFares.shift();
    const hustleActive = p.vehicle === 0 && ((Number(g.time) || 0) - (Number.isFinite(p.lastDropoffTime) ? p.lastDropoffTime : -1e9)) <= 15;
    if (hustleActive) p.lastDropoffTime = -1e9;
    const fare = { ...nextRaw, meterHustle: hustleActive };
    const destPos = pickDestination(g, { x: p.x, z: p.z }, fare.distance, [
      ...s.pickups.map(pk => pk.pos),
      ...Object.values(s.dropoffs).map(d => d && d.pos),
    ]);
    s.activeFare = fare;
    s.dropoffs.player = { pos: { x: destPos.x, z: destPos.z }, wealth: fare.wealth, owner: 'player' };
    p.passenger = { archetype: fare.archetype, groupSize: fare.groupSize };
    p.fareCrashed = false;
    s.styleTip = 0;
    s.brawlEvents = 0;
    g.notice(hustleActive ? 'Trunk fare active! HUSTLE!' : 'Trunk fare active!', 'boarding_complete');
  }

  syncPickupItems(g);
}

function awardPlayerFare(g) {
  const s = g._city;
  if (!s.activeFare) return;
  const p = ensurePlayerCar(g);
  const payout = computePayout(g, s.activeFare, s.panic, s.styleTip);
  const dist = s.activeFare.distance;
  if (dist === 'far') s.farFares = (s.farFares || 0) + 1;
  else if (dist === 'moderate') s.modFares = (s.modFares || 0) + 1;
  else s.nearFares = (s.nearFares || 0) + 1;
  const fDist = clamp(s.activeFare.district | 0, 0, 3);
  if (!Array.isArray(s.districtFares)) s.districtFares = [0, 0, 0, 0];
  s.districtFares[fDist] = (s.districtFares[fDist] || 0) + 1;
  if (fDist === 2 && hasPermitForDistrict(g, 2)) {
    s.extraBonusScrap = (s.extraBonusScrap || 0) + 35;
  } else if (fDist === 1) {
    s.neonCells = (s.neonCells || 0) + 15;
  } else if (fDist === 3) {
    s.tech = (s.tech || 0) + 20;
  }
  if (s.activeFare.archetype === 'vip' && (s.panic || 0) <= 0.05) {
    s.cleanVips = (s.cleanVips || 0) + 1;
  }
  if (hasSkill(g, 'surge_meter')) {
    if (!p.fareCrashed && (s.panic || 0) < 25) p.surgeStreak = Math.min(3, (p.surgeStreak || 0) + 1);
    else p.surgeStreak = 0;
  }
  p.fareCrashed = false;
  p.lastDropoffTime = Number.isFinite(g.time) ? g.time : 0;
  g.score = (g.score || 0) + payout.finalPayout;
  g.cash = g.score;
  g.total = (g.total || 0) + payout.finalPayout;
  s.styleTip = 0;
  g.notice(`Fare +$${payout.finalPayout}`, 'fare_complete');
  clearPlayerFare(g, true);
  const c = cfg(g);
  const quota = c.WinningCashTarget + ((Math.max(1, g.shift || 1) - 1) * c.EndlessQuotaStep);
  if (g.mode !== 'online' && g.score >= quota) completeShift(g);
}

function completeShift(g) {
  const s = g._city;
  if (s.phase === 'intermission' || s.phase === 'finished') return;
  s.phase = 'intermission';
  g.shiftState = s.phase;
  s.lastShiftCash = g.score || 0;
  s.pendingNextShift = true;
  g.notice(`Shift ${g.shift} complete! $${g.score}/${g.quota}`, 'shift_complete');
  if (typeof g.pit === 'function') g.pit();
}

function failShift(g) {
  const s = g._city;
  if (s.phase === 'finished' || s.phase === 'intermission') return;
  s.phase = 'finished';
  g.shiftState = s.phase;
  s.lastShiftCash = g.score || 0;
  g.notice(`Shift failed. Earned $${g.score || 0}`, 'shift_failed');
  if (typeof g.end === 'function') g.end('shift_failed');
}

function updatePlayerBoardingAndDropoff(g, dt) {
  const c = cfg(g);
  const s = g._city;
  const p = ensurePlayerCar(g);
  if (s.phase !== 'active') return;

  if (s.activeFare && s.dropoffs.player) {
    const d = s.dropoffs.player.pos;
    const near = dist2(p.x, p.z, d.x, d.z) <= c.DropoffRadius;
    const speed = currentPlayerSpeed(g);
    if (near && speed <= c.DropoffSettleSpeed) {
      if (!s.settle) s.settle = { elapsed: 0 };
      s.settle.elapsed += dt;
      if (s.settle.elapsed >= c.DropoffSettleSeconds) {
        awardPlayerFare(g);
        return;
      }
    } else {
      s.settle = null;
    }
  } else {
    s.settle = null;
  }

  const canBoardMore = !s.activeFare || (hasSkill(g, 'double_fare_rig') && (!Array.isArray(p.trunkFares) || p.trunkFares.length === 0));
  if (canBoardMore) {
    const speed = currentPlayerSpeed(g);
    const hp = Number.isFinite(p.hp) ? p.hp : 100;
    let candidate = null;
    for (const pickup of s.pickups) {
      if (!pickup.active) continue;
      if (dist2(p.x, p.z, pickup.pos.x, pickup.pos.z) > c.PickupRadius) continue;
      if (speed >= c.PickupStopSpeed) continue;
      if (hp < 100 - pickup.maxDamage) continue;
      candidate = pickup;
      break;
    }
    if (candidate) {
      if (!s.boarding || s.boarding.pickup.id !== candidate.id) {
        beginBoarding(g, candidate);
      } else {
        s.boarding.elapsed += dt;
        p.boardingProgress = clamp(s.boarding.elapsed / Math.max(0.01, candidate.loadTime), 0, 1);
        if (s.boarding.elapsed >= candidate.loadTime) {
          p.boardingProgress = 1;
          completeBoarding(g);
        }
      }
    } else if (s.boarding) {
      s.boarding.elapsed = Math.max(0, s.boarding.elapsed - dt * c.BoardingDecayRate);
      p.boardingProgress = clamp(s.boarding.elapsed / Math.max(0.01, s.boarding.pickup.loadTime), 0, 1);
      if (s.boarding.elapsed <= 0) { s.boarding = null; p.boardingProgress = 0; }
    } else {
      p.boardingProgress = 0;
    }
  }
}

function updatePanic(g, dt) {
  const c = cfg(g);
  const s = g._city;
  const p = ensurePlayerCar(g);
  let panic = Number.isFinite(s.panic) ? s.panic : 0;
  panic = Math.max(0, panic - c.PanicDecayPerSec * dt);
  if (p.drifting && s.activeFare) {
    const driftPanicMult = hasSkill(g, 'velvet_suspension') ? 0.5 : 1;
    panic = Math.min(100, panic + c.PanicDriftGain * dt * 0.25 * driftPanicMult);
    s.styleTip = (s.styleTip || 0) + dt * 8;
  }
  if (s.panicSpike) { panic = Math.min(100, panic + s.panicSpike); s.panicSpike = 0; }
  if (!s.activeFare) panic = Math.max(0, panic - c.PanicDecayPerSec * dt * 0.5);
  panic = clamp(panic, 0, 100);
  const hp = Number.isFinite(p.hp) ? p.hp : 100;
  if (p.vehicle === 4 && s.activeFare?.archetype === 'vip' && hp >= 40) {
    panic = Math.min(90, panic);
  }
  s.panic = panic;
  p.panic = s.panic;

  if (s.activeFare && s.panic >= 100) {
    g.notice('Passenger bailed out!', 'passenger_bailout');
    p.surgeStreak = 0;
    p.fareCrashed = true;
    clearPlayerFare(g, false);
    s.panic = 35;
  }
}

export function applyCrash(g, severity = 1) {
  if (!g || !g._city) return;
  const c = cfg(g);
  const s = g._city;
  if (s.phase !== 'active') return;
  const p = ensurePlayerCar(g);
  const hadArmor = !!(p.armor || s.hasArmor || hasSkill(g, 'armor_plating'));
  const velvetLight = hasSkill(g, 'velvet_suspension') && severity < 1.3;
  const panicScale = clamp(severity, 0.2, 4) * (hadArmor ? 0.75 : 1) * (velvetLight ? 0.5 : 1);
  s.panicSpike = (s.panicSpike || 0) + c.PanicCrashGain * panicScale;
  const dmg = Math.round(6 * clamp(severity, 0.2, 4));
  const actualDmg = hadArmor ? Math.max(1, Math.round(dmg * 0.75)) : dmg;
  if (Number.isFinite(p.hp)) p.hp = clamp(p.hp - actualDmg, 0, 100);
  p.fareCrashed = true;
  p.surgeStreak = 0;
  addCityHeat(g, 15);
  g.notice('Crash!', 'crash');
  if (p.hp <= 0) {
    p.hp = 100;
    g.score = Math.max(0, (g.score || 0) - 50);
    g.cash = g.score;
    g.total = Math.max(0, (g.total || 0));
    p.trunkFares = [];
    clearPlayerFare(g, false);
    const spawn = nearestIntersection(g, 0, 0);
    p.x = spawn.x; p.z = spawn.z; p.speed = 0;
    g.notice('Wrecked! Tow to depot (-$50)', 'crash');
  }
}

export function spawnMetroInterceptor(g) {
  if (!g?._city || g.mode === 'online') return null;
  const existing = (g.cars || []).find(c => c && c.isInterceptor);
  if (existing) return existing;
  const p = ensurePlayerCar(g);
  const spec = RIVAL_SPECS[3];
  const car = {
    x: p.x + 28,
    z: p.z - 28,
    yaw: 0,
    speed: 0,
    hp: spec.hp,
    maxHp: spec.hp,
    boost: 0,
    drifting: false,
    vehicle: 0,
    kind: 'rival',
    archetype: 3,
    isInterceptor: true,
    speedScale: spec.speedScale,
    ramDmgMult: spec.ramDmgMult,
    empCd: 2.0,
    color: spec.color,
    stunTimer: 0,
    lastAttacker: null,
    lastAttackTime: 0,
    _ramCooldown: 0,
    ai: { state: 'seek_pickup', target: null, route: [], routeIndex: 0, boarding: 0, settle: 0, fare: null, pickupId: null },
  };
  g.cars.push(car);
  g.notice?.('METRO INTERCEPTOR INBOUND!', 'warning');
  return car;
}

export function addCityHeat(g, amount) {
  if (!g?._city || g.mode === 'online') return;
  const s = g._city;
  if ((g.shift || 1) < 2 && (s.currentDistrict | 0) === 0) return;
  s.heat = clamp((s.heat || 0) + Math.max(0, Number(amount) || 0), 0, 100);
  g.heat = s.heat;
  if (s.heat >= 100 && (s.interceptorCd || 0) <= 0) {
    spawnMetroInterceptor(g);
    s.interceptorCd = 20;
  }
}

export function tryConsumeAutoFlare(g) {
  const p = g?.player;
  if (p && hasSkill(g, 'auto_flare') && p.autoFlare) {
    p.autoFlare = false;
    g.notice?.('AUTO-FLARE!', 'warning');
    return true;
  }
  return false;
}

function computeRepairCost(g, hp) {
  const c = cfg(g);
  const p = ensurePlayerCar(g);
  const missing = Math.max(0, 100 - clamp(Number.isFinite(hp) ? hp : 100, 0, 100));
  const raw = Math.min(c.RepairMaxCost, c.RepairBaseFee + missing * c.RepairPerHp);
  const mult = (p.vehicle === 5 ? 0.5 : 1) * (hasSkill(g, 'turbo_bay_pass') ? 0.5 : 1);
  return Math.max(10, Math.round(raw * mult));
}

function updateRepairShop(g, dt) {
  const c = cfg(g);
  const s = g._city;
  const shop = s.repairShop;
  const p = ensurePlayerCar(g);
  if (!shop) return;
  if (!s.repair.active) {
    const nearest = g.config.shops.reduce((a,b)=>dist2(p.x,p.z,a.x,a.z)<dist2(p.x,p.z,b.x,b.z)?a:b,shop);
    shop.x=nearest.x;shop.z=nearest.z;
  }
  const near = dist2(p.x, p.z, shop.x, shop.z) <= shop.radius;
  const speed = currentPlayerSpeed(g);
  const hp = Number.isFinite(p.hp) ? p.hp : 100;
  const needsRepair = hp < 100;
  const needsAmmo = !!(p.weapon && Number.isFinite(p.weapon.maxAmmo) && p.weapon.ammo < p.weapon.maxAmmo);
  const totalCost = (needsRepair ? computeRepairCost(g, hp) : 0) + (needsAmmo ? 60 : 0);
  const canAfford = (g.cash || 0) >= totalCost;
  const blockedByPassenger = !!s.activeFare;
  const repairDur = getRepairDuration(g);

  shop.busy = !!s.repair.active;
  shop.progress = s.repair.active ? clamp(s.repair.elapsed / repairDur, 0, 1) : 0;
  shop.cost = totalCost;

  if (s.repair.active) {
    if (!near || speed > c.RepairStopSpeed + 0.1 || s.activeFare) {
      s.repair.active = false; s.repair.elapsed = 0; s.repair.cost = 0;
      g.notice(s.activeFare ? 'Drop off passenger first' : 'Repair cancelled', 'repair_denied');
      return;
    }
    s.repair.elapsed += dt;
    shop.progress = clamp(s.repair.elapsed / repairDur, 0, 1);
    if (s.repair.elapsed >= repairDur) {
      const cost = s.repair.cost;
      if ((g.cash || 0) >= cost && (needsRepair || needsAmmo)) {
        g.cash -= cost;
        g.score = g.cash;
        if (needsRepair) p.hp = 100;
        if (needsAmmo && p.weapon) p.weapon.ammo = p.weapon.maxAmmo;
        g.notice(needsRepair && needsAmmo ? `Repaired & Reloaded -$${cost}` : needsAmmo ? `Ammo reloaded -$${cost}` : `Repaired -$${cost}`, 'repair_done');
      } else {
        g.notice('Repair denied', 'repair_denied');
      }
      s.repair.active = false; s.repair.elapsed = 0; s.repair.cost = 0;
      shop.progress = 0; shop.busy = false;
    }
    return;
  }

  const wantsRepair = !!(g.input && (g.input.repair || g.input.interact));
  if (near && speed <= c.RepairStopSpeed) {
    if (!needsRepair && !needsAmmo) {
      // no-op
    } else if (blockedByPassenger) {
      if (wantsRepair) g.notice('Drop off passenger first', 'repair_denied');
    } else if (!canAfford) {
      if (wantsRepair) g.notice(`Need $${shop.cost} for pit stop`, 'repair_denied');
    } else if (wantsRepair || hp < 35) {
      s.repair.active = true;
      s.repair.elapsed = 0;
      s.repair.cost = totalCost;
      g.notice(`Pit stop... $${s.repair.cost}`, 'repair_start');
    }
  }
}

function applyArcadePickup(g, it) {
  const p = ensurePlayerCar(g);
  const ammoMult = hasSkill(g, 'overclocked_ordnance') ? 1.5 : 1;
  switch (it.kind) {
    case 'nitro':
      p.boost = clamp((Number(p.boost) || 0) + 0.5, 0, 1);
      p.nitroCharges = (p.nitroCharges || 0) + 1;
      g.notice('Nitro pickup', 'pickup_item');
      break;
    case 'armor':
      p.armor = true;
      g._city.hasArmor = true;
      g.notice('Armor plating', 'pickup_item');
      break;
    case 'radar':
      g._city.hasRadar = true;
      g.notice('Fare radar online', 'pickup_item');
      break;
    case 'cash':
      g.score = (g.score || 0) + (it.amount || 100);
      g.cash = g.score;
      g.total = (g.total || 0) + (it.amount || 100);
      g.notice(`Cash +$${it.amount || 100}`, 'pickup_item');
      break;
    case 'weapon':
      p.weapon = { type: pick(g, ['rocket', 'assault']), ammo: Math.ceil(6 * ammoMult) };
      g.notice(`Weapon: ${p.weapon.type}`, 'pickup_item');
      break;
    case 'emp_shunt':
      p.weapon = { type: 'emp_shunt', ammo: Math.ceil(1 * ammoMult) };
      g.notice('EMP SHUNT ARMED', 'pickup_item');
      break;
    default:
      g.notice('Pickup', 'pickup_item');
  }
}

function updateCratesAndArcade(g, dt) {
  const s = g._city;
  const p = ensurePlayerCar(g);
  const c = cfg(g);
  const stepDt = Math.max(0, Number(dt) || 0);
  for (const crate of s.crates) {
    if (!crate.active) continue;
    const d = dist2(p.x, p.z, crate.x, crate.z);
    const fast = currentPlayerSpeed(g) > 8 || !!p.drifting || !!(g.input && g.input.fire);
    if (d < 2.8 && fast) {
      crate.active = false;
      crate.hp = 0;
      s.cratesBroken = (s.cratesBroken || 0) + 1;
      g.score = (g.score || 0) + (crate.reward || 25);
      g.cash = g.score;
      g.total = (g.total || 0) + (crate.reward || 25);
      g.notice(`Crate +$${crate.reward || 25}`, 'crate_break');
    }
  }
  for (const it of s.arcade) {
    if (!it.active) continue;
    if (dist2(p.x, p.z, it.x, it.z) > 3.0) continue;
    it.active = false;
    applyArcadePickup(g, it);
  }
  const prog = g.config?.progression || {};
  const baseBountyCash = prog.BountyCashReward || 125;
  const bountyBoost = prog.BountyNitrousBoost || 0.35;
  const baseBountyScrap = prog.BountyScrapReward || 25;
  const scannerMult = hasSkill(g, 'bounty_scanner') ? 1.5 : 1;
  const bountyCash = Math.round(baseBountyCash * scannerMult);
  const bountyScrap = Math.round(baseBountyScrap * scannerMult);
  for (const b of (s.bounties || [])) {
    if (!b.active) continue;
    b.ttl -= stepDt;
    if (b.ttl <= 0) {
      b.active = false;
      continue;
    }
    const dx = p.x - b.x;
    const dz = p.z - b.z;
    const d = Math.hypot(dx, dz);
    if (d <= 5.5 && d > 0.01) {
      const pull = Math.min(d, 14 * stepDt);
      b.x += (dx / d) * pull;
      b.z += (dz / d) * pull;
    }
    const cd = Math.hypot(p.x - b.x, p.z - b.z);
    if (cd <= 4.5) {
      b.active = false;
      const effCash = b.cashOverride > 0 ? Math.round(b.cashOverride * scannerMult) : bountyCash;
      const effScrap = Math.round(baseBountyScrap * (b.scrapMult || 1) * scannerMult);
      g.score = (g.score || 0) + effCash;
      g.cash = g.score;
      g.total = (g.total || 0) + effCash;
      p.boost = Math.min(1, (p.boost || 0) + bountyBoost);
      s.bountiesCollected = (s.bountiesCollected || 0) + 1;
      s.scannerBonusScrap = (s.scannerBonusScrap || 0) + Math.max(0, effScrap - baseBountyScrap);
      if (b.bonusXp > 0) s.extraBonusXp = (s.extraBonusXp || 0) + b.bonusXp;
      g.notice(`Bounty +$${effCash} · +${effScrap} Scrap`, 'cash');
      const quota = c.WinningCashTarget + ((Math.max(1, g.shift || 1) - 1) * c.EndlessQuotaStep);
      if (g.mode !== 'online' && g.score >= quota) completeShift(g);
    }
  }
}

function rivalThink(g, r) {
  const s = g._city;
  const ai = r.ai;
  if (!ai) return;
  if (ai.state === 'seek_pickup' || (!ai.target && !ai.fare)) {
    let best = null;
    let bestScore = -Infinity;
    for (const p of s.pickups) {
      if (!p.active) continue;
      if (s.rivals().some(o => o !== r && o.ai && o.ai.pickupId === p.id)) continue;
      const d = dist2(r.x, r.z, p.pos.x, p.pos.z);
      const value = p.wealth === 'high' ? 350 : p.wealth === 'medium' ? 200 : 100;
      const score = value - d * 0.85;
      if (score > bestScore) { bestScore = score; best = p; }
    }
    if (best) {
      ai.state = 'to_pickup';
      ai.pickupId = best.id;
      ai.target = { x: best.pos.x, z: best.pos.z };
      ai.route = buildStreetRoute(g, { x: r.x, z: r.z }, ai.target);
      ai.routeIndex = 0;
    } else {
      ai.target = null;
      ai.route = [];
      ai.pickupId = null;
    }
  }
}

function rivalDrive(g, r, dt) {
  const c = cfg(g);
  const ai = r.ai;
  if (!ai || !ai.target) { r.speed = Math.max(0, (r.speed || 0) - dt * 10); return; }
  if (!ai.route || ai.route.length === 0) ai.route = buildStreetRoute(g, { x: r.x, z: r.z }, ai.target);
  let wp = ai.route[Math.min(ai.routeIndex, ai.route.length - 1)] || ai.target;
  let dx = wp.x - r.x;
  let dz = wp.z - r.z;
  let d = Math.hypot(dx, dz);
  while (d < 2.5 && ai.routeIndex < ai.route.length - 1) {
    ai.routeIndex++;
    wp = ai.route[ai.routeIndex];
    dx = wp.x - r.x; dz = wp.z - r.z; d = Math.hypot(dx, dz);
  }
  if (d < 0.001) { r.speed = Math.max(0, (r.speed || 0) - dt * 12); return; }
  const desiredYaw = Math.atan2(dx, dz); // +Z forward, +yaw faces +X
  const yawDelta = angleNorm(desiredYaw - (r.yaw || 0));
  const maxTurn = dt * 2.4;
  r.yaw = angleNorm((r.yaw || 0) + clamp(yawDelta, -maxTurn, maxTurn));
  const turnSlow = 1 - clamp(Math.abs(yawDelta) / 1.2, 0, 0.6);
  const targetSpeed = ai.routeIndex === ai.route.length - 1 ? Math.min(c.RivalSpeed * turnSlow, Math.max(0, (d-1)*2)) : c.RivalSpeed * turnSlow;
  const accel = (targetSpeed > (r.speed || 0)) ? 10 : 16;
  r.speed = (r.speed || 0) + clamp(targetSpeed - (r.speed || 0), -accel * dt, accel * dt);
  r.speed = clamp(r.speed, 0, c.RivalSpeed * 1.1);
  r.x += Math.sin(r.yaw) * r.speed * dt;
  r.z += Math.cos(r.yaw) * r.speed * dt;
}

function rivalInteract(g, r, dt) {
  const c = cfg(g);
  const s = g._city;
  const ai = r.ai;
  if (!ai) return;
  if (ai.state === 'to_pickup') {
    const pickup = s.pickups.find(p => p.id === ai.pickupId);
    if (!pickup) { ai.state = 'seek_pickup'; ai.target = null; ai.pickupId = null; ai.boarding = 0; return; }
    const d = dist2(r.x, r.z, pickup.pos.x, pickup.pos.z);
    if (d <= c.RivalPickupRadius && Math.abs(r.speed || 0) < 2.0) {
      ai.boarding += dt;
      if (ai.boarding >= pickup.loadTime) {
        s.pickups = s.pickups.filter(p => p.id !== pickup.id);
        ai.fare = { ...pickup };
        const destPos = pickDestination(g, pickup.pos, pickup.distance, [
          ...s.pickups.map(p => p.pos),
          ...Object.values(s.dropoffs).map(d2 => d2 && d2.pos),
        ]);
        ai.target = { x: destPos.x, z: destPos.z };
        ai.route = buildStreetRoute(g, { x: r.x, z: r.z }, ai.target);
        ai.routeIndex = 0;
        ai.state = 'to_dropoff';
        ai.boarding = 0;
        ai.pickupId = null;
        if (s.boarding && s.boarding.pickup && s.boarding.pickup.id === pickup.id) {
          s.boarding = null;
          ensurePlayerCar(g).boardingProgress = 0;
          g.notice('Rival stole your fare!', 'rival_steal');
        }
        spawnPickupZones(g);
        syncPickupItems(g);
      }
    } else {
      ai.boarding = Math.max(0, ai.boarding - dt * 2);
      ai.target = { x: pickup.pos.x, z: pickup.pos.z };
    }
  } else if (ai.state === 'to_dropoff' && ai.fare && ai.target) {
    const d = dist2(r.x, r.z, ai.target.x, ai.target.z);
    if (d <= c.RivalDropoffRadius && Math.abs(r.speed || 0) < c.DropoffSettleSpeed) {
      ai.settle += dt;
      if (ai.settle >= c.DropoffSettleSeconds) {
        r.score = (r.score || 0) + computePayout(g, ai.fare, 0, 0).finalPayout;
        ai.fare = null;
        ai.target = null;
        ai.route = [];
        ai.routeIndex = 0;
        ai.state = 'seek_pickup';
        ai.settle = 0;
      }
    } else {
      ai.settle = 0;
    }
  }
}

export function recordBrawl(g) {
  if (!g?._city?.activeFare) return;
  const maxBrawl = g.config?.progression?.ThrillBrawlMaxEvents || 5;
  g._city.brawlEvents = Math.min(maxBrawl, (g._city.brawlEvents || 0) + 1);
}

export function damageRival(g, r, amount, attacker) {
  if (!r) return;
  if (!g?._city || r.kind !== 'rival') {
    r.hp = Math.max(0, (r.hp ?? 100) - amount);
    return;
  }
  const s = g._city;
  r.lastAttacker = attacker ?? null;
  r.lastAttackTime = g.time || 0;
  r.hp = Math.max(0, (r.hp ?? 100) - amount);
  if (r.hp <= 0) {
    const wreckX = r.x;
    const wreckZ = r.z;
    const stolenFare = r.ai?.fare || null;
    const spec = RIVAL_SPECS[r.archetype | 0] || RIVAL_SPECS[0];
    const isInterceptor = !!r.isInterceptor;
    const bounty = {
      kind: 'bounty', x: wreckX, z: wreckZ, active: true, ttl: 15,
      cashOverride: isInterceptor ? 250 : Math.round((g.config?.progression?.BountyCashReward || 125) * spec.cashMult),
      scrapMult: spec.scrapMult,
      bonusXp: isInterceptor ? 150 : 0,
      isInterceptor,
    };
    s.bounties.push(bounty);
    g.items.push(bounty);
    if (r.archetype === 2) {
      s.tech = (s.tech || 0) + 15;
      const wep = { x: wreckX + 2.0, z: wreckZ - 2.0, kind: 'weapon', active: true, amount: 1 };
      s.arcade.push(wep);
      g.items.push(wep);
    }
    if (isInterceptor) {
      s.tech = (s.tech || 0) + 30;
    }
    if (stolenFare) {
      s.pickups.push({
        id: ++s.pickupSerial,
        pos: { x: wreckX + 2.5, z: wreckZ + 2.5 },
        active: true,
        wealth: stolenFare.wealth === 'low' ? 'medium' : stolenFare.wealth,
        archetype: stolenFare.archetype,
        distance: stolenFare.distance,
        groupSize: stolenFare.groupSize,
        maxDamage: stolenFare.maxDamage,
        loadTime: 0.8,
        rescued: true,
      });
      syncPickupItems(g);
    }
    s.rivalsWrecked = (s.rivalsWrecked || 0) + 1;
    recordBrawl(g);
    if (isInterceptor) {
      s.interceptorsWrecked = (s.interceptorsWrecked || 0) + 1;
      s.heat = 0;
      g.heat = 0;
      g.cars = g.cars.filter(c => c !== r);
      g.notice('INTERCEPTOR WRECKED! HEAT CLEARED', 'crash');
      return;
    }
    addCityHeat(g, 40);
    const spawnSlot = Math.max(1, s.rivals().indexOf(r) + 1);
    const spawn = pickSpawnIntersection(g, spawnSlot);
    r.x = spawn.x;
    r.z = spawn.z;
    r.hp = r.maxHp || spec.hp;
    r.speed = 0;
    r.stunTimer = 4.0;
    if (r.ai) {
      r.ai.fare = null;
      r.ai.boarding = 0;
      r.ai.settle = 0;
      r.ai.state = 'seek_pickup';
      r.ai.pickupId = null;
      r.ai.target = null;
      r.ai.route = [];
      r.ai.routeIndex = 0;
    }
    g.notice('RIVAL WRECKED! BOUNTY DROPPED', 'crash');
  }
}

function updateRivals(g, dt) {
  const s = g._city;
  const p = ensurePlayerCar(g);
  const rivals = s.rivals();
  if (Array.isArray(s.hazards) && s.hazards.length) {
    for (const h of s.hazards) {
      if (!h.active) continue;
      h.ttl -= dt;
      if (h.ttl <= 0) { h.active = false; continue; }
      for (const r of rivals) {
        if (h.hit?.has(r)) continue;
        if (dist2(r.x, r.z, h.x, h.z) <= (h.radius || 3.2)) {
          h.hit?.add(r);
          r.stunTimer = Math.max(r.stunTimer || 0, 2.2);
          r.speed = (r.speed || 0) * 0.25;
          damageRival(g, r, h.dmg || 20, 'player');
          g.notice?.('Oil spin!', 'near');
        }
      }
    }
    s.hazards = s.hazards.filter(h => h.active);
  }
  for (const r of rivals) {
    r._ramCooldown = Math.max(0, (r._ramCooldown || 0) - dt);
    if ((r.stunTimer || 0) > 0) {
      r.stunTimer = Math.max(0, r.stunTimer - dt);
      r.speed = (r.speed || 0) * Math.max(0, 1 - 5 * dt);
      continue;
    }
    const arch = r.archetype | 0;
    if (arch === 1 || r.isInterceptor) {
      // Enforcer / Metro Interceptor actively chase the player
      if (r.ai) {
        r.ai.target = { x: p.x, z: p.z };
        r.ai.route = [{ x: p.x, z: p.z }];
        r.ai.routeIndex = 0;
      }
      rivalDrive(g, r, dt);
      if (r.isInterceptor) {
        r.empCd = Math.max(0, (r.empCd || 0) - dt);
        if (dist2(r.x, r.z, p.x, p.z) < 8 && r.empCd <= 0) {
          r.empCd = 5.0;
          if (!tryConsumeAutoFlare(g)) {
            p.empSlowTimer = Math.max(p.empSlowTimer || 0, 1.5);
            g.notice?.('EMP SLOWED!', 'warning');
          }
        }
      }
    } else {
      rivalThink(g, r);
      rivalDrive(g, r, dt);
      rivalInteract(g, r, dt);
      if (arch === 2) {
        // Gunner fires periodically when within range
        r.gunnerCd = Math.max(0, (r.gunnerCd || 0) - dt);
        if (r.gunnerCd <= 0 && dist2(r.x, r.z, p.x, p.z) < 35) {
          r.gunnerCd = 3.5;
          if (!tryConsumeAutoFlare(g)) {
            applyCrash(g, 0.7);
            g.notice?.('GUNNER HIT!', 'crash');
          }
        }
      }
    }
  }

  // Rival-vs-player collision (simple circle push + ram/panic/damage).
  const hasRammingPlow = hasSkill(g, 'ramming_plow');
  const steelBumper = p.vehicle === 1;
  for (const r of rivals) {
    let d = dist2(p.x, p.z, r.x, r.z);
    const speed = Math.abs(p.speed || 0);
    const boosting = !!(p.boosting || (p.boost > 0 && g.input?.boost));
    let ramTriggered = false;
    if (d < 2.8 && speed > 14 && (boosting || p.drifting) && !(r._ramCooldown > 0)) {
      ramTriggered = true;
      r._ramCooldown = 0.75;
      const baseRam = (boosting && hasRammingPlow) ? 35 : 30;
      const totalRamDmg = baseRam + (steelBumper ? 10 : 0);
      if (d > 0.001) {
        const kx = (r.x - p.x) / d;
        const kz = (r.z - p.z) / d;
        const kb = steelBumper ? 3.0 : 2.0;
        r.x += kx * kb;
        r.z += kz * kb;
      }
      if (boosting && hasRammingPlow) {
        r.stunTimer = Math.max(r.stunTimer || 0, 1.4);
      }
      damageRival(g, r, totalRamDmg, 'player');
      recordBrawl(g);
      d = dist2(p.x, p.z, r.x, r.z);
    }
    const minD = 2.1;
    if (d > 0.0001 && d < minD) {
      const nx = (p.x - r.x) / d;
      const nz = (p.z - r.z) / d;
      const push = (minD - d) * 0.5;
      p.x += nx * push; p.z += nz * push;
      r.x -= nx * push; r.z -= nz * push;
      const rel = Math.abs((p.speed || 0) - (r.speed || 0));
      if (rel > 4) {
        if (p.cooldown > 0) continue;
        p.cooldown = 0.75;
        const archMult = r.ramDmgMult || 1.0;
        const crashSev = clamp(rel / 10, 0.3, 1.5) * archMult * (ramTriggered && hasRammingPlow ? 0.5 : 1);
        applyCrash(g, crashSev);
        g.notice('Rival hit!', 'crash');
      }
    }
  }
}

function updateCountdownAndTimer(g, dt) {
  const s = g._city;
  if (s.phase === 'countdown') {
    s.countdown = Math.max(0, s.countdown - dt);
    if (s.countdown <= 0) {
      s.phase = 'active';
      g.notice('GO!', 'countdown');
    }
    return;
  }
  if (s.phase !== 'active') return;
  s.timeRemaining = Math.max(0, s.timeRemaining - dt);
  if (s.timeRemaining <= 0) {
    if ((g.score || 0) >= (g.quota || 0)) completeShift(g);
    else failShift(g);
  }
}

export function tickCity(g, dt) {
  if (!g || !g._city) return;
  const step = clamp(Number(dt) || 0, 0, 0.05);
  if (step <= 0) { syncDerived(g); return; }
  g.time = (g.time || 0) + step;

  updateCountdownAndTimer(g, step);

  if (g._city.phase === 'active') {
    const p = ensurePlayerCar(g);
    const dims = g?.config?.districts || {};
    const dIdx = classifyDistrict(p.x, p.z, dims.maxHalfX || 180, dims.maxHalfZ || 180);
    if (dIdx !== g._city.currentDistrict) {
      g._city.currentDistrict = dIdx;
      g.currentDistrict = dIdx;
      g.notice?.(`ENTERING ${(DISTRICT_NAMES[dIdx] || '').toUpperCase()}`, 'near');
    }
    g._city.heat = Math.max(0, (g._city.heat || 0) - 4 * step);
    g.heat = g._city.heat;
    g._city.interceptorCd = Math.max(0, (g._city.interceptorCd || 0) - step);
    updatePlayerBoardingAndDropoff(g, step);
    updatePanic(g, step);
    updateRepairShop(g, step);
    updateCratesAndArcade(g, step);
    updateRivals(g, step);
  } else {
    g._city.panic = Math.max(0, (g._city.panic || 0) - step * 2);
  }

  if (g._city.repairShop) {
    upsertItem(g, {
      x: g._city.repairShop.x, z: g._city.repairShop.z, kind: 'repair_shop', active: true,
      radius: g._city.repairShop.radius, busy: !!g._city.repair.active,
      progress: g._city.repair.active ? clamp(g._city.repair.elapsed / getRepairDuration(g), 0, 1) : 0,
      cost: computeRepairCost(g, (ensurePlayerCar(g).hp ?? 100)),
      label: 'REPAIR',
    });
  }

  syncPickupItems(g);
  syncDerived(g);
}

export default {
  initCity, tickCity, applyCrash, damageRival, recordBrawl, tryConsumeAutoFlare,
  classifyDistrict, districtBonusRate, pickRivalArchetype, addCityHeat, spawnMetroInterceptor,
};
