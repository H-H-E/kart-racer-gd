# Stage 03: Dispatcher Permits, City Districts, Highway Sectors & Rival Factions

- **Stage ID:** `STAGE_03`
- **Target Loop Edges Closed:**
  - `Hours`: `Level Up ──("Unlocks")──► New Tradeskills ──("Drives you to")──► New Locations ──► New Enemies ──► Minutes`
- **Prerequisite Stages:** [Stage 01](./STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md), [Stage 02](./STAGE_02_PIT_STOP_SKILLS_AND_CAB_PERKS.md) (`SchemaVersion == 3`)
- **Suggested Scoped Branch:** `codex/loop-stage-03-permits-districts-rivals`
- **Save Schema Bump:** `v3 → v4`
- **Estimated Files Touched:** ~17 files (3 new C#, 1 new Godot smoke test, ~13 edited across C#, WebBake, `web/core/`, `web/src/`, `web/test/`)

---

## 1. Goal & Player Experience

Right now, the entire city in `TrackBuilder` uses one flat pool of Rivals, one lighting transition per Shift (`Dusk → Midnight → Rain → Red Alert`), and radial distance only scales fare payout (`<90m / <185m / >185m`). Meanwhile, Endless Road loops a single visual highway biome with a single Pursuit Rival behavior.

After **Stage 03**:
1. **Tradeskills (`Dispatcher Permits`):** Ranking up unlocks **4 Dispatcher Permits** (`Downtown Standard`, `Waterfront Concierge`, `Night-Haul Contraband`, `Lockdown Interceptor`) purchasable once permanently with **Scrap**.
2. **Locations (`4 City Districts` + `4 Highway Sectors`):** The city partitions cleanly into **Downtown Core**, **Neon Harbor**, **Industrial Docks**, and **Lockdown Ringway** — each with distinct lighting/accent hues, street props, fare risk/payout bonuses, and unlocked Permit contracts. Endless Road transitions smoothly every `1,000 m` across 4 matching **Biome Sectors**!
3. **Enemies (`4 Distinct Rival Archetypes` + `Heat`):** Rivals are no longer identical clones. Players face fare-poaching **Hustlers**, ramming **Enforcers**, rocket-firing **Gunners**, and siren-blaring **Metro Interceptors** that hunt players who trigger high **City Heat**!

---

## 2. Locked Design & Tuning Tables

### 2.1 Dispatcher Permits (`modes/PermitCatalog.cs`)

| Permit ID | Name | Rank Req | Scrap Cost | Unlocked District | District Bonus & Effect |
| :--- | :--- | :---: | :---: | :--- | :--- |
| `permit_downtown` | **DOWNTOWN STANDARD** | `1` | `0` (Free) | `Downtown` (0) | Base fares (`1.0x`), standard crates, Hustler patrols |
| `permit_harbor` | **WATERFRONT CONCIERGE** | `3` | `120` | `Harbor` (1) | `+20%` cash on Harbor fares; unlocks high-VIP Harbor pickups; `+15%` drift speed & `1.2x` style tips on wet Harbor avenues |
| `permit_docks` | **NIGHT-HAUL CONTRABAND** | `5` | `220` | `Docks` (2) | `+25%` cash on Docks "Express" fares (`+35` bonus Scrap per Docks fare); spawns street jump ramps & crate clusters in Docks |
| `permit_ringway` | **LOCKDOWN INTERCEPTOR** | `7` | `350` | `Ringway` (3) | `+35%` cash on Ringway Rush fares; unlocks high-tier outer-loop pickups & extra Rocket/Special spawns; triggers Interceptor bounties |

*Note on navigation freedom:* Players can always **drive** into every quadrant (no invisible barriers). Holding a District's Permit unlocks its specialized high-payout `PickupZone`s (which otherwise spawn as basic Downtown fares with `"PERMIT REQ"` lock badges) and activates its bonus multipliers.

### 2.2 Deterministic District Partitioning (`modes/DistrictRules.cs`)

Given city grid extrema `maxHalfX = max(|xs|)` and `maxHalfZ = max(|zs|)` (in baseline `TrackBuilder`, ~`120 x 80` m):

```text
+-------------------------------------------------------------------+
|                        LOCKDOWN RINGWAY (3)                       |
|      (|x| >= 0.78 * maxHalfX  OR  |z| >= 0.78 * maxHalfZ)         |
|   +---------------------------+-------------------------------+   |
|   |                           |                               |   |
|   |      NEON HARBOR (1)      |      DOWNTOWN CORE (0)        |   |
|   |    (x < -0.15 * maxHalfX) |    (Central grid blocks)      |   |
|   |                           |                               |   |
|   |                           +-------------------------------+   |
|   |                           |    INDUSTRIAL DOCKS (2)       |   |
|   |                           | (x > 0.15*maxHalfX && z > 0)  |   |
+---+---------------------------+-------------------------------+---+
```

- **Priority order in `DistrictRules.Classify(float x, float z, float maxHalfX, float maxHalfZ)`:**
  1. If `Math.Abs(x) >= 0.78f * maxHalfX || Math.Abs(z) >= 0.78f * maxHalfZ` → `DistrictId.Ringway (3)`
  2. Else if `x < -0.15f * maxHalfX` → `DistrictId.Harbor (1)`
  3. Else if `x > 0.15f * maxHalfX && z > 0.0f` → `DistrictId.Docks (2)`
  4. Else → `DistrictId.Downtown (0)`
- **Streetlamp & Accent Palette per District (both `TrackBuilder.cs` and Web `view.js`/HUD banner):**
  - `Downtown`: Electric Gold / Magenta (`#f5c451` / `#ff2d7a`)
  - `Harbor`: Cyan / Seafoam (`#00f0ff` / `#38f9d7`)
  - `Docks`: Amber / Rust (`#ff8a1f` / `#ff4500`)
  - `Ringway`: Crimson / Violet (`#ff1e56` / `#a855f7`)

### 2.3 Endless Road Biome Sectors (`DistrictRules.SelectHighwaySector`)

Sector switches every `1,000 m` (`sector = ((int)(distanceMeters / 1000.0f)) % 4`):

| Sector | Distance Band | Name | Visual / Shader Tint | Gameplay Twist |
| :---: | :---: | :--- | :--- | :--- |
| `0` | `0–999 m` | **DOWNTOWN EXPRESSWAY** | Neon Dusk / Magenta edge lines | Standard traffic + Oil/Ramp hazards + `Hustler` rivals |
| `1` | `1,000–1,999 m` | **WATERFRONT CAUSEWAY** | Deep Teal water glow / Cyan rails | `+15%` drift speed & boost awards; dense `Boost` pickups; `Enforcer` flanks |
| `2` | `2,000–2,999 m` | **INDUSTRIAL VIADUCT** | Amber warning strips / Fire hazards | More `Ramp` & `FireStrip` hazards + Cargo obstacles; `+25%` Scrap from takedowns |
| `3` | `3,000–3,999 m` | **LOCKDOWN TUNNEL** | Crimson strobe rails / Low ambient | Dense high-speed traffic, `Gunner` / `Interceptor` pursuit rivals, `2.0x` score/XP rate |

*(Repeats every `4,000 m` with escalated traffic/skill!)*

### 2.4 Four Rival Archetypes & City Heat (`modes/RivalArchetypeRules.cs`)

| Archetype | Cab Model & Livery | Max HP | Speed Mult | AI Behavior | Loot / Bounty Multiplier |
| :--- | :--- | :---: | :---: | :--- | :--- |
| `Hustler` (0) | Sport Sedan (`#19dbe8` Cyan) | `80` | `1.12x` | Prioritizes highest-value pickup; flees away from player if hit or player is armed | `1.0x` (`$125` / `25 Scrap`) |
| `Enforcer` (1) | Luxury SUV (`#ff5a1f` Crimson-Orange) | `150` | `0.92x` | Ignores fares; targets player (`< 40m` or carrying fare), telegraphs ram (`0.75s` flashing roof bar), `1.4x` ram damage | `1.2x` Cash, **`2.0x` Scrap (`50`)** |
| `Gunner` (2) | Future Racer (`#f7cb53` Acid Gold) | `95` | `1.05x` | Circles `18–32 m` behind/beside player, fires Assault bursts (`10` dmg) or single Rockets (`3.5s` cooldown) | `1.2x` Cash, drops `Weapon` pickup at wreck site |
| `MetroInterceptor` (3) | Crown Victoria (`#111827` Black/White + Red/Blue roof flash) | `130` | `1.20x` | Spawns on Shift 3+ or Ringway when **Heat == 100**. Relentlessly chases player with siren; within `6m` for `2.0s` emits EMP slow pulse (`-35%` speed for `1.5s`) | **`$250` Cash, `+150 XP`, clears Heat to `0`** |

**Spawn Weight by Shift & District:**
- Shift 1 Downtown: `100% Hustler`.
- Shift 2 or Harbor: `60% Hustler / 40% Enforcer`.
- Shift 3+ or Docks: `30% Hustler / 40% Enforcer / 30% Gunner`.
- Ringway: `20% Hustler / 35% Enforcer / 45% Gunner`.

**City Heat System (`0..100`):**
- Only active in Shift 3+ OR inside `Ringway` when player holds `permit_ringway`.
- Gains: Fire weapon (`+25`), Hard crash into traffic/Rivals (`+15`), Wreck a Rival (`+40`).
- Decays: `-4.0 / sec` while not firing/crashing; drops to `0` upon wrecking a `MetroInterceptor` or starting a new Shift.
- At `Heat >= 100` (max 1 active Interceptor at a time, 20s cooldown after defeat): spawn 1 `MetroInterceptor` 45m behind player with `AudioManager.Cue.Warning` siren alert and HUD `"LOCKDOWN INTERCEPTOR INBOUND!"`.

---

## 3. Shared Pure-C#, WASM & `WebBake.cs` Data Contracts

### 3.1 New File: `modes/PermitCatalog.cs` (Pure C#, No `using Godot;`)

```csharp
using System;

public static class PermitCatalog
{
    public readonly record struct PermitDef(
        string Id,
        string Name,
        int DistrictIndex,
        int RequiredRank,
        int ScrapCost,
        float FareMultiplier,
        string Description);

    public static readonly PermitDef[] All =
    {
        new("permit_downtown", "DOWNTOWN STANDARD", 0, 1, 0, 1.00f, "Core metro fares and Hustler dispatch."),
        new("permit_harbor", "WATERFRONT CONCIERGE", 1, 3, 120, 1.20f, "+20% Neon Harbor fares, high-VIP rate, wet-drift bonus."),
        new("permit_docks", "NIGHT-HAUL CONTRABAND", 2, 5, 220, 1.25f, "+25% Industrial Docks express fares & ramp/crate routes."),
        new("permit_ringway", "LOCKDOWN INTERCEPTOR", 3, 7, 350, 1.35f, "+35% Ringway perimeter fares, heavy weapons & Interceptor bounties.")
    };

    public static PermitDef? Find(string id) { /* ... */ }
    public static PermitDef ForDistrict(int districtIndex) => All[Math.Clamp(districtIndex, 0, All.Length - 1)];
}
```

### 3.2 New File: `modes/DistrictRules.cs` (Pure C#, No `using Godot;`)

```csharp
using System;

public static class DistrictRules
{
    public enum DistrictId { Downtown = 0, Harbor = 1, Docks = 2, Ringway = 3 }

    public static readonly string[] DistrictNames = { "DOWNTOWN CORE", "NEON HARBOR", "INDUSTRIAL DOCKS", "LOCKDOWN RINGWAY" };

    public static DistrictId Classify(float x, float z, float maxHalfX, float maxHalfZ)
    {
        float hx = Math.Max(40f, maxHalfX);
        float hz = Math.Max(40f, maxHalfZ);
        if (Math.Abs(x) >= 0.78f * hx || Math.Abs(z) >= 0.78f * hz) return DistrictId.Ringway;
        if (x < -0.15f * hx) return DistrictId.Harbor;
        if (x > 0.15f * hx && z > 0f) return DistrictId.Docks;
        return DistrictId.Downtown;
    }

    public static int SelectHighwaySector(float distanceMeters)
        => ((int)Math.Max(0f, distanceMeters) / 1000) % 4;

    public static float DistrictFareMultiplier(int districtIndex, bool hasPermit)
    {
        if (!hasPermit && districtIndex > 0) return 1.0f;
        return PermitCatalog.ForDistrict(districtIndex).FareMultiplier;
    }
}
```

### 3.3 New File: `modes/RivalArchetypeRules.cs` (Pure C#, No `using Godot;`)

```csharp
public static class RivalArchetypeRules
{
    public enum RivalArchetype { Hustler = 0, Enforcer = 1, Gunner = 2, MetroInterceptor = 3 }

    public readonly record struct ArchetypeSpec(
        RivalArchetype Kind,
        string Label,
        int VehicleOption,
        int MaxHp,
        float SpeedScale,
        float RamDamageMultiplier,
        float ScrapMultiplier,
        bool ChasesPlayerOnly);

    public static readonly ArchetypeSpec[] All =
    {
        new(RivalArchetype.Hustler, "HUSTLER", 2, 80, 1.12f, 0.85f, 1.0f, false),
        new(RivalArchetype.Enforcer, "ENFORCER", 4, 150, 0.92f, 1.40f, 2.0f, true),
        new(RivalArchetype.Gunner, "GUNNER", 3, 95, 1.05f, 1.00f, 1.0f, false),
        new(RivalArchetype.MetroInterceptor, "INTERCEPTOR", 5, 130, 1.20f, 1.25f, 2.0f, true),
    };

    public static RivalArchetype PickForShiftAndDistrict(int shiftNumber, int districtIndex, float roll01)
    {
        if (districtIndex == 3)
            return roll01 < 0.20f ? RivalArchetype.Hustler : roll01 < 0.55f ? RivalArchetype.Enforcer : RivalArchetype.Gunner;
        if (shiftNumber >= 3 || districtIndex == 2)
            return roll01 < 0.30f ? RivalArchetype.Hustler : roll01 < 0.70f ? RivalArchetype.Enforcer : RivalArchetype.Gunner;
        if (shiftNumber == 2 || districtIndex == 1)
            return roll01 < 0.60f ? RivalArchetype.Hustler : RivalArchetype.Enforcer;
        return RivalArchetype.Hustler;
    }
}
```

### 3.4 `web/core/TaxiCore.csproj`, `Program.cs`, `WebBake.cs` & Schema v4
- Add `PermitCatalog.cs`, `DistrictRules.cs`, `RivalArchetypeRules.cs` to `web/core/TaxiCore.csproj`.
- Add `[JSExport]` on `Program`:
  - `ClassifyDistrict(float x, float z, float maxHalfX, float maxHalfZ)` → `int`
  - `SelectHighwaySector(float distanceMeters)` → `int`
  - `DistrictBonusRate(int districtIndex, bool hasPermit)` → `float`
  - `PickRivalArchetype(int shift, int districtIndex, float roll)` → `int`
- Export in `WebBake.cs` `config.json`:
  - `permits = PermitCatalog.All`
  - `districts = new { names = DistrictRules.DistrictNames, maxHalfX = ..., maxHalfZ = ... }` (computed directly from `intersections`)
  - `rivalArchetypes = RivalArchetypeRules.All`
- **Save Schema v4 (`RunRecordData` + `localStorage['pain.taxi.v1'].records`):**
  - `SchemaVersion = 4`
  - `List<string> UnlockedPermits` (`["permit_downtown"]` default if empty/null)
  - `int[] DistrictFaresDelivered` (`new int[4]`)
  - `int LifetimeInterceptorsWrecked` (`0`)

---

## 4. Codebase Anchors to Read First

- [TrackBuilder.cs](../../TrackBuilder.cs) (lines 145–235, 610–940)
- [DistantSkyline.cs](../../DistantSkyline.cs) (lines 25–175)
- [modes/KartAIController.cs](../../modes/KartAIController.cs) (lines 1–220)
- [world/EndlessRoadChunk.cs](../../world/EndlessRoadChunk.cs) (lines 100–250)
- [world/EndlessRoadRival.cs](../../world/EndlessRoadRival.cs) (lines 1–200)
- [GameManager.cs](../../GameManager.cs) (lines 163–190, 590–648)
- [modes/TaxiMode.cs](../../modes/TaxiMode.cs) (lines 409–579)
- [PickupZone.cs](../../PickupZone.cs) (lines 105–150)
- [ui/RetroNeonCabShell.cs](../../ui/RetroNeonCabShell.cs) (lines 1240–1360)
- [web/src/city.js](../../web/src/city.js) · [web/src/road.js](../../web/src/road.js) · [web/src/scenery.js](../../web/src/scenery.js) · [web/src/view.js](../../web/src/view.js) · [web/src/main.js](../../web/src/main.js)

---

## 5. Step-by-Step Implementation Plan

### Phase A — Pure C# Permits, Districts, Archetypes & Bake
1. Write `modes/PermitCatalog.cs`, `modes/DistrictRules.cs`, `modes/RivalArchetypeRules.cs` (zero `using Godot;`).
2. Add to `web/core/TaxiCore.csproj`, add `[JSExport]` methods in `web/core/Program.cs`, and add `permits`, `districts`, `rivalArchetypes` to `WebBake.cs`.
3. Run `dotnet build kart_racer.sln --nologo --warnaserror`.

### Phase B — Godot Districts, Sectors, Factions & Heat
1. **Update `modes/RunRecordManager.cs`:** Add v4 migration (`UnlockedPermits`, `DistrictFaresDelivered`, `LifetimeInterceptorsWrecked`) + `TryUnlockPermit(string permitId)` validating Rank & deducting Scrap.
2. **District Partitioning (`TrackBuilder.cs`, `TaxiMode.cs`, `PickupZone.cs`):**
   - Compute `MaxHalfX` and `MaxHalfZ` in `TrackBuilder` from `IntersectionPositions`.
   - Tint streetlamp head batches / district marker pylons cleanly by `DistrictRules.Classify(...)` (do **not** increase draw calls beyond batched instancing!).
   - In `TaxiMode.SpawnSinglePickupZone()`, classify zone's district; tag `PickupZone.DistrictIndex`. If player owns the District's permit, elevate `VIP` / `Far` probability and apply `DistrictFareMultiplier` to `AwardFarePayout`; if player lacks the permit, show `LOCKED (REQ PERMIT)` badge in muted gray/amber (still pickupable at `1.0x` base or clearly flagged as uncertified!). Also spawn 2–3 street `EndlessRoadHazard` ramps in `Docks` when `permit_docks` is unlocked!
   - When player kart crosses into a new district, trigger a 2.5s HUD District Banner (`NEON HARBOR • +20% FARES`).
3. **Endless Road Biome Sectors (`EndlessRoadMode.cs`, `EndlessRoadChunk.cs`, `DistantSkyline.cs`):**
   - Track `CurrentSector` (`DistrictRules.SelectHighwaySector(DistanceMeters)`); emit `SectorChanged` event on transition (`0→1→2→3`).
   - Tint expressway rail/road shader uniform + hazard probabilities per sector (`Waterfront`: +boost pickups & +15% drift charge; `Viaduct`: +ramps & fire strips; `Lockdown`: dense traffic + `Gunner`/`Enforcer` pursuit AI).
4. **Rival Archetypes & Heat (`GameManager.cs`, `KartAIController.cs`, `TaxiMode.cs`):**
   - Add `RivalArchetype` property on `Kart.cs` / `KartAIController.cs`, using `RivalArchetypeRules` to pick archetype by Shift + District, set `MaxHealth`, `AISpeedScale`, `VehicleOption` (2, 4, 3, or 5), and distinctive label (`HUSTLER`, `ENFORCER`, `GUNNER`, `INTERCEPTOR`) + red/blue lightbar strobe on `MetroInterceptor`.
   - Implement `Enforcer` ram telegraph (`0.75s` flashing glow + `1.4x` ram), `Gunner` ranged engagement (`18–32m` weapon bursts with `3.5s` cooldown), and `CityHeat` (`0..100`) spawning 1 `MetroInterceptor` (`+$250` bounty + `+150 XP`, drops Heat to `0` on wreck).
5. **UI (`RetroNeonCabShell.cs`):**
   - Add a **DISPATCH PERMITS** panel accessible from Main Menu / Garage showing all 4 permits, Rank & Scrap gates, and `[CERTIFY PERMIT]` button.
   - Add compact District Badge + Heat meter pill (`HEAT 0%`) on gameplay HUD and expose `current_district`, `highway_sector`, `city_heat` in `ObserveHarnessState()`.

### Phase C — Three.js Web Edition Parity (`web/src/*`)
1. **`web/src/main.js`:** Migrate `pain.taxi.v1` to `schemaVersion: 4` (`permits: ['permit_downtown']`, `districtFares: [0,0,0,0]`, `interceptorsWrecked: 0`). Add **Permits** screen (`button('Permits', permitsMenu)`) showing Scrap balance and rank/scrap certification buttons.
2. **`web/src/city.js`:**
   - Use `forces.ClassifyDistrict` and `forces.DistrictBonusRate` on pickup spawns and fare payouts.
   - Tag spawned Rivals with `archetype` (`0..3`), `maxHp`, `speedScale`, `color` tint, and implement `Enforcer` player-chasing ram, `Gunner` projectile/hitscan shot (`3.5s` cooldown), and `g._city.heat` (`0..100`) spawning `MetroInterceptor` (`archetype: 3`).
   - Show District change banner via `g.notice('ENTERING ' + name, 'pickup_enter')` and district minimap quadrant tints on `#map` canvas.
3. **`web/src/road.js`, `web/src/scenery.js` & `web/src/view.js`:**
   - Track `g.sector = forces.SelectHighwaySector(g.distance)` and fire `g.notice` on sector transition.
   - Update `scenery.js` highway `edgeMat.color`, `roadMat.color`, `skyMat` uniforms cleanly per sector (`0..3`) and render `MetroInterceptor` red/blue roof flashers in `view.js` without allocating new geometries per frame.

### Phase D — Automated Tests
1. **New Godot Smoke Test `tests/permits_districts_rivals_smoke_test.gd`:**
   - Verifies `DistrictRules.Classify` maps all 4 quadrants/ringway deterministically, and `SelectHighwaySector` cycles `0..3` every `1000m`.
   - Verifies `RunRecordManager.TryUnlockPermit` enforces Rank & deducts Scrap cleanly and persists across save/load.
   - Spawns `Enforcer`, `Gunner`, and triggers `Heat >= 100` to spawn a `MetroInterceptor`; verifies wrecking `MetroInterceptor` clears Heat and spawns `$250` bounty + increments `LifetimeInterceptorsWrecked`.
2. **Update `web/test/game.test.js`:**
   - Assert `forces.ClassifyDistrict`, `forces.SelectHighwaySector`, `forces.DistrictBonusRate`, `forces.PickRivalArchetype`.
   - Assert city simulation builds `heat >= 100` on Shift 3+ and spawns a `MetroInterceptor` (`archetype === 3`), and highway crosses `1000m` into `sector === 1`.

---

## 6. Pitfalls, Invariants & Non-Goals

- **Trap 1 — `single_player_level_smoke_test.gd` Rival Mesh Checks (`lines 50–65`):**
  Read `tests/single_player_level_smoke_test.gd:50-65` carefully! In **Shift 1** (default solo start), `single_player_level_smoke_test.gd` asserts that Rivals `100` and `101` share the `NeonCabVisual` mesh (`VisualContainer/NeonCabVisual/NeonCabSource`) and have striped roof signs (`rival = true`). **Do not swap Shift 1 Downtown Rivals away from the Neon Cab visual!** Only spawn non-Neon-Cab Rival models (`Enforcer` SUV, `Gunner` Future Racer, `Interceptor` Crown Vic) starting in **Shift 2+** or in non-Downtown districts (`Harbor`, `Docks`, `Ringway`)! That keeps the existing baseline test 100% intact.
- **Trap 2 — Performance Budget on Draw Calls (`perf/budgets.json`):** Never replace batched streetlamp meshes with per-lamp individual `MeshInstance3D` nodes. Tint via batched `MultiMesh`/split district batch (`<= 4` batches total).
- **Trap 3 — `Enforcer`/`Gunner` in Web Online (`mode === 'online'`):** `rivals` stays `0` in PvP online rooms; new AI archetypes apply only when `g.rivals > 0`.
- **Non-Goals for Stage 03:** Multi-resource currency (`Neon Cells` / `Contraband Tech`) and Garage Chop-Shop crafting (Stage 04).

---

## 7. Verification Commands & Expected Outputs

```sh
dotnet build kart_racer.sln --nologo --warnaserror
"$GODOT" --headless --path . --script res://tests/permits_districts_rivals_smoke_test.gd
"$GODOT" --headless --path . --script res://tests/single_player_level_smoke_test.gd
pwsh -File ./tools/dev.ps1 test -GodotPath "$GODOT"
(cd web && npm run build && npm test && npm run smoke)
git diff --exit-code -- project.godot kart_racer.csproj global.json
```

---

## 8. Stage Definition of Done (DoD)

- [ ] `PermitCatalog.cs`, `DistrictRules.cs`, and `RivalArchetypeRules.cs` compiled into Godot and `TaxiCore.wasm` and baked into `config.json`.
- [ ] All 4 City Districts & 4 Endless Road Biome Sectors visually and mechanically distinct in Godot and Web without blowing draw-call budgets or GLB caps.
- [ ] All 4 Rival Archetypes (`Hustler`, `Enforcer`, `Gunner`, `MetroInterceptor`) + Heat system active in Shift 2+/3+ while keeping Shift 1 `single_player_level_smoke_test.gd` passing.
- [ ] Permits screen unlocks and persists in `SchemaVersion = 4` on both Godot and Web.
- [ ] `permits_districts_rivals_smoke_test.gd`, full Godot smoke suite, `npm test`, and `npm run smoke` pass cleanly.
- [ ] `docs/loop-roadmap/PROGRESS.md` updated and Stage 03 Handoff Report emitted.
