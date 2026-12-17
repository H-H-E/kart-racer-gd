# Stage 02: Pit Stop Skill Draft, Signature Cab Perks & Cab Mastery

- **Stage ID:** `STAGE_02`
- **Target Loop Edges Closed:**
  - `Hours`: `Level Up ──("Grants")──► New Skills ──("Which add variety to")──► Minutes`
  - `Days`: `Hours (Finished Solo Content) ──► New Characters ──("Try something new")──► Hours`
- **Prerequisite Stages:** [Stage 01](./STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md) (`SchemaVersion == 2`)
- **Suggested Scoped Branch:** `codex/loop-stage-02-skills-cab-perks`
- **Save Schema Bump:** `v2 → v3`
- **Estimated Files Touched:** ~16 files (2 new C#, 1 new Godot smoke test, ~13 edited across C#, WebBake, `web/core/`, `web/src/`, `web/test/`)

---

## 1. Goal & Player Experience

Currently, the Pit Stop ([RetroNeonCabShell.cs](../../ui/RetroNeonCabShell.cs#L1597-L1629) and [web/src/main.js](../../web/src/main.js#L199-L208)) presents the exact same 4 static buttons every single run (`Repair $100`, `Armor $200`, `Nitrous $150`, `Radar $150`), and the 6 cabs ([Kart.cs](../../Kart.cs#L31-L38)) differ only in base floats while [`VehicleUnlocks`](../../modes/VehicleUnlocks.cs#L19-L27) has a steep `$2,500 → $25,000` cliff.

After **Stage 02**:
1. **Every Endless Run creates a build:** Between Shifts, the Pit Stop keeps **Repair Taxi** (`$100`) and deals **3 deterministic Skill Cards** (plus 1 `$75` Reroll) from a **12-skill pool** unlocked by your **Dispatch Rank**. You can carry up to **5 active skills** per Endless Run.
2. **Each cab is a character class:** Every vehicle gets **1 signature passive ability** (e.g., *Steel Bumper*, *Apex Drifter*, *VIP Lounge*) plus a **5-tier Cab Mastery bar** that rewards mastering all 6 cars.
3. **Smoother unlock curve:** `VehicleUnlocks` gains dual-path unlocks (`Cash/Distance record OR Dispatch Rank`) so players steadily earn new cabs across hours of play.

---

## 2. Locked Design & Tuning Tables

### 2.1 Pit Stop Skill Catalog (`modes/SkillCatalog.cs` — 12 Skills)

| ID | Display Name | Rank Req | Cost (`$`) | Consumes Slot? | Gameplay Effect |
| :--- | :--- | :---: | :---: | :---: | :--- |
| `armor_plating` | **ARMOR PLATING** | `1` | `200` | Yes | `-25%` incoming vehicle damage & `-25%` passenger crash panic |
| `nitrous_pack` | **NITROUS PACK** | `1` | `150` | **No** (consumable) | Grants `+3` Nitrous charges (Godot) / fills boost `+1.0` (Web). Can appear even at 5/5 skills |
| `fare_radar` | **FARE RADAR** | `1` | `150` | Yes | Objective arrow & HUD prioritize VIP / High-Wealth pickups (+250 / +180 score bias) |
| `velvet_suspension` | **VELVET SUSPENSION** | `1` | `175` | Yes | `-50%` panic gain from drifting and light bumps (`impactSpeed < 13` / severity < Crash) |
| `ramming_plow` | **RAMMING PLOW** | `3` | `225` | Yes | Boosting into a Rival deals `35` dmg + `1.4s` stun, counts as attacker, and halves self-damage |
| `drift_capacitor` | **DRIFT CAPACITOR** | `3` | `200` | Yes | Every `4.0s` total active drift (`Holding` in Godot / `p.drifting` in Web) grants `+1` Nitrous (`+0.35` boost Web) in Downtown Shift |
| `surge_meter` | **SURGE METER** | `3` | `225` | Yes | Consecutive clean fares without crashes increment a multiplier (`1.0x → 1.25x → 1.5x → 2.0x`) on base fare; resets on crash/bailout |
| `bounty_scanner` | **BOUNTY SCANNER** | `3` | `175` | Yes | `+50%` Bounty cash (`$188`) and Scrap (`+38`) from Rival wrecks; pulses Rival minimap markers carrying a fare |
| `auto_flare` | **AUTO-FLARE POD** | `5` | `275` | Yes | Automatically intercepts the first incoming Rocket hit per Shift (`0` damage, `0` panic, plays flare warning) |
| `double_fare_rig` | **DOUBLE-STACK TRUNK** | `5` | `300` | Yes | Hold up to **2 fares** simultaneously (active fare + queued trunk fare; delivering primary immediately activates queued drop-off) |
| `turbo_bay_pass` | **EXPRESS PIT PASS** | `5` | `200` | Yes | Drive-through `RepairShop` duration drops from `3.0s → 1.2s` and cost reduced by `50%` |
| `overclocked_ordnance` | **OVERCLOCKED BARRELS** | `5` | `250` | Yes | `+50%` ammo from weapon pickups (rounded up) and `-35%` weapon reload/fire interval |

**Pit Stop Draft Rules:**
- **Always available:** `Repair Taxi` (`$100`, disabled if `HP >= 100` or `bank < 100`).
- **3 Skill Cards:** Seeded deterministically with `hash(runSeed, shiftNumber, rerollCount)`. Filter eligible skills: `RequiredRank <= playerDispatchRank` AND (not already owned in this run, OR `skill.IsConsumable`). If fewer than 3 remain, fill remaining slots with `nitrous_pack` or mark card `SOLDOUT`.
- **Reroll button:** Costs `$75` (`PitRerollButton`), increments `rerollCount` and deals 3 new cards once+ per intermission as long as player can afford `$75`.
- **Max Passive Slots:** `5` (excluding `nitrous_pack`). Attempting to draft a 6th passive skill displays `"MAX 5 SKILLS"` and disables non-consumable cards.

### 2.2 Signature Cab Passives, Dual-Path Unlocks & Mastery (`modes/CabPerkRules.cs`)

| Index | Cab Name | Unlock Rule (`VehicleUnlocks` v2: Cash/Dist **OR** Rank) | Signature Passive Name | Signature Passive Gameplay Effect |
| :---: | :--- | :--- | :--- | :--- |
| `0` | **NEON CAB** | Starter (`0`) | **Meter Hustle** | Boarding the next fare within `15.0s` of the previous drop-off awards `+15%` base fare bonus (`HUSTLE!`) |
| `1` | **CITY TAXI** | `$2,500` run **OR** Rank `2` | **Steel Bumper** | Immune to Glance damage/panic; ramming Rivals deals `+50%` knockback impulse and `+10` bonus hull damage |
| `2` | **SPORT SEDAN** | `1,500 m` Endless **OR** Rank `3` | **Apex Drifter** | Drift exits give `+20%` extra burst (`0.25` boost in Web); `ThrillSeeker` tip multiplier increases from `2.0x → 2.5x` |
| `3` | **FUTURE RACER** | `4,000 m` Endless **OR** Rank `5` | **Slipstream Phase** | Near-misses (within `2.4m` of traffic/Rivals at `speed >= 14`) grant `+18%` top speed for `2.0s` and `0.75s` collision grace |
| `4` | **LUXURY SUV** | `$8,500` run **OR** Rank `7` | **VIP Lounge** | VIP passengers never bail out while vehicle `HP >= 40%` (`panic` capped at `90%` while `HP >= 40`); `+25%` VIP clean bonus |
| `5` | **CROWN VICTORIA** | Starter (`0`) | **Old-School Grit** | All pit/drive-through repairs cost `50%` less; missing HP / detached panels grant `+10%` "Battle-Scarred" tip bonus per `25%` hull missing (max `+30%`) |

**Cab Mastery Curve (Levels `1 → 5` per cab, stored in `CabMasteryXp[6]`):**
- Cab earns `100%` of the Dispatch XP you earn while driving that cab.
- Mastery XP thresholds:
  - Level `1`: `0 XP` (Base)
  - Level `2`: `300 XP` → `+3%` all fare payouts in this cab
  - Level `3`: `900 XP` → Unlocks Mastery Star icon on Garage & HUD
  - Level `4`: `2,000 XP` → Start every Endless Run & Endless Road shift with `+1` free Nitrous charge (`+0.35` boost in Web)
  - Level `5`: `4,000 XP` → `+5%` fare payout (total) + unlocks Mastery Livery Token (consumed in Stage 05)

---

## 3. Shared Pure-C#, WASM & `WebBake.cs` Data Contracts

### 3.1 New File: `modes/SkillCatalog.cs` (Pure C#, No `using Godot;`)

```csharp
using System;
using System.Collections.Generic;
using System.Text.Json;

public static class SkillCatalog
{
    public const int MaxPassiveSkillsPerRun = 5;
    public const int RerollCost = 75;
    public const int PitRepairCost = 100;

    public readonly record struct SkillDef(
        string Id,
        string Name,
        string ShortTag,
        string Description,
        int RequiredRank,
        int Cost,
        bool Consumable);

    public static readonly SkillDef[] All =
    {
        new("armor_plating", "ARMOR PLATING", "ARM", "-25% hull damage & crash panic", 1, 200, false),
        new("nitrous_pack", "NITROUS PACK", "NOS", "+3 Nitrous charges (+100% boost)", 1, 150, true),
        new("fare_radar", "FARE RADAR", "RDR", "Prioritizes VIP & high-wealth fares", 1, 150, false),
        new("velvet_suspension", "VELVET SUSPENSION", "VLV", "-50% drift & light-bump panic", 1, 175, false),
        new("ramming_plow", "RAMMING PLOW", "RAM", "Boost rams deal 35 dmg & stun Rivals", 3, 225, false),
        new("drift_capacitor", "DRIFT CAPACITOR", "CAP", "4s of drift charges +1 Nitrous", 3, 200, false),
        new("surge_meter", "SURGE METER", "SRG", "Clean fare streak builds up to 2.0x payout", 3, 225, false),
        new("bounty_scanner", "BOUNTY SCANNER", "BNT", "+50% Rival bounty cash & Scrap", 3, 175, false),
        new("auto_flare", "AUTO-FLARE POD", "FLR", "Blocks 1st rocket hit per Shift", 5, 275, false),
        new("double_fare_rig", "DOUBLE-STACK TRUNK", "2X", "Hold 2 fares in queue simultaneously", 5, 300, false),
        new("turbo_bay_pass", "EXPRESS PIT PASS", "PIT", "Repair bays finish in 1.2s at 50% off", 5, 200, false),
        new("overclocked_ordnance", "OVERCLOCKED BARRELS", "OVC", "+50% weapon ammo, -35% cooldown", 5, 250, false),
    };

    public static SkillDef? Find(string id) { /* ... */ }

    public static string[] RollDraft(int runSeed, int shiftNumber, int rerollCount, int playerRank, IReadOnlyCollection<string> ownedSkillIds)
    {
        // Deterministic hash RNG (xorshift32 / SplitMix) over eligible skills; returns up to 3 IDs.
    }

    public static string RollDraftJson(int runSeed, int shiftNumber, int rerollCount, int playerRank, string ownedCsv)
        => JsonSerializer.Serialize(RollDraft(runSeed, shiftNumber, rerollCount, playerRank,
            string.IsNullOrWhiteSpace(ownedCsv) ? Array.Empty<string>() : ownedCsv.Split(',')));
}
```

### 3.2 New File: `modes/CabPerkRules.cs` (Pure C#, No `using Godot;`)

```csharp
using System;

public static class CabPerkRules
{
    public readonly record struct CabPerkDef(int VehicleIndex, string PerkName, string Summary);

    public static readonly CabPerkDef[] Perks =
    {
        new(0, "METER HUSTLE", "+15% fare base when boarding within 15s of drop-off"),
        new(1, "STEEL BUMPER", "Glance-immune; +50% ram knockback & +10 ram dmg"),
        new(2, "APEX DRIFTER", "+20% drift exit surge; 2.5x ThrillSeeker tips"),
        new(3, "SLIPSTREAM PHASE", "Near-misses grant +18% top speed for 2.0s"),
        new(4, "VIP LOUNGE", "VIPs cannot bail above 40% HP; +25% VIP clean bonus"),
        new(5, "OLD-SCHOOL GRIT", "-50% repair cost; +10% tip per 25% hull missing"),
    };

    private static readonly int[] MasteryThresholds = { 0, 300, 900, 2000, 4000 };

    public static int ComputeMasteryLevel(int xp)
    {
        for (int i = MasteryThresholds.Length - 1; i >= 0; i--)
            if (xp >= MasteryThresholds[i]) return i + 1;
        return 1;
    }

    public static int NextMasteryThreshold(int level)
        => level >= 5 ? MasteryThresholds[4] : MasteryThresholds[Math.Clamp(level, 1, 4)];

    public static float MasteryPayoutBonus(int level) => level >= 5 ? 0.05f : level >= 2 ? 0.03f : 0.0f;

    public static int ComputeRepairCost(int baseFee, int perHp, int maxCost, int currentHp, int vehicleIndex, bool hasExpressPass)
    {
        int missing = Math.Max(0, 100 - Math.Clamp(currentHp, 0, 100));
        int raw = Math.Min(maxCost, baseFee + missing * perHp);
        float mult = (vehicleIndex == 5 ? 0.5f : 1.0f) * (hasExpressPass ? 0.5f : 1.0f);
        return Math.Max(10, (int)MathF.Round(raw * mult));
    }
}
```

### 3.3 Update `modes/VehicleUnlocks.cs`
- Update `Requirement`: `public readonly record struct Requirement(string Description, int RequiredCash, int RequiredEndlessDistance, int RequiredRank)`
- Update `MetBy`:
  ```csharp
  public bool MetBy(RunRecordManager.RunRecordData records)
  {
      if (RequiredCash == 0 && RequiredEndlessDistance == 0 && RequiredRank <= 1) return true;
      bool statMet = (RequiredCash > 0 && records.HighestTotalCash >= RequiredCash)
                  || (RequiredEndlessDistance > 0 && records.BestEndlessDistance >= RequiredEndlessDistance);
      bool rankMet = RequiredRank > 1 && records.DispatchRank >= RequiredRank;
      return statMet || rankMet;
  }
  ```
- Table:
  - `0`: `"STARTER CAB"`, `0, 0, 1`
  - `1`: `"$2,500 RUN OR RANK 2"`, `2500, 0, 2`
  - `2`: `"1,500 M ENDLESS OR RANK 3"`, `0, 1500, 3`
  - `3`: `"4,000 M ENDLESS OR RANK 5"`, `0, 4000, 5`
  - `4`: `"$8,500 RUN OR RANK 7"`, `8500, 0, 7`
  - `5`: `"CROWN VICTORIA"`, `0, 0, 1`

### 3.4 `web/core/TaxiCore.csproj`, `Program.cs` & `WebBake.cs`
- Include `SkillCatalog.cs`, `CabPerkRules.cs`, and `VehicleUnlocks.cs` in `TaxiCore.csproj` (first verify `VehicleUnlocks.cs` only depends on `RunRecordManager` — extract unlock check over primitive `(cash, distance, rank)` or keep `VehicleUnlocks.IsUnlocked(int option, int cash, int distance, int rank)` pure overload so `VehicleUnlocks.cs` doesn't pull `Godot`!). **Important:** `RunRecordManager.cs` has `using Godot;` — put pure `IsUnlockedPrimitives(option, cash, distance, rank)` in `CabPerkRules.cs` or remove `using Godot` dependency via a pure helper in `VehicleUnlocks` using `#if` or split `VehicleUnlocks.cs` cleanly so `TaxiCore.csproj` compiles with zero Godot references! Let's specify keeping pure `VehicleUnlockRules.cs` or putting `VehicleUnlockSpec` in `CabPerkRules.cs` and having `VehicleUnlocks.cs` delegate to it.
- Expose on `Program`: `RollPitSkillsJson`, `ComputeCabMasteryLevel`, `CabMasteryXpForLevel`, `RepairCostWithPerks`.
- Export in `WebBake.cs` `config.json`: `skills = SkillCatalog.All`, `cabPerks = CabPerkRules.Perks`, updated `cars[i].unlock`.

### 3.5 Save Schema v3
- Godot `RunRecordData` + Web `settings.records`:
  - `SchemaVersion = 3`
  - `int[] CabMasteryXp` (`new int[6]`, padded/truncated safely to length 6 on load)
  - `int TotalSkillDraftsBought` (`0`)

---

## 4. Codebase Anchors to Read First

- [modes/VehicleUnlocks.cs](../../modes/VehicleUnlocks.cs) (lines 1–50)
- [modes/RunRecordManager.cs](../../modes/RunRecordManager.cs) (after Stage 01 edits)
- [GameManager.cs](../../GameManager.cs) (lines 623–835)
- [Kart.cs](../../Kart.cs) (lines 9–42, 695–711, 1025–1105, 1560–1637)
- [RepairShop.cs](../../RepairShop.cs) (lines 226–260, 483–491)
- [modes/TaxiMode.cs](../../modes/TaxiMode.cs) (lines 143–194, 288–364, 640–663, 840–916)
- [world/EndlessRoadScoreSystem.cs](../../world/EndlessRoadScoreSystem.cs) (lines 53–166)
- [ui/RetroNeonCabShell.cs](../../ui/RetroNeonCabShell.cs) (lines 607–663, 898–945, 1580–1650)
- [web/src/city.js](../../web/src/city.js) · [web/src/game.js](../../web/src/game.js) · [web/src/road.js](../../web/src/road.js) · [web/src/main.js](../../web/src/main.js)

---

## 5. Step-by-Step Implementation Plan

### Phase A — Pure C# Catalogs, WASM & `WebBake.cs`
1. Create `modes/SkillCatalog.cs` and `modes/CabPerkRules.cs` (pure C#, zero `using Godot;`).
2. Put pure unlock evaluation (`CheckVehicleUnlock(int option, int cash, int dist, int rank)`) inside `CabPerkRules.cs`, and have `modes/VehicleUnlocks.cs` call it so `VehicleUnlocks` remains backward-compatible with Godot callers without requiring `Godot` inside `TaxiCore.csproj`.
3. Add `SkillCatalog.cs` and `CabPerkRules.cs` to `web/core/TaxiCore.csproj`, add `[JSExport]` methods to `web/core/Program.cs`, and export `skills` & `cabPerks` in `tests/harness/WebBake.cs`.
4. Run `dotnet build kart_racer.sln --nologo --warnaserror`.

### Phase B — Godot C# Gameplay, Skills, Cab Perks & Pit Stop UI
1. **Extend `GameManager.PlayerState`:**
   - Replace/back `HasArmorPlating` and `HasFareRadar` with `HashSet<string> ActiveSkills = new()` (keep `HasArmorPlating => ActiveSkills.Contains("armor_plating")` and `HasFareRadar => ActiveSkills.Contains("fare_radar")` so all existing callers/tests stay green!).
   - Add `int SurgeStreak`, `bool AutoFlareAvailable`, `float DriftCapacitorSeconds`, `Queue<CustomerData> TrunkFares` (max 1 queued), `float SlipstreamTimer`, `ulong LastDropoffMs`, `int PitRerolls`.
   - Implement `TryPurchaseSkill(int peerId, string skillId)` and `TryRerollPitStop(int peerId)` under authority, syncing active skill count & IDs in `SyncPlayerStateRpc` (comma-joined string for clean Godot Variant compatibility).
2. **Implement All 12 Skill Effects:**
   - `velvet_suspension`: halve drift/bump panic in `Kart.cs`.
   - `ramming_plow`: in `Kart.OnBodyCollision`, if boosting/high speed into Rival `id >= 100`, apply `35` dmg, `1.4s` stun, attacker attribution, half self-damage.
   - `drift_capacitor`: accumulate `Kart.CurrentDriftPhase == Holding` delta; at `>= 4.0s`, reset & grant `+1` Nitrous charge (cap 3) with speech `"CAPACITOR +1 NOS"`.
   - `surge_meter`: increment `SurgeStreak` (0..3) on delivery when no crash occurred during fare; reset on crash/bailout; apply `1.0 + min(3, streak) * 0.25f` (`1.0 / 1.25 / 1.5 / 2.0` clamp at `3 -> 1.75` or `[1.0f, 1.25f, 1.5f, 2.0f][Math.Clamp(streak, 0, 3)]`).
   - `bounty_scanner`: multiply `BountyCrate` cash & scrap by `1.5f` when collector has `bounty_scanner`.
   - `auto_flare`: in `RocketProjectile.Detonate()`, if target has `AutoFlareAvailable`, consume it (`false`), deal `0` dmg, `0` panic, play `Warning` cue + `"AUTO-FLARE!"` bubble; reset `AutoFlareAvailable = true` on `ContinueSoloSession()`.
   - `double_fare_rig`: in `PickupZone.TriggerBoarding()`, if `HasSkill("double_fare_rig")` and `kart.ActivePassenger.HasValue` and `TrunkFares.Count == 0`, store the second fare in `TrunkFares` (`TRUNK FARE QUEUED`); on primary `ClearActiveFare`, immediately pop `TrunkFares` into `kart.BoardPassenger` + `TaxiMode.OnPassengerBoarded`.
   - `turbo_bay_pass`: in `RepairShop`, halve `RepairDuration` (`1.2f`) and apply `CabPerkRules.ComputeRepairCost(..., hasExpressPass: true)`.
   - `overclocked_ordnance`: in `WeaponPickup.OnBodyEntered`, multiply ammo by `1.5f` (ceil); in `Kart.ExecuteShot()`, reduce `FireIntervalMs` from `120` to `78` (and Web reload `0.5s -> 0.32s`).
3. **Implement All 6 Cab Passives & Mastery (`Kart.cs`, `GameManager.cs`, `RepairShop.cs`, `EndlessRoadScoreSystem.cs`):**
   - Wire each passive cleanly by `VehicleOption` (`0..5`) + apply `CabMasteryXp[VehicleOption]` when `RunRecordManager.AwardProgression` runs (grant free Level 4 starting Nitrous at `StartSoloSession` and `EndlessRoadMode.StartRun`).
4. **Update `RetroNeonCabShell.cs`:**
   - Replace static Armor/Nitrous/Radar buttons in `BuildResultsScreen()` with **Pit Stop Draft Grid**: Repair Taxi button + 3 dynamic Skill Card buttons (`PitSkillCard0..2`, showing Rank/Cost/Effect) + `PitRerollButton` (`REROLL $75`).
   - Keep `BuyArmorUpgrade()`, `BuyNitrousUpgrade()`, `BuyRadarUpgrade()` public methods working (redirecting to `TryPurchaseSkill`) so `tests/single_player_level_smoke_test.gd` continues passing untouched!
   - Update Garage UI (`RefreshGarageLabel`) to show Cab Passive, Dual Unlock condition when locked, and `MASTERY LV X` progress bar.
   - Add compact skill icon pill strip in `BuildGameplayScreen()` (`SkillStrip`) and expose `active_skills`, `cab_mastery_level`, `surge_multiplier` in `ObserveHarnessState()`.

### Phase C — Three.js Web Edition Parity (`web/src/*`)
1. **`web/src/main.js`:**
   - Migrate `settings.records` to `schemaVersion: 3` (`cabMastery: [0,0,0,0,0,0]`, `draftsBought: 0`).
   - Update `unlocked(i)` to check `config.cars[i].unlock` using `cash`, `distance`, AND `records.rank`.
   - Display Cab Passive + Mastery level in `garage(i)` (and show locked vehicles cleanly with progress hint instead of hiding them).
   - Rewrite `pitMenu()` to keep **Repair $100**, call `forces.RollPitSkillsJson(g.seed, g.shift, g._city.rerolls, records.rank, g.player.skills.join(','))` for 3 Skill Cards, and add **Reroll $75** button.
2. **`web/src/city.js`, `web/src/game.js`, `web/src/road.js`:**
   - Mirror all 12 skills and 6 cab passives in `g.player.skills` (`string[]`) + `g._city` state (Surge streak, Auto-Flare, Drift Capacitor, Trunk Fare queue, Meter Hustle 15s timer, Steel Bumper knockback, Slipstream near-miss check in city & highway, VIP Lounge panic clamp at 90 when `hp >= 40`, Crown Grit repair discount + tip bonus).
   - Persist `skills`, `armor`, `boost`, `cabMasteryLevel` cleanly across `nextShift(g)` in `web/src/game.js`.
   - Render active skill tags + Mastery badge on HUD (`#speed` or compact `#skills` pill) and highlight `bounty_scanner` rivals on the minimap (`#map`).

### Phase D — Automated Tests
1. **New Godot Smoke Test `tests/pit_stop_skills_smoke_test.gd`:**
   - Verifies deterministic `SkillCatalog.RollDraft` for identical seeds/ranks and changes on reroll.
   - Verifies buying skills up to max 5 passive cap while allowing `nitrous_pack`.
   - Verifies `surge_meter`, `double_fare_rig` (2 queued fares), `auto_flare` (blocks 1 rocket), `velvet_suspension`, and `CabPerkRules` (`Old-School Grit` 50% repair cost on Crown Vic + `Steel Bumper` glance immunity on City Taxi).
   - Verifies `CabMasteryXp` persistence across v2 → v3 migration.
2. **Update `web/test/game.test.js`:**
   - Verify `forces.RollPitSkillsJson` determinism, `forces.ComputeCabMasteryLevel`, `forces.RepairCostWithPerks`, dual-path cab unlock evaluation, `nextShift` preserving drafted skills, and `surge_meter` / `double_fare_rig` simulation in `tickCity`.

---

## 6. Pitfalls, Invariants & Non-Goals

- **Trap 1 — Breaking `tests/single_player_level_smoke_test.gd:111-114`:** That existing test explicitly looks up `PitArmorButton` and calls `shell.call("BuyArmorUpgrade")`! Keep either an explicit `BuyArmorUpgrade()` wrapper OR ensure `PitSkillCard*` / compatibility helper keeps `single_player_level_smoke_test.gd` 100% green without violating test invariants (check exact node names expected: `PitRepairButton`, `PitArmorButton` — if Pit Stop cards are randomized, ensure `BuyArmorUpgrade()` still functions OR add `PitArmorButton` as a hidden/pinned fallback or update `single_player_level_smoke_test.gd` carefully *only* if documented). **Best safe design:** Keep `BuyArmorUpgrade()`, `BuyNitrousUpgrade()`, `BuyRadarUpgrade()` methods on `RetroNeonCabShell` AND in `RollDraft` ensure Shift 1 always includes `armor_plating` on Rank 1 OR keep a thin named alias on the card button if drafted, and double-check `single_player_level_smoke_test.gd` passes! Actually: in `single_player_level_smoke_test.gd:111`, it asserts `shell.find_child("PitArmorButton", true, false)` is `visible` — so in **Shift 1** at Rank 1 when only 4 Tier-1 skills are unlocked (`armor_plating`, `nitrous_pack`, `fare_radar`, `velvet_suspension`), either make **Shift 1 Pit Stop** guarantee `armor_plating` as Slot 0 (`Name = "PitArmorButton"`) and randomize Slots 1–2, OR preserve the `PitArmorButton` node name whenever `armor_plating` is dealt (and guarantee it on Shift 1!). That satisfies BOTH existing CI tests AND the roguelite draft!
- **Trap 2 — `WebBake.cs` & `VehicleUnlocks`:** Keep `VehicleUnlocks` logic inside `CabPerkRules.cs` (pure C#) so `TaxiCore.csproj` never drags in `Godot`.
- **Trap 3 — `nextShift(g)` in `web/src/game.js:20-28`:** Currently `nextShift` only copies `{hp, armor, boost, radar}`! You MUST also preserve `skills`, `surgeStreak`, `autoFlare`, `weapon`, and `masteryLevel` across shifts.
- **Non-Goals for Stage 02:** City Districts/Permits (Stage 03), Enemy Factions (Stage 03), Chop-Shop Resource Crafting (Stage 04).

---

## 7. Verification Commands & Expected Outputs

```sh
dotnet build kart_racer.sln --nologo --warnaserror
"$GODOT" --headless --path . --script res://tests/pit_stop_skills_smoke_test.gd
"$GODOT" --headless --path . --script res://tests/single_player_level_smoke_test.gd
pwsh -File ./tools/dev.ps1 test -GodotPath "$GODOT"
(cd web && npm run build && npm test && npm run smoke)
git diff --exit-code -- project.godot kart_racer.csproj global.json
```

---

## 8. Stage Definition of Done (DoD)

- [ ] `modes/SkillCatalog.cs` (12 skills) and `modes/CabPerkRules.cs` (6 passives, dual unlocks, 5-level mastery) compiled into Godot and `TaxiCore.wasm` and exported in `WebBake.cs`.
- [ ] Pit Stop offers Repair + 3 seeded Skill Cards + `$75` Reroll in both Godot and Web, enforcing 5 passive slot cap and preserving `single_player_level_smoke_test.gd`.
- [ ] All 12 skills and all 6 cab passives function identically in Godot and Web.
- [ ] Cab Mastery XP persists in `SchemaVersion = 3` and grants Level 2/3/4/5 bonuses.
- [ ] `pit_stop_skills_smoke_test.gd`, full Godot smoke suite, `npm test`, and `npm run smoke` pass cleanly.
- [ ] `docs/loop-roadmap/PROGRESS.md` updated and Stage 02 Handoff Report emitted.
