# Stage 05: Dispatch Achievements, Rare Drops & Full-Fleet Cosmetics

- **Stage ID:** `STAGE_05`
- **Target Loop Edges Closed:**
  - `Days`: `Hours ──► Achievements ──("Change Up How you play")──► Hours`
  - `Days`: `Hours ──("Low Chance Unlockables Drive Replay")──► Cosmetics ──("Leads to showing off so you go back to play")──► Hours`
- **Prerequisite Stages:** [Stage 02](./STAGE_02_PIT_STOP_SKILLS_AND_CAB_PERKS.md), [Stage 03](./STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md), [Stage 04](./STAGE_04_RESOURCES_AND_CHOP_SHOP_CRAFTING.md) (`SchemaVersion == 5`)
- **Suggested Scoped Branch:** `codex/loop-stage-05-achievements-cosmetics`
- **Save Schema Bump:** `v5 → v6`
- **Estimated Files Touched:** ~18 files (3 new C#, 1 new Godot smoke test, ~14 edited across C#, `CrownShowroom.cs`, `WebBake.cs`, `web/core/`, `web/src/`, `web/test/`)

---

## 1. Goal & Player Experience

In `d6f804b`, there are **zero achievements**, and **only 1 cab** (`CROWN VICTORIA`) has customization (3 paints + roof sign toggle, all free from minute zero). Nothing pushes players to alter how they drive, and there are no rare drops to hunt or flex online.

After **Stage 05**:
1. **18 Achievements + 3 Rotating Daily Contracts ("Change up how you play"):** Challenges reward pacifist runs, zero-repair endurance, low-panic VIP driving, side-window flak brawling, and multi-district tours — unlocking resources, XP, and showcase cosmetics.
2. **Low-Chance Rare Drops:** **Golden Fares** (rare Shift 2+ pickups) and **Ace Rivals** (rare Shift 3+ / 1,500m highway rivals) trigger a **Cosmetic Drop Roll** with a fair **8-roll Pity Guarantee** so every replay hunt feels thrilling and never punishing.
3. **Full-Fleet Showroom & Online Flex ("Show off so you go back to play"):** Customize **all 6 cabs** across **5 slots** (`Paint`, `Topper`, `Underglow`, `Drift Trail`, `Driver Badge`), replicated to all peers in Godot ENet & Web PeerJS + a Post-Run **Showcase / Shareable Run Card**.

---

## 2. Locked Design & Tuning Tables

### 2.1 18 Achievements (`modes/AchievementCatalog.cs`)

| Category | ID | Title | Exact Unlock Predicate | Reward |
| :--- | :--- | :--- | :--- | :--- |
| **Precision** | `white_glove` | **WHITE-GLOVE SERVICE** | Deliver `3` `VIP` fares with `< 10%` panic in a single Endless Run | `+200 XP` + `badge:white_glove` |
| **Precision** | `zero_pit_ironman` | **ZERO-PIT IRONMAN** | Clear Shift `3` in one run with `0` RepairShop & `0` Pit Repair uses | `+300 XP, +80 Scrap` + `paint:matte_carbon` |
| **Precision** | `drift_king` | **NEON DRIFT KING** | Earn `>= $500` cumulative Drift Style Tips in a single Shift | `+200 XP` + `trail:magenta_smoke` |
| **Precision** | `speed_demon` | **FLAT-OUT EXPRESS** | Deliver a `Far` fare in `< 22.0s` from boarding | `+200 XP, +40 Neon` |
| **Precision** | `pacifist_highway` | **PACIFIST EXPRESSWAY** | Reach `2,500 m` in Endless Road with `0` collisions (`0` damage taken) | `+350 XP` + `badge:highway_ace` |
| **Combat** | `demolition_dispatch` | **NO-ROCKET WRECKER** | Wreck `3` Rivals in one Shift without firing a Rocket | `+250 XP` + `badge:enforcer_bane` |
| **Combat** | `bounty_hunter` | **STREET BOUNTY** | Collect `5` Rival Bounty Crates in a single Endless Run | `+200 XP, +75 Scrap` + `paint:hazard_stripe` |
| **Combat** | `cop_breaker` | **ABOVE THE LAW** | Wreck a `MetroInterceptor` | `+300 XP, +40 Tech` + `topper:interceptor_bar` |
| **Combat** | `window_justice` | **DRIVER-SIDE JUSTICE** | Score `3` Rival hits with `Side-Window Flak` in one Shift | `+200 XP, +50 Scrap` |
| **Combat** | `pack_wrecker` | **TRAFFIC PINBALL** | Trigger `2` rival-on-rival pack takedowns in one Endless Road run | `+250 XP` + `underglow:toxic_green` |
| **World** | `full_license` | **MASTER DISPATCHER** | Own all `4` Dispatcher Permits (`UnlockedPermits.Count == 4`) | `+400 XP, +100 Scrap` |
| **World** | `chop_shop_regular` | **CHOP-SHOP REGULAR** | Craft at least `3` different Chop-Shop weapons | `+300 XP, +50 Tech` + `paint:cyber_magenta` |
| **World** | `district_tour` | **ALL-CITY TOUR** | Deliver at least `1` fare in all `4` districts in a single Endless Run | `+300 XP, +60 Neon` |
| **World** | `golden_touch` | **GOLDEN TOUCH** | Deliver `3` Golden Fares lifetime | `+400 XP` + `badge:golden_cabby` |
| **Fleet** | `shift_five_legend` | **FIVE-SHIFT LEGEND** | Clear Shift `5` in a single Endless Run | `+500 XP` + `paint:gold_foil` |
| **Fleet** | `ten_k_express` | **10K NIGHT RUNNER** | Reach `10,000 m` in Endless / Daily Road | `+500 XP` + `underglow:amber` |
| **Fleet** | `cab_master` | **CERTIFIED ACE** | Reach Cab Mastery Level `5` on any vehicle | `+400 XP` + `underglow:cyan` |
| **Fleet** | `full_fleet` | **FULL MOTOR POOL** | Unlock all `6` cabs in the Garage | `+400 XP` + `topper:neon_fin` |

**3 Daily Contracts (seeded deterministically from `DailyRunSeed()`):**
Each UTC day picks 3 distinct templates from 6 contract types (`Deliver 6 Fares` → `+150 XP, +60 Scrap`; `Wreck 4 Rivals` → `+150 XP, +50 Neon`; `Drive 2,500 m Endless Road` → `+150 XP, +50 Scrap`; `Deliver 2 Harbor/Docks Fares` → `+180 XP, +45 Neon`; `Perform 15 Near-Misses` → `+150 XP, +40 Tech`; `Clear Shift 2` → `+220 XP, +1 Cosmetic Roll`). Completing all 3 Daily Contracts on the same day triggers **1 guaranteed Rare+ Cosmetic Roll**!

### 2.2 Full-Fleet Cosmetics (`modes/CosmeticCatalog.cs` — All 6 Cabs, 5 Slots)

| Slot | Item ID | Name | Color / Visual | Unlock Source |
| :--- | :--- | :--- | :--- | :--- |
| **Paint** | `taxi_yellow` | Taxi Yellow | `#f2b705` (Cab default) | Free Starter |
| **Paint** | `midnight_blue` | Midnight Blue | `#19263d` | Free Starter |
| **Paint** | `ivory` | Pearl Ivory | `#e9e5d6` | Free Starter |
| **Paint** | `cyber_magenta` | Cyber Magenta | `#ed297f` | `chop_shop_regular` Achievement |
| **Paint** | `hazard_stripe` | Hazard Amber | `#ff7a18` | `bounty_hunter` Achievement |
| **Paint** | `matte_carbon` | Matte Carbon | `#1c1e26` (metallic `0.2`, rough `0.85`) | `zero_pit_ironman` Achievement |
| **Paint** | `holo_chrome` | Holo Chrome | `#bfe9ff` (metallic `0.85`, rough `0.15`) | **Rare Drop** (or Cab Mastery Lv 5 token) |
| **Paint** | `gold_foil` | 24K Gold Foil | `#ffd84d` (metallic `0.88`, rough `0.18`) | **Ultra-Rare Drop** or `shift_five_legend` |
| **Topper** | `classic_taxi` | Classic TAXI Sign | Illuminated yellow taxi dome | Free Starter |
| **Topper** | `none` | Sleek Delete | No roof sign | Free Starter |
| **Topper** | `neon_fin` | Cyber Fin | Twin glowing cyan fins | `full_fleet` or Rank 4 |
| **Topper** | `interceptor_bar` | Interceptor Bar | Red/Blue strobe lightbar | `cop_breaker` Achievement |
| **Topper** | `holo_crown` | Holo Crown | Floating golden holographic crown | **Rare Drop** |
| **Underglow** | `none` | Stock Shadow | Off | Free Starter |
| **Underglow** | `cyan` | Cyan Pulse | `#00f0ff` | `cab_master` or Rank 2 |
| **Underglow** | `magenta` | Neon Rose | `#ff2d7a` | **Rare Drop** |
| **Underglow** | `amber` | Street Amber | `#ffb020` | `ten_k_express` Achievement |
| **Underglow** | `toxic_green` | Acid Lime | `#24ffa1` | `pack_wrecker` Achievement |
| **Underglow** | `prismatic` | Prismatic Shift | Smooth hue cycle | **Ultra-Rare Drop** |
| **DriftTrail** | `sparks` | Amber Sparks | `#ffd040` | Free Starter |
| **DriftTrail** | `cyan_plasma` | Cyan Plasma | `#35e7f2` | Rank 3 |
| **DriftTrail** | `magenta_smoke` | Magenta Burn | `#ff3b8d` | `drift_king` Achievement |
| **DriftTrail** | `nitro_blue` | Cobalt Jet | `#3b82f6` | **Rare Drop** (or Endless `4,000m`) |
| **DriftTrail** | `gold_confetti` | Gold Jackpot | `#ffe066` | **Ultra-Rare Drop** |
| **Badge** | `rookie_meter` | Meter Rookie | `[METER]` | Free Starter |
| **Badge** | `white_glove` | White-Glove | `[GLOVE]` | `white_glove` Achievement |
| **Badge** | `enforcer_bane` | Wrecking Crew | `[WRECK]` | `demolition_dispatch` Achievement |
| **Badge** | `highway_ace` | Highway Ghost | `[ACE]` | `pacifist_highway` Achievement |
| **Badge** | `golden_cabby` | Golden Cabby | `[CROWN]` | `golden_touch` Achievement |
| **Badge** | `syndicate_slayer` | Syndicate Slayer | `[BOSS]` | Stage 06 Co-op Raid Clear (placeholder locked until Stage 06) |

### 2.3 Low-Chance Drop Engine (`modes/LootRollRules.cs`)
- **Trigger Sources:**
  1. **Golden Fare:** `12%` chance per `PickupZone` spawn in Shift `2+` (`Gold` beacon + `"★ GOLDEN FARE"` label, `2.0x` cash payout, grants 1 Drop Roll on delivery).
  2. **Ace Rival:** `15%` chance on Rival spawn in Shift `3+` AND every `1,500 m` crossed in Endless Road (`gold` chassis tint, `+25%` speed/HP, grants 1 Drop Roll when wrecked).
  3. **Daily Contract Sweep:** Completing all 3 Daily Contracts grants 1 guaranteed Rare+ Drop Roll.
- **Drop Table Roll (deterministic from `seed + rollCounter`):**
  - Increment `CosmeticPityCounter`.
  - If `CosmeticPityCounter >= 8`, force **Guaranteed Unowned Rare/Ultra-Rare Cosmetic** (`Pity` resets to `0`).
  - Else roll `u ∈ [0, 1)`:
    - `u < 0.70`: **Resource Jackpot** (`+100 Scrap, +50 Neon`).
    - `0.70 <= u < 0.92`: **Rare Cosmetic** (`holo_chrome`, `holo_crown`, `magenta`, `nitro_blue` — resets pity to `0`).
    - `u >= 0.92`: **Ultra-Rare Cosmetic** (`gold_foil`, `prismatic`, `gold_confetti` — resets pity to `0`).
  - If rolled cosmetic is already owned, convert to **Duplicate Salvage** (`+150 Scrap, +100 XP`).

---

## 3. Shared Pure-C#, WASM & `WebBake.cs` Data Contracts

### 3.1 Three Pure C# Files (Zero `using Godot;`)
1. `modes/AchievementCatalog.cs`: `AchievementDef`, `All` (18 items), `DailyTemplate` (6 templates), `PickDailyContractIndices(int dailySeed)` returning 3 distinct template indices.
2. `modes/CosmeticCatalog.cs`: `CosmeticSlot` enum (`Paint, Topper, Underglow, DriftTrail, Badge`), `CosmeticDef`, `All`, `Find(id)`, `RandomDropPool(rarity)`.
3. `modes/LootRollRules.cs`: `DropOutcome` record (`Kind`: `"resource" | "cosmetic" | "duplicate"`, `CosmeticId`, `ScrapBonus`, `NeonBonus`, `XpBonus`, `NewPityCounter`), `Roll(int seed, int rollNonce, int pityCounter, IReadOnlyCollection<string> ownedCosmetics, bool guaranteeCosmetic = false)`, and `RollJson(...)`.

### 3.2 `web/core/TaxiCore.csproj`, `Program.cs`, `WebBake.cs` & Schema v6
- Add the 3 pure C# files to `TaxiCore.csproj`.
- Add `[JSExport]` on `Program`:
  - `RollCosmeticDropJson(int seed, int nonce, int pity, string ownedCsv, bool guaranteeCosmetic)`
  - `DailyContractsJson(int dailySeed)`
- Export in `WebBake.cs` `config.json`:
  - `achievements = new { all = AchievementCatalog.All, dailyTemplates = AchievementCatalog.DailyTemplates }`
  - `cosmetics = new { all = CosmeticCatalog.All, goldenFareChance = 0.12f, aceRivalChance = 0.15f, pityThreshold = 8 }`
- **Save Schema v6 (`RunRecordData` + `localStorage['pain.taxi.v1'].records`):**
  - `SchemaVersion = 6`
  - `List<string> UnlockedAchievements` (`new()`)
  - `int DailyContractSeed` (`0`)
  - `int[] DailyContractProgress` (`new int[3]`)
  - `bool DailyContractRewardClaimed` (`false`)
  - `List<string> UnlockedCosmetics` (`["taxi_yellow","midnight_blue","ivory","classic_taxi","none","sparks","rookie_meter"]`)
  - `int CosmeticPityCounter` (`0`)
  - `Dictionary<int, EquippedLoadout> EquippedCosmeticsByCab` (keys `0..5`)
  - `string EquippedBadgeId` (`"rookie_meter"`)
  - `int GoldenFaresDelivered` (`0`)
  - `int AceRivalsWrecked` (`0`)
  - Migration rule: migrate legacy `CrownPaintIndex` / `CrownRoofSignVisible` smoothly into `EquippedCosmeticsByCab[5]` without losing previous Crown Vic preferences!

---

## 4. Codebase Anchors to Read First

- [ui/CrownShowroom.cs](../../ui/CrownShowroom.cs) (lines 1–309)
- [CrownVictoriaVisual.cs](../../CrownVictoriaVisual.cs) (lines 1–104)
- [Kart.cs](../../Kart.cs) (lines 113–135, 602–636, 1094–1150)
- [GameManager.cs](../../GameManager.cs) (lines 324–405)
- [ui/RetroNeonCabShell.cs](../../ui/RetroNeonCabShell.cs) (lines 946–1180)
- [web/src/view.js](../../web/src/view.js) (lines 62–180)
- [web/src/network.js](../../web/src/network.js) (lines 1–93)
- [web/src/main.js](../../web/src/main.js) (lines 69–165, 179–199)

---

## 5. Step-by-Step Implementation Plan

### Phase A — Pure C# Catalogs, Loot Engine, WASM & `WebBake.cs`
1. Implement `AchievementCatalog.cs`, `CosmeticCatalog.cs`, `LootRollRules.cs` (zero `using Godot;`).
2. Add to `web/core/TaxiCore.csproj`, add `[JSExport]`s in `web/core/Program.cs`, export `achievements` & `cosmetics` in `WebBake.cs`.
3. Run `dotnet build kart_racer.sln --nologo --warnaserror`.

### Phase B — Godot Full-Fleet Cosmetics, Drops, Achievements & Network Flex
1. **Update `modes/RunRecordManager.cs`:** Add Schema v6 fields + safe migration (`SchemaVersion = 6`), `TryUnlockAchievement`, `AdvanceDailyContracts`, `ExecuteCosmeticDropRoll`.
2. **Generalize `Kart.cs` & `ui/CrownShowroom.cs` → Full-Fleet Rendering:**
   - Keep `CrownShowroom.cs` functional (or extend it cleanly with `SetVehicle(int vehicleOption, CosmeticLoadout loadout)` so `tools/capture_crown_garage.gd` and existing Crown Vic callers never break!).
   - On `Kart.cs`, add `ApplyCosmetics(string paintId, string topperId, string underglowId, string trailId, string badgeId)`:
     - Cab `5` (`Crown Victoria`): uses existing `CrownVictoriaVisual` texture swaps for `taxi_yellow`/`midnight_blue`/`ivory` and metallic/albedo tint overlay for `cyber_magenta`/`hazard_stripe`/`matte_carbon`/`holo_chrome`/`gold_foil`.
     - Cabs `0..4`: apply paint color/metallic/roughness `StandardMaterial3D` surface overrides safely on body paint surfaces.
     - Attach procedural lightweight topper (`BoxMesh`/`CylinderMesh`/`TorusMesh`), underglow ring color (`ConfigureIdentityGlow` updated), and drift spark tinting (`DrivingVfx.cs`).
     - Replicate cosmetic IDs (or compact int indices into `CosmeticCatalog`) in `GameManager.SpawnPlayerRpc` & `Kart.ApplyVehicleAppearanceRpc` so remote players see your full look!
3. **Golden Fares, Ace Rivals & Achievement Telemetry (`TaxiMode.cs`, `EndlessRoadMode.cs`, `EndlessRoadRivalDirector.cs`):**
   - Add per-run telemetry flags (`_vipCleanCount`, `_repairsUsed`, `_rocketsFired`, `_bountiesCollected`, `_districtsDeliveredMask`, `_collisionsCount`, `_flakHitsThisShift`, `_packTakedownsThisRun`) and evaluate `AchievementCatalog` predicates on fare delivery, Rival wreck, Shift clear, and Endless Road end.
   - Spawn **Golden Fares** (`12%` Shift 2+) and **Ace Rivals** (`15%` Shift 3+ / every `1,500m` highway); execute `LootRollRules.Roll(...)` and show floating banner `"RARE DROP: HOLO CHROME PAINT!"` + sound cue `Cash`/`WeaponPickup`.
4. **Garage, Achievements & Showcase UI (`RetroNeonCabShell.cs`):**
   - Open Fleet Showroom for **all 6 cabs** (`OpenCrownGarage` renamed/aliased so `OpenCrownGarage()` still works!). Allow picking unlocked `Paint`, `Topper`, `Underglow`, `DriftTrail`, and `Badge` across any unlocked cab.
   - Add an **ACHIEVEMENTS & DAILY CONTRACTS** screen displaying the 4 achievement tabs + 3 daily contracts with progress bars (`3/6 FARES`).
   - Show unlocked Achievements + Cosmetics on the Results screen.

### Phase C — Three.js Web Edition Parity (`web/src/*`)
1. **`web/src/main.js`:**
   - Migrate `pain.taxi.v1` to `schemaVersion: 6`.
   - Enable cosmetic customization in `garage(i)` for **all 6 cabs** (5 slot pickers showing locked state/hint when unowned).
   - Add **Challenges** screen (18 achievements across 4 filter tabs + 3 Daily Contracts + pity progress `Pity: X/8`).
   - Add **Copy Run Card** button on `finish()` copying a clean text summary (`PAIN TAXI // [CROWN] CROWN VICTORIA (HOLO CHROME) // SHIFT 4 • $4,250`).
2. **`web/src/view.js`:**
   - Apply paint tinting + metalness/roughness to cabs `0..4` (and metallic/color tint for `holo_chrome`/`gold_foil` on cab `5`) without creating new `.glb` files (`<2.5 MB` check preserved!).
   - Attach lightweight cached procedural `Topper` (`neon_fin`, `interceptor_bar`, `holo_crown`), colored `Underglow` ring (`RingGeometry` around shadow), and tinted `DriftTrail` particles.
   - Animate `prismatic` underglow smoothly via `g.time`.
   - Render Golden Fare gold-halo beacons and Ace Rival gold trim in `view.js`.
3. **`web/src/city.js`, `web/src/road.js` & `web/src/network.js`:**
   - Spawn Golden Fares (`12%` Shift 2+) & Ace Rivals (`15%` Shift 3+ / `1500m` highway); invoke `forces.RollCosmeticDropJson` on delivery/wreck.
   - Track achievement & daily contract predicates cleanly across `city.js` & `road.js`.
   - In `web/src/network.js`, replicate `{profile: {name, badge, paint, topper, underglow, trail}}` once on peer connect/join (validated against `config.cosmetics` bounds), apply to remote cars in `view.js`, and display driver badge + cab on the Online scoreboard.

### Phase D — Automated Tests
1. **New Godot Smoke Test `tests/achievements_cosmetics_smoke_test.gd`:**
   - Verifies `LootRollRules` pity guarantee fires at roll 8 (`guarantee` / 8 consecutive non-cosmetic rolls) and duplicate converts to `+150 Scrap, +100 XP`.
   - Verifies `AchievementCatalog.PickDailyContractIndices(seed)` returns 3 distinct indices deterministically.
   - Verifies triggering `white_glove` & `cop_breaker` unlocks the achievement + cosmetic in `RunRecordManager`, applies cosmetic visuals cleanly onto `VehicleOption = 0` AND `VehicleOption = 5` with zero `ObjectDB` leaks.
2. **Update `web/test/game.test.js`:**
   - Assert `forces.RollCosmeticDropJson` pity counter behavior & duplicate salvage.
   - Assert `forces.DailyContractsJson` returns 3 valid distinct contracts.
   - Assert all GLB sizes stay under `2,500,000` bytes and `city.js` Golden Fare awards `2x` cash + triggers drop callback.

---

## 6. Pitfalls, Invariants & Non-Goals

- **Trap 1 — Crown Vic Tooling Compatibility (`tools/capture_crown_garage.gd`):** Keep `CrownShowroom` class name & `OpenCrownGarage()` / `SetAppearance(int, bool)` intact as wrappers delegating to the generalized multi-cab showroom methods so capture scripts don't break.
- **Trap 2 — GLB Size Cap (`web/test/game.test.js:24`):** Do **not** add baked high-poly cosmetic GLBs to `web/pack.mjs`. Build toppers and underglow rings procedurally in `view.js` with shared geometries and disposed cloned materials on `release(root)`.
- **Trap 3 — Material Leakage on Vehicle Re-tint:** In Godot & Three.js, duplicate materials once per cab instance (`owned: true`) and dispose on `release()` / `_ExitTree()` so repeated Garage cycling doesn't leak GPU/ObjectDB memory.
- **Non-Goals for Stage 05:** Syndicate Boss Shifts, Online Co-op Raid mode, Daily City Mutators, and Endless Road Pace Ghosts (Stage 06).

---

## 7. Verification Commands & Expected Outputs

```sh
dotnet build kart_racer.sln --nologo --warnaserror
"$GODOT" --headless --path . --script res://tests/achievements_cosmetics_smoke_test.gd
pwsh -File ./tools/dev.ps1 test -GodotPath "$GODOT"
(cd web && npm run build && npm test && npm run smoke)
git diff --exit-code -- project.godot kart_racer.csproj global.json
```

---

## 8. Stage Definition of Done (DoD)

- [ ] `AchievementCatalog.cs`, `CosmeticCatalog.cs`, and `LootRollRules.cs` compiled into Godot & `TaxiCore.wasm` and baked into `config.json`.
- [ ] All 18 Achievements + 3 Daily Contracts evaluate, notify, persist, and grant rewards in both Godot and Web.
- [ ] Golden Fares & Ace Rivals roll pity-protected cosmetic drops in both Godot and Web.
- [ ] All 6 cabs support Paint/Topper/Underglow/DriftTrail/Badge customization in Showroom/Garage and replicate over ENet & WebRTC (`SchemaVersion = 6`).
- [ ] `achievements_cosmetics_smoke_test.gd`, full Godot smoke suite, `npm test`, and `npm run smoke` pass cleanly.
- [ ] `docs/loop-roadmap/PROGRESS.md` updated and Stage 05 Handoff Report emitted.
