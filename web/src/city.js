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

function makeCustomer(g, pos) {
  const c = cfg(g);
  const d = dist2(pos.x, pos.z, 0, 0);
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
  return { distance, wealth, archetype, maxDamage, groupSize, loadTime, baseFare };
}

function computePayout(g, fare, panic, styleTip) {
  const c = cfg(g);
  let scoreYield = fare.baseFare * fare.groupSize;
  const cleanDrivingBonus = panic < c.CleanPanicThreshold ? Math.round(scoreYield * c.CleanBonusRate) : 0;
  let tip = styleTip || 0;
  const panicFactor = clamp(panic, 0, 100) / 100;
  const damagePenalty = Math.round(scoreYield * c.PanicPenaltyRate * panicFactor);
  if (fare.archetype === 'vip') scoreYield = Math.round(scoreYield * c.VipMultiplier);
  else if (fare.archetype === 'thrill') tip *= 2;
  const finalPayout = Math.max(10, Math.round(scoreYield + cleanDrivingBonus + tip - damagePenalty));
  return { baseFare: scoreYield, cleanDrivingBonus, styleTip: tip, panicDeduction: damagePenalty, finalPayout };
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
  const palettes = [0x3552ec, 0xef3856, 0x37d67a, 0xff8a00, 0x9a4dff, 0x00d4ff];
  return {
    x: spawn.x,
    z: spawn.z,
    yaw: 0,
    speed: 0,
    hp: 100,
    boost: 0,
    drifting: false,
    vehicle: 0,
    kind: 'rival',
    color: palettes[index % palettes.length],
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
  return pts[Math.min(slot, pts.length - 1)];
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
    g.items.push({
      x: p.pos.x, z: p.pos.z, kind: 'pickup_marker', active: true,
      pickupId: p.id, wealth: p.wealth, archetype: p.archetype, distance: p.distance,
      groupSize: p.groupSize, maxDamage: p.maxDamage, color: wealthColor(p.wealth),
      label: `${archetypeLabel(p.archetype, p.groupSize)} ${p.distance.toUpperCase()}`,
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
  upsertItem(g, { x: pos.x, z: pos.z, kind: 'repair_shop', active: true, radius: s.repairShop.radius, label: 'REPAIR' });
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
  s.boarding = null;
  s.settle = null;
  s.activeFare = null;
  s.panic = 0;
  s.styleTip = 0;
  s.repair = { active: false, elapsed: 0, cost: 0 };
  s.lastShiftCash = 0;
  s.pickupSerial = s.pickupSerial || 0;
  s.hasRadar = false;
  s.hasArmor = false;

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
    pickupSerial: 0,
    boarding: null,
    settle: null,
    activeFare: null,
    panic: 0,
    styleTip: 0,
    repairShop: null,
    repair: { active: false, elapsed: 0, cost: 0 },
    lastShiftCash: 0,
    hasRadar: false,
    hasArmor: false,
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
  const radar = !!g._city.hasRadar;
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
  if (s.activeFare || s.boarding) return;
  s.boarding = { pickup, elapsed: 0 };
  g.notice('Boarding passenger...', 'pickup_enter');
}

function completeBoarding(g) {
  const s = g._city;
  const b = s.boarding;
  if (!b) return;
  const pickup = b.pickup;
  s.boarding = null;
  s.pickups = s.pickups.filter(p => p.id !== pickup.id);
  const destPos = pickDestination(g, pickup.pos, pickup.distance, [
    ...s.pickups.map(p => p.pos),
    ...Object.values(s.dropoffs).map(d => d && d.pos),
  ]);
  const fare = { ...pickup };
  s.activeFare = fare;
  s.dropoffs.player = { pos: { x: destPos.x, z: destPos.z }, wealth: fare.wealth, owner: 'player' };
  ensurePlayerCar(g).passenger = { archetype: fare.archetype, groupSize: fare.groupSize };
  s.styleTip = 0;
  s.panic = clamp(s.panic, 0, 100);
  g.notice(`Passenger aboard (${fare.archetype})`, 'boarding_complete');
  spawnPickupZones(g);
  syncPickupItems(g);
}

function clearPlayerFare(g) {
  const s = g._city;
  s.activeFare = null;
  s.dropoffs.player = null;
  s.settle = null;
  s.boarding = null;
  const p = ensurePlayerCar(g);
  p.passenger = null;
  p.boardingProgress = 0;
  syncPickupItems(g);
}

function awardPlayerFare(g) {
  const s = g._city;
  if (!s.activeFare) return;
  const payout = computePayout(g, s.activeFare, s.panic, s.styleTip);
  g.score = (g.score || 0) + payout.finalPayout;
  g.cash = g.score;
  g.total = (g.total || 0) + payout.finalPayout;
  s.styleTip = 0;
  g.notice(`Fare +$${payout.finalPayout}`, 'fare_complete');
  clearPlayerFare(g);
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

  if (!s.activeFare) {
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
    panic = Math.min(100, panic + c.PanicDriftGain * dt * 0.25);
    s.styleTip = (s.styleTip || 0) + dt * 8;
  }
  if (s.panicSpike) { panic = Math.min(100, panic + s.panicSpike); s.panicSpike = 0; }
  if (!s.activeFare) panic = Math.max(0, panic - c.PanicDecayPerSec * dt * 0.5);
  s.panic = clamp(panic, 0, 100);
  p.panic = s.panic;

  if (s.activeFare && s.panic >= 100) {
    g.notice('Passenger bailed out!', 'passenger_bailout');
    clearPlayerFare(g);
    s.panic = 35;
  }
}

export function applyCrash(g, severity = 1) {
  if (!g || !g._city) return;
  const c = cfg(g);
  const s = g._city;
  if (s.phase !== 'active') return;
  s.panicSpike = (s.panicSpike || 0) + c.PanicCrashGain * clamp(severity, 0.2, 4);
  const p = ensurePlayerCar(g);
  const dmg = Math.round(6 * clamp(severity, 0.2, 4));
  const hadArmor = !!(p.armor || s.hasArmor);
  const actualDmg = hadArmor ? Math.max(1, Math.round(dmg * 0.75)) : dmg;
  if (Number.isFinite(p.hp)) p.hp = clamp(p.hp - actualDmg, 0, 100);
  g.notice('Crash!', 'crash');
  if (p.hp <= 0) {
    p.hp = 100;
    g.score = Math.max(0, (g.score || 0) - 50);
    g.cash = g.score;
    g.total = Math.max(0, (g.total || 0));
    clearPlayerFare(g);
    const spawn = nearestIntersection(g, 0, 0);
    p.x = spawn.x; p.z = spawn.z; p.speed = 0;
    g.notice('Wrecked! Tow to depot (-$50)', 'crash');
  }
}

function computeRepairCost(g, hp) {
  const c = cfg(g);
  const missing = Math.max(0, 100 - (Number.isFinite(hp) ? hp : 100));
  return Math.min(c.RepairMaxCost, c.RepairBaseFee + missing * c.RepairPerHp);
}

function updateRepairShop(g, dt) {
  const c = cfg(g);
  const s = g._city;
  const shop = s.repairShop;
  const p = ensurePlayerCar(g);
  if (!shop) return;
  const near = dist2(p.x, p.z, shop.x, shop.z) <= shop.radius;
  const speed = currentPlayerSpeed(g);
  const hp = Number.isFinite(p.hp) ? p.hp : 100;
  const needsRepair = hp < 100;
  const canAfford = (g.cash || 0) >= computeRepairCost(g, hp);
  const blockedByPassenger = !!s.activeFare;

  shop.busy = !!s.repair.active;
  shop.progress = s.repair.active ? clamp(s.repair.elapsed / c.RepairDuration, 0, 1) : 0;
  shop.cost = computeRepairCost(g, hp);

  if (s.repair.active) {
    if (!near || speed > c.RepairStopSpeed + 0.1 || s.activeFare) {
      s.repair.active = false; s.repair.elapsed = 0; s.repair.cost = 0;
      g.notice(s.activeFare ? 'Drop off passenger first' : 'Repair cancelled', 'repair_denied');
      return;
    }
    s.repair.elapsed += dt;
    shop.progress = clamp(s.repair.elapsed / c.RepairDuration, 0, 1);
    if (s.repair.elapsed >= c.RepairDuration) {
      const cost = s.repair.cost;
      if ((g.cash || 0) >= cost && (Number.isFinite(p.hp) ? p.hp : 100) < 100) {
        g.cash -= cost;
        g.score = g.cash;
        p.hp = 100;
        g.notice(`Repaired -$${cost}`, 'repair_done');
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
    if (!needsRepair) {
      // no-op
    } else if (blockedByPassenger) {
      if (wantsRepair) g.notice('Drop off passenger first', 'repair_denied');
    } else if (!canAfford) {
      if (wantsRepair) g.notice(`Need $${shop.cost} to repair`, 'repair_denied');
    } else if (wantsRepair || hp < 35) {
      s.repair.active = true;
      s.repair.elapsed = 0;
      s.repair.cost = computeRepairCost(g, hp);
      g.notice(`Repairing... $${s.repair.cost}`, 'repair_start');
    }
  }
}

function applyArcadePickup(g, it) {
  const p = ensurePlayerCar(g);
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
      p.weapon = { type: pick(g, ['rocket', 'assault']), ammo: 6 };
      g.notice(`Weapon: ${p.weapon.type}`, 'pickup_item');
      break;
    default:
      g.notice('Pickup', 'pickup_item');
  }
}

function updateCratesAndArcade(g) {
  const s = g._city;
  const p = ensurePlayerCar(g);
  for (const crate of s.crates) {
    if (!crate.active) continue;
    const d = dist2(p.x, p.z, crate.x, crate.z);
    const fast = currentPlayerSpeed(g) > 8 || !!p.drifting || !!(g.input && g.input.fire);
    if (d < 2.8 && fast) {
      crate.active = false;
      crate.hp = 0;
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

function updateRivals(g, dt) {
  const s = g._city;
  const rivals = s.rivals();
  for (const r of rivals) {
    rivalThink(g, r);
    rivalDrive(g, r, dt);
    rivalInteract(g, r, dt);
  }

  // Rival-vs-player collision (simple circle push + panic/damage).
  const p = ensurePlayerCar(g);
  for (const r of rivals) {
    const d = dist2(p.x, p.z, r.x, r.z);
    const minD = 2.1;
    if (d > 0.0001 && d < minD) {
      const nx = (p.x - r.x) / d;
      const nz = (p.z - r.z) / d;
      const push = (minD - d) * 0.5;
      p.x += nx * push; p.z += nz * push;
      r.x -= nx * push; r.z -= nz * push;
      const rel = Math.abs((p.speed || 0) - (r.speed || 0));
      if (rel > 4) {
        const prevHp = Number.isFinite(p.hp) ? p.hp : 100;
        applyCrash(g, clamp(rel / 10, 0.3, 1.5));
        // applyCrash may tow on lethal; don't double-apply beyond intended.
        if (p.hp > prevHp) p.hp = prevHp;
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
      progress: g._city.repair.active ? clamp(g._city.repair.elapsed / cfg(g).RepairDuration, 0, 1) : 0,
      cost: computeRepairCost(g, (ensurePlayerCar(g).hp ?? 100)),
      label: 'REPAIR',
    });
  }

  syncPickupItems(g);
  syncDerived(g);
}

export default { initCity, tickCity, applyCrash };
