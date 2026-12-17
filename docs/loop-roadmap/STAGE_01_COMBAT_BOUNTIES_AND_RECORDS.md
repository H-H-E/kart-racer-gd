# Stage 01: Combat Bounties, EMP Shunt & Dispatch Progression

- **Stage ID:** `STAGE_01`
- **Target Loop Edges Closed:**
  - `Minutes`: `Fight ──► Loot ──► Explore` (combat pays cash, Scrap, Nitrous/Boost, and rescued Fares)
  - `Hours`: `Minutes ──► Experience ──► Level Up` (persistent **Dispatch XP**, **Dispatch Rank**, and **Scrap** earned across both Downtown Shift and Endless/Daily Road — even when missing a Shift's Cash Quota)
- **Prerequisite Stages:** Baseline `d6f804b`
- **Suggested Scoped Branch:** `codex/loop-stage-01-bounties-progression`
- **Save Schema Bump:** `v1 → v2`
- **Estimated Files Touched:** ~17 files (3 new C#, 1 new Godot smoke test, ~13 edited across C#, WebBake, `web/core/`, `web/src/`, `web/test/`)

---

## 1. Goal & Player Experience

Right now in PAIN TAXI (`d6f804b`), Downtown Shift combat does not feed back into the economy (shooting Rivals grants zero cash or loot and only spikes passenger panic), [`BumperCrate`](../../BumperCrate.cs) calls [`GameManager.AddNudgeCharge`](../../GameManager.cs#L845-L848) which returns `false`, [`TaxiMode.EndEndlessRun`](../../modes/TaxiMode.cs#L920) passes `0, 0` for fares delivered and style tips, and Endless Road awards zero persistent currency.

After **Stage 01**:
1. **Every fight matters:** Wrecking a Rival spawns a glowing **Bounty Crate** (`+$125` shift cash, `+25 Scrap`, `+1 Nitrous`, `+60 XP`). If the Rival stole or held a Fare, their passenger escapes into a **Rescued Fare** pickup nearby (`0.8s` load, `1.25x` payout).
2. **Defense without losing your fare:** Picking up a cyan [`BumperCrate`](../../BumperCrate.cs) grants **EMP SHUNT** (`WeaponClass.Special`) — a radial shockwave triggered via `fire_weapon` (`F` / touch `FIRE`) that damages and stuns nearby Rivals with **zero passenger panic**.
3. **ThrillSeekers love chaos:** Firing weapons or wrecking a Rival while carrying a `ThrillSeeker` passenger builds a **Street Brawl** tip bonus (`+$40` per brawl event, up to 5).
4. **No wasted run:** Every fare delivered, Shift cleared, Rival wrecked, and Endless Road kilometer awards persistent **Dispatch XP**, **Dispatch Rank**, and **Scrap** — shown in a crisp post-run summary on both Godot and Web.

---

## 2. Locked Design & Tuning Tables

### 2.1 Telemetry & Lifetime Record Fixes
- Track per-run counters in `TaxiMode.cs` (Godot) and `web/src/city.js` (Web):
  - `_faresDeliveredRun` (incremented on every `AwardFarePayout` for local player `peerId == 1`)
  - `_styleTipsRun` (sum of `breakdown.StyleTip` across deliveries)
  - `_highestSingleFareRun` (`Math.Max(_highestSingleFareRun, breakdown.FinalPayout)`)
  - `_rivalsWreckedRun` (incremented on attributed Rival takedowns)
- Record progress (`CheckAndRecordRun` / `RecordProgression`) on **all** three run exits:
  1. `EndEndlessRun()` (Cash Quota missed — pass actual `_highestSingleFareRun`, `_faresDeliveredRun`, `_styleTipsRun` instead of `0, 0`!)
  2. `CompleteEndlessShift()` (record XP/Scrap/stats incrementally at Shift clear so closing the game during Pit Stop never forfeits earned Shift XP/Scrap; reset delta accumulator so the same Shift isn't double-counted on subsequent failure)
  3. Voluntary `ExitToMainMenu()` after any cleared fare/takedown in the active run.

### 2.2 EMP Shunt (`BumperCrate` + `WeaponClass.Special`)
- **Reuse existing input/HUD:** Do **not** add a 7th touch button (`smoke.mjs` enforces 6 `[data-key]` buttons). Instead, `BumperCrate` arms `WeaponClass.Special` (`WeaponId = "emp_shunt"`) with `Ammo = 1`, triggered with existing `fire_weapon` (`F` / Gamepad `X` / Touch `FIRE`).
- **Spawn rules:** In `TaxiMode.SpawnWeaponPickups()`, spawn **4 `BumperCrate` nodes** on intersections where `pos.Length() >= 90.0f` and not overlapping `WeaponPickup` or `RepairShop` (`RespawnSeconds = 10.0f`). In Web `web/src/city.js`, treat `crate` / `emp_shunt` pickups >= 90m from `(0,0)` equivalently (or arm `p.weapon = { type: 'emp_shunt', ammo: 1 }`).
- **EMP Shunt Effect:**
  - Radius: `8.5 m` around player kart
  - Damage to Rivals inside radius: `25`
  - Impulse applied to Rivals: radial `(rivalPos - playerPos).Normalized() * 18.0f * rival.Mass + Vector3.Up * 3.5f * rival.Mass`
  - Rival Stun: `1.5 s` (`StunTimer` disables AI throttle and clears Rival boarding progress on any nearby `PickupZone`)
  - Self/Passenger Panic: **`0.0f` panic added** (explicitly safe to fire with VIPs!)
  - Rate limit / cooldown: shared `FireIntervalMs = 120` (Godot) / `0.5s` reload (Web); depleted after 1 use.

### 2.3 Rival Wrecking, Bounty Crates & Rescued Fares
- **Attribution window:** Whenever peer `attackerId` hits a Rival kart (`ownerPeerId >= 100` in Godot, `car.kind === 'rival'` in Web) via Rocket, Assault, EMP Shunt, or high-speed ram (`relativeSpeed >= 8.0 m/s`), set on that Rival:
  - `LastAttackerPeerId = attackerId`
  - `LastAttackAtMs = currentTicksMs` (attributed if wreck occurs within `5,000 ms`)
- **Rival HP & Wreck handling:**
  - Previously, when Rival HP hit `0` in `GameManager.ApplyVehicleDamage`, `RespawnAtDepot` teleported the Rival immediately with `-50` money. Update authority logic for AI Rivals (`id >= 100` / `kind === 'rival'`):
    1. If attributed to player within `5,000 ms`, spawn a **Bounty Crate** (`BountyPickup` node in Godot / `kind: 'bounty'` item in Web) at the wreck position before towing the Rival back to depot (with a `4.0 s` respawn delay at depot so the street visibly clears).
    2. If the wrecked Rival had `ActivePassenger.HasValue` (`ai.fare != null` in Web), spawn a **Rescued Fare** `PickupZone` at the nearest unoccupied intersection to the wreck site: `LoadTime = 0.8f`, `Wealth = Max(Medium, stolenWealth)`, `RescuedBonus = true` (`+25%` final payout multiplier, hologram label `"★ RESCUED FARE\n$$ • 1.25x"`).
- **Bounty Crate Tuning:**
  - Despawn lifetime: `15.0 s`
  - Collection radius: `4.5 m` (gentle magnetic pull inside `5.5 m` toward player kart so pickups feel crisp at driving speed)
  - Rewards on pickup:
    - Shift Cash: `+$125` (counts toward Cash Quota and `TotalRunCash`!)
    - Persistent Scrap: `+25`
    - Boost: `+1` Nitrous charge in Godot (`GameManager.TryGrantNitrous(peerId, 1, max: 3)`) / `+0.35` boost in Web
    - Dispatch XP: `+60` (tracked in run XP tally)

### 2.4 `ThrillSeeker` Street Brawl Tip Bonus (`FareRules`)
- Keep existing 6-argument `FareRules.Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill)` intact for backward compatibility (`tests` + `Program.Fare`).
- Add overload:
  ```csharp
  public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill, int brawlEvents, float rescuedMultiplier = 1.0f)
  ```
- Formula:
  - `int brawlTip = thrill ? Math.Clamp(brawlEvents, 0, 5) * 40 : 0;`
  - Combine `int totalTip = tip + brawlTip;`
  - Apply `rescuedMultiplier` (`1.25f` for rescued fares, `1.0f` otherwise) to `gross` before clean bonus / panic deduction.
  - Note: Weapon hits on Rivals (`Rocket`, `Assault`, `EMP Shunt`) and attributed Rival wrecks increment `BrawlEvents` on the player's `Kart` (`g._city.brawlEvents` in Web) while carrying a `ThrillSeeker`, resetting on fare completion/bailout.

### 2.5 Dispatch XP, Rank & Scrap (`modes/ProgressionRules.cs`)

| Source | Dispatch XP | Scrap | Notes |
| :--- | :--- | :--- | :--- |
| **Fare Delivered (Near)** | `40` | `0` | Plus `+30 XP` if VIP delivered with `panic < 25` |
| **Fare Delivered (Moderate)** | `75` | `0` | Plus `+30 XP` if VIP delivered with `panic < 25` |
| **Fare Delivered (Far)** | `120` | `0` | Plus `+30 XP` if VIP delivered with `panic < 25` |
| **Shift Cleared** | `150 * shiftNumber` | `30 * shiftNumber` | Awarded immediately at Shift clear |
| **Downtown Rival Wrecked (Bounty collected)** | `60` | `25` | Tracked in `LifetimeRivalsWrecked` |
| **Downtown Destructible Crate** | `10` | `10` | Web crates & Godot city crates |
| **Endless Road Distance** | `1 XP` per `15 m` (`distanceMeters / 15`) | `1 Scrap` per `40 m` (`distanceMeters / 40`) | Awarded on `GameOver` even if < PB |
| **Endless Road Rival Takedown** | `45` per takedown | `15` per takedown | Tracked in `LifetimeEndlessTakedowns` |
| **Endless Road Near-Miss** | `8` per near-miss | `0` | Capped at `80` near-misses (`640 XP`) per single highway run |

**Rank Curve Formula (Unbounded, Zero-Godot Pure C#):**
$$\text{XpRequiredForNextRank}(r) = 250 + (r - 1) \cdot 150 + (r - 1)^2 \cdot 25$$
- Rank `1 → 2`: `250 XP` (cumulative `250`)
- Rank `2 → 3`: `425 XP` (cumulative `675`)
- Rank `3 → 4`: `650 XP` (cumulative `1,325`)
- Rank `4 → 5`: `925 XP` (cumulative `2,250`)
- Rank `5 → 6`: `1,250 XP` (cumulative `3,500`)
- Rank `6 → 7`: `1,625 XP` (cumulative `5,125`)
- Rank `7 → 8`: `2,050 XP` (cumulative `7,175`)

---

## 3. Shared Pure-C#, WASM & `WebBake.cs` Data Contracts

### 3.1 New File: `modes/ProgressionRules.cs` (Pure C#, No `using Godot;`)

```csharp
using System;

public static class ProgressionRules
{
    public const int CurrentSchemaVersion = 2;
    public const int BountyCashReward = 125;
    public const int BountyScrapReward = 25;
    public const int BountyXpReward = 60;
    public const float BountyNitrousBoost = 0.35f;
    public const int ThrillBrawlTipPerEvent = 40;
    public const int ThrillBrawlMaxEvents = 5;
    public const int EmpShuntDamage = 25;
    public const float EmpShuntRadius = 8.5f;
    public const float EmpShuntImpulse = 18.0f;
    public const float EmpShuntStunSeconds = 1.5f;

    public readonly record struct RunProgressionSummary(int EarnedXp, int EarnedScrap, int NewTotalXp, int OldRank, int NewRank)
    {
        public bool RankedUp => NewRank > OldRank;
    }

    public static int XpForNextRank(int currentRank)
    {
        int r = Math.Max(1, currentRank);
        int delta = r - 1;
        return 250 + delta * 150 + delta * delta * 25;
    }

    public static int ComputeRankFromTotalXp(int totalXp)
    {
        int remaining = Math.Max(0, totalXp);
        int rank = 1;
        while (true)
        {
            int needed = XpForNextRank(rank);
            if (remaining < needed) return rank;
            remaining -= needed;
            rank++;
        }
    }

    public static int XpIntoCurrentRank(int totalXp, out int xpForNext)
    {
        int remaining = Math.Max(0, totalXp);
        int rank = 1;
        while (true)
        {
            int needed = XpForNextRank(rank);
            if (remaining < needed)
            {
                xpForNext = needed;
                return remaining;
            }
            remaining -= needed;
            rank++;
        }
    }

    public static int ComputeCityRunXp(int nearFares, int modFares, int farFares, int cleanVipCount, int clearedShiftsStart, int clearedShiftsEnd, int bountiesCollected, int cratesBroken)
    {
        int xp = Math.Max(0, nearFares) * 40 + Math.Max(0, modFares) * 75 + Math.Max(0, farFares) * 120;
        xp += Math.Max(0, cleanVipCount) * 30;
        for (int s = Math.Max(1, clearedShiftsStart); s <= clearedShiftsEnd; s++)
            xp += 150 * s;
        xp += Math.Max(0, bountiesCollected) * BountyXpReward;
        xp += Math.Max(0, cratesBroken) * 10;
        return xp;
    }

    public static int ComputeCityRunScrap(int clearedShiftsStart, int clearedShiftsEnd, int bountiesCollected, int cratesBroken)
    {
        int scrap = 0;
        for (int s = Math.Max(1, clearedShiftsStart); s <= clearedShiftsEnd; s++)
            scrap += 30 * s;
        scrap += Math.Max(0, bountiesCollected) * BountyScrapReward;
        scrap += Math.Max(0, cratesBroken) * 10;
        return scrap;
    }

    public static int ComputeEndlessRunXp(int distanceMeters, int takedowns, int nearMisses)
    {
        int distXp = Math.Max(0, distanceMeters) / 15;
        int tdXp = Math.Max(0, takedowns) * 45;
        int nmXp = Math.Min(80, Math.Max(0, nearMisses)) * 8;
        return distXp + tdXp + nmXp;
    }

    public static int ComputeEndlessRunScrap(int distanceMeters, int takedowns)
    {
        return Math.Max(0, distanceMeters) / 40 + Math.Max(0, takedowns) * 15;
    }
}
```

### 3.2 `web/core/TaxiCore.csproj` & `web/core/Program.cs` Exports
- Add `<Compile Include="../../modes/ProgressionRules.cs" />` to `web/core/TaxiCore.csproj`.
- Add `[JSExport]` entries on `Program` in `web/core/Program.cs`:
  - `FareV2(int distance, int passengers, int tip, float panic, bool vip, bool thrill, int brawlEvents, float rescuedMult)`
  - `XpForRank(int rank)`
  - `RankFromXp(int totalXp)`
  - `XpIntoRank(int totalXp)`
  - `ComputeEndlessXp(int distanceMeters, int takedowns, int nearMisses)`
  - `ComputeEndlessScrap(int distanceMeters, int takedowns)`
  - `ComputeCityXp(int nearFares, int modFares, int farFares, int cleanVipCount, int clearedShiftsStart, int clearedShiftsEnd, int bountiesCollected, int cratesBroken)`
  - `ComputeCityScrap(int clearedShiftsStart, int clearedShiftsEnd, int bountiesCollected, int cratesBroken)`

### 3.3 `WebBake.cs` `config.json` Addition
Add `progression` object to `config` in `tests/harness/WebBake.cs`:
```csharp
progression = new {
    BountyCashReward = ProgressionRules.BountyCashReward,
    BountyScrapReward = ProgressionRules.BountyScrapReward,
    BountyXpReward = ProgressionRules.BountyXpReward,
    BountyNitrousBoost = ProgressionRules.BountyNitrousBoost,
    ThrillBrawlTipPerEvent = ProgressionRules.ThrillBrawlTipPerEvent,
    ThrillBrawlMaxEvents = ProgressionRules.ThrillBrawlMaxEvents,
    EmpShuntDamage = ProgressionRules.EmpShuntDamage,
    EmpShuntRadius = ProgressionRules.EmpShuntRadius,
    EmpShuntStunSeconds = ProgressionRules.EmpShuntStunSeconds
}
```

### 3.4 Save Schema v2 Fields
- **Godot (`modes/RunRecordManager.cs` `RunRecordData`):**
  - `public int SchemaVersion { get; set; } = 2;`
  - `public int DispatchXp { get; set; } = 0;`
  - `public int DispatchRank { get; set; } = 1;`
  - `public int Scrap { get; set; } = 0;`
  - `public int LifetimeRivalsWrecked { get; set; } = 0;`
  - `public int LifetimeEndlessTakedowns { get; set; } = 0;`
  - Migration rule in `Load()`: if `data.SchemaVersion < 2`, set `data.SchemaVersion = 2`, compute `data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp)` (stays `1` if `0`), preserve all existing v1 fields verbatim.
- **Web (`localStorage['pain.taxi.v1']` `settings.records`):**
  - `schemaVersion: 2`, `xp: 0`, `rank: 1`, `scrap: 0`, `rivalsWrecked: 0`, `endlessTakedowns: 0`
  - Hydration helper `migrateRecords(raw)` fills missing fields safely when loading existing v1 saves.

---

## 4. Codebase Anchors to Read First

- [modes/FareRules.cs](../../modes/FareRules.cs) (lines 1–17)
- [modes/RunRecordManager.cs](../../modes/RunRecordManager.cs) (lines 1–128)
- [GameManager.cs](../../GameManager.cs) (lines 554–850)
- [Kart.cs](../../Kart.cs) (lines 240–310, 637–712, 1025–1085, 1522–1660)
- [BumperCrate.cs](../../BumperCrate.cs) (lines 1–113)
- [modes/TaxiMode.cs](../../modes/TaxiMode.cs) (lines 375–408, 458–588, 878–935)
- [modes/KartAIController.cs](../../modes/KartAIController.cs) (lines 44–190)
- [modes/EndlessRoadMode.cs](../../modes/EndlessRoadMode.cs) (lines 70–199)
- [world/EndlessRoadRival.cs](../../world/EndlessRoadRival.cs) (lines 208–286)
- [world/EndlessRoadScoreSystem.cs](../../world/EndlessRoadScoreSystem.cs) (lines 53–166)
- [ui/RetroNeonCabShell.cs](../../ui/RetroNeonCabShell.cs) (lines 396–463, 470–524, 664–675, 1560–1650)
- [web/core/Program.cs](../../web/core/Program.cs) · [web/core/TaxiCore.csproj](../../web/core/TaxiCore.csproj) · [tests/harness/WebBake.cs](../../tests/harness/WebBake.cs)
- [web/src/game.js](../../web/src/game.js) · [web/src/city.js](../../web/src/city.js) · [web/src/road.js](../../web/src/road.js) · [web/src/main.js](../../web/src/main.js) · [web/src/view.js](../../web/src/view.js) · [web/test/game.test.js](../../web/test/game.test.js)

---

## 5. Step-by-Step Implementation Plan

### Phase A — Shared Pure C# Rules, WASM Exports & `WebBake.cs`
1. Create `modes/ProgressionRules.cs` with the exact record/method signatures in Section 3.1 (no `using Godot;`).
2. Update `modes/FareRules.cs` to keep `Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill)` and add `Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill, int brawlEvents, float rescuedMultiplier = 1.0f)`.
3. Update `web/core/TaxiCore.csproj` (`<Compile Include="../../modes/ProgressionRules.cs" />`) and `web/core/Program.cs` with the 8 new `[JSExport]` methods from Section 3.2.
4. Update `tests/harness/WebBake.cs` to export `progression` into `config.json`.
5. Run `dotnet build kart_racer.sln --nologo --warnaserror`.

### Phase B — Godot C# Gameplay, Authority, Audio/VFX & Shell UI
1. **Update `modes/RunRecordManager.cs`:**
   - Add v2 fields (`SchemaVersion`, `DispatchXp`, `DispatchRank`, `Scrap`, `LifetimeRivalsWrecked`, `LifetimeEndlessTakedowns`) + null/version migration in `Load()`.
   - Add `AwardProgression(int xp, int scrap, int rivalsWrecked, int endlessTakedowns, out ProgressionRules.RunProgressionSummary summary)` that loads/updates/saves atomically via `ResolvedRecordsFilePath`.
2. **Create `world/BountyCrate.cs` (`Area3D`):**
   - Gold/cyan rotating diamond mesh + `"BOUNTY +$125"` `Label3D` + `15.0f` self-despawn timer (`_Process`).
   - Authority-only `BodyEntered` collection (prefer player karts `peerId < 100`): awards `$125` cash (`GameManager.AwardPayout` + `TaxiMode.AddCashScore`), `+1` Nitrous (`GameManager.TryGrantNitrous(peerId, 1, 3)`), notifies `TaxiMode.RecordBountyCollected(peerId)`, plays `AudioManager.Cue.Cash`, triggers floating text `"+$125 BOUNTY • +25 SCRAP"`, frees cleanly.
   - Ensure `TaxiMode.ClearBountyCrates()` frees all active `BountyCrate` nodes inside `ResetMatch()`, `CompleteEndlessShift()`, and `EndMatch()`.
3. **Wire EMP Shunt (`BumperCrate.cs`, `GameManager.cs`, `Kart.cs`, `TaxiMode.cs`, `KartAIController.cs`):**
   - Extend `GameManager.Weapon`: add `public string WeaponId { get; set; } = "";` (`""` falls back to `"rocket"`/`"assault"`).
   - Implement `GameManager.AddNudgeCharge(int id)`: if `_playerStates.TryGetValue(id, out var state)`, equip `Weapon { Class = WeaponClass.Special, WeaponId = "emp_shunt", Ammo = 1 }` (if not already carrying an undepleted `emp_shunt`), call `SyncWeaponState(id)`, return `true`.
   - In `Kart.ExecuteShot()`, handle `weapon.Class == WeaponClass.Special && weapon.WeaponId == "emp_shunt"`:
     - Server-authoritative sphere overlap radius `8.5f` around `GlobalPosition`: for every other `Kart` (not self), apply `25` damage with attacker attribution, radial `18.0f * Mass` impulse, and `ApplyStun(1.5f)`.
     - Do **not** add panic to `this` kart's `ActivePassenger`.
     - Spawn lightweight expanding cyan `TorusMesh` shockwave ring tween (freed on chain complete!) + play `AudioManager.Cue.Explosion` pitched `1.45f` at `-4.0f` dB.
   - Add `StunTimer` on `Kart.cs` / `KartAIController.cs` so stunned Rivals coast without throttle or boarding for `1.5s`.
   - In `TaxiMode.SpawnWeaponPickups()`, spawn up to `4` `BumperCrate` instances at intersections `pos.Length() >= 90.0f` and free them in `ClearWeaponPickups()`.
4. **Rival Attribution, Wreck Bounties & Rescued Fares (`GameManager.cs`, `Kart.cs`, `TaxiMode.cs`, `PickupZone.cs`):**
   - On `Kart.cs`, add `public int LastAttackerPeerId { get; private set; }` and `public ulong LastAttackAtMs { get; private set; }` + `RecordAttacker(int attackerPeerId)`. Call `RecordAttacker` from `RocketProjectile.cs`, `Kart.FireAssaultShot()`, `EMP Shunt`, and `Kart.OnBodyCollision` when `impactSpeed >= 8.0f`.
   - Track `BrawlEvents` on `Kart.cs`: increment when landing a weapon hit (`Rocket`, `Assault`, `EMP Shunt`) or causing a Rival wreck while `ActivePassenger?.Archetype == CustomerArchetype.ThrillSeeker`; pass `BrawlEvents` and `RescuedMultiplier` (`PickupZone.IsRescuedFare ? 1.25f : 1.0f`) into `FareRules.Calculate(...)`.
   - In `GameManager.ApplyVehicleDamage`, when `id >= 100` (AI Rival) reaches `Health <= 0`:
     - If `kart.LastAttackerPeerId > 0 && Time.GetTicksMsec() - kart.LastAttackAtMs <= 5000`, call `TaxiMode.Instance?.OnRivalWrecked(id, kart.LastAttackerPeerId, kart.GlobalPosition, kart.ActivePassenger)`.
     - In `TaxiMode.OnRivalWrecked(...)`, spawn a `BountyCrate` at wreck pos; if the Rival had a passenger, call `SpawnRescuedPickupZone(wreckPos, stolenCustomer)` (`LoadTime = 0.8f`, `IsRescuedFare = true`).
5. **Fix `TaxiMode` Run Counters + Endless Road XP/Scrap (`TaxiMode.cs`, `EndlessRoadMode.cs`, `EndlessRoadScoreSystem.cs`):**
   - In `TaxiMode`, track `_nearFaresRun`, `_modFaresRun`, `_farFaresRun`, `_cleanVipRun`, `_bountiesRun`, `_cratesRun`, `_highestSingleFareRun`, `_styleTipsRun`, `_lastAwardedShiftIndex`, `_lastAwardedBounties`, `_lastAwardedCrates`.
   - Award incremental progression on `CompleteEndlessShift()` and remaining delta on `EndEndlessRun()` / `ResetMatch()` (only when `_endlessRunActive` and delta > 0), passing real `faresCount` & `styleTips` to `RunRecordManager.CheckAndRecordRun(...)`.
   - In `EndlessRoadMode` & `EndlessRoadScoreSystem`, track `TakedownsCount` and `NearMissCount`. On transition to `RunState.GameOver`, compute `ComputeEndlessRunXp` & `ComputeEndlessRunScrap` and call `RunRecordManager.AwardProgression(...)`, storing last `RunProgressionSummary` for `RetroNeonCabShell` results screen.
6. **UI & Harness (`ui/RetroNeonCabShell.cs`):**
   - Display `RANK <N>` + XP progress bar on the Main Menu header and Results Screen (`+XP • +SCRAP • RANK UP!` banner when earned).
   - Expose `"dispatch_rank"`, `"dispatch_xp"`, `"scrap"`, `"rivals_wrecked_run"` in `ObserveHarnessState()`.
   - Update `_weaponLabel` to display `EMP SHUNT [1]` when armed.

### Phase C — Three.js Web Edition Parity (`web/src/*`)
1. **`web/src/main.js`:**
   - Migrate `settings.records` via `migrateRecords()` (`schemaVersion: 2`, `xp`, `rank`, `scrap`, `rivalsWrecked`, `endlessTakedowns`).
   - Pass `forces.FareV2` into `config.fare` and `forces` XP/Scrap helpers into `game.js` / `finish()`.
   - Show Dispatch Rank & Scrap chip on Home screen (`#panel small` / header) and show `+XP`, `+Scrap`, and `RANK UP!` callout on `finish()` (`end` and `pit` screens).
2. **`web/src/city.js` & `web/src/game.js`:**
   - Add `brawls`, `bountiesCollected`, `cratesBroken`, `nearFares`, `modFares`, `farFares`, `cleanVips` telemetry fields on `g._city` (and `g.takedowns`, `g.nearMisses` in `web/src/road.js`).
   - Give Rivals `hp: 100`, `stunTimer: 0`, `lastAttacker: null`, `lastAttackTime: 0`.
   - Implement `emp_shunt` weapon type in `spawnCratesAndArcade` (`>= 90m` from origin) and `fire(g, dt)` in `web/src/game.js`: radial `8.5m` shockwave dealing `25` dmg + `1.5s` stun + `0` panic.
   - Update `fire()` for `rocket`/`assault` + high-speed player rams (`speed > 14` while boosting/drifting) to damage Rivals; when `r.hp <= 0`, spawn `{ kind: 'bounty', x: r.x, z: r.z, active: true, ttl: 15 }` (and if `r.ai.fare`, spawn a rescued pickup at nearest intersection with `rescued: true, loadTime: 0.8`), reset Rival to depot `(0, 0)` with `stunTimer = 4`.
   - Collect `bounty` items within `4.5m` (`+125` cash/score/total, `+0.35` boost, `bountiesCollected++`, `g.notice('Bounty +$125 · +25 Scrap', 'cash')`).
   - Increment `g._city.brawlEvents` when carrying `thrill` passenger and landing weapon hits or wrecks; pass `brawlEvents` and `fare.rescued ? 1.25 : 1` to `config.fare(...)`.
3. **`web/src/road.js` & `web/src/view.js`:**
   - Track `g.takedowns` and `g.nearMisses` cleanly in `tickRoad`.
   - Add visual support in `web/src/view.js` `marker(kind)` for `bounty` (gold octahedron + cyan torus ring) and `emp_shunt` pickup (`cyan` crate), plus `rescued` pickup gold/pink pulse.

### Phase D — Automated Tests
1. **New Godot Smoke Test `tests/progression_bounty_smoke_test.gd`:**
   - Uses `HarnessProbe.ConfigureScene(..., profile)` and full `_cleanup()` teardown pattern from `tests/single_player_level_smoke_test.gd`.
   - Verifies:
     - `BumperCrate` grants `emp_shunt` (`WeaponClass.Special`); firing damages & stuns nearby Rival without adding player panic.
     - Destroying a Rival holding a passenger spawns a `BountyCrate` AND a rescued `PickupZone`.
     - Collecting `BountyCrate` adds `$125` shift cash + Nitrous.
     - Completing a `ThrillSeeker` fare after weapon hit applies the `+$40` brawl tip (`FareRules.Calculate(..., brawlEvents: 1)`).
     - Failing Shift awards persistent `DispatchXp`, `DispatchRank`, and `Scrap` in `RunRecordManager` (`SchemaVersion == 2`), and preserves pre-existing v1 fields during migration test.
     - Endless Road `GameOver` awards `DispatchXp` and `Scrap`.
2. **Update `web/test/game.test.js`:**
   - Assert `forces.FareV2(2, 2, 50, 50, true, false, 0, 1)` matches `830`, and `forces.FareV2(0, 1, 0, 0, false, true, 2, 1)` adds `+80` brawl tip.
   - Assert `forces.XpForRank(1) === 250`, `forces.RankFromXp(250) === 2`, `forces.ComputeEndlessXp(1500, 2, 5) === 100 + 90 + 40`.
   - Simulate wrecking a Rival with `emp_shunt` in `city.js`, collecting spawned `bounty`, verifying `$125` cash + rescued fare if Rival held one + `bountiesCollected === 1`.

---

## 6. Pitfalls, Invariants & Non-Goals

- **Trap 1 — `TaxiMode.WinningCashTarget` in existing tests:** `tests/single_player_level_smoke_test.gd` relies on starting quota `750` and sets `WinningCashTarget = 100000`. Do **not** alter `WinningCashTarget` (`750`) or `EndlessQuotaStep` (`250`).
- **Trap 2 — `ObjectDB` leaks from spawned `BountyCrate`:** Every spawned `BountyCrate` or transient tween/ring MUST be freed on pickup, despawn, `ResetMatch()`, and `_ExitTree()`.
- **Trap 3 — Double-counting XP across Shifts:** If a player clears Shift 1, buys from Pit Stop, enters Shift 2, and fails Shift 2, Shift 1's XP/Scrap was already banked at Shift 1 clear — only bank the **delta** (`clearedShiftsEnd - lastAwardedShift`) on subsequent events!
- **Trap 4 — `web/test/game.test.js` existing `Fare` test:** Keep `Program.Fare` signature identical so `forces.Fare(2,2,50,50,true,false)` stays `830`.
- **Non-Goals for Stage 01:** Pit Stop Skill Draft cards (Stage 02), Cab Passives (Stage 02), City Districts/Permits (Stage 03), 3-resource crafting (Stage 04), Cosmetics/Achievements (Stage 05).

---

## 7. Verification Commands & Expected Outputs

```sh
dotnet build kart_racer.sln --nologo --warnaserror
# Expected: Build succeeded. 0 Warning(s). 0 Error(s).

"$GODOT" --headless --path . --script res://tests/progression_bounty_smoke_test.gd
# Expected: PASS lines for all assertions, exit code 0, zero ObjectDB leaks

pwsh -File ./tools/dev.ps1 test -GodotPath "$GODOT"
# Expected: All *smoke_test.gd including progression_bounty_smoke_test.gd + 180-frame boot pass cleanly

(cd web && npm run build && npm test && npm run smoke)
# Expected: WebBake + WASM + Vite build pass; all node tests pass; Playwright Chromium smoke passes on desktop & phone (6 touch buttons unblocked)

git diff --exit-code -- project.godot kart_racer.csproj global.json
# Expected: exit code 0 (empty diff)
```

---

## 8. Stage Definition of Done (DoD)

- [ ] `modes/ProgressionRules.cs` created with zero `using Godot;` dependency and compiled into both `kart_racer.sln` and `TaxiCore.wasm`.
- [ ] `FareRules.Calculate` brawl bonus & `rescuedMultiplier` active in both Godot and Web via `TaxiCore.wasm`.
- [ ] `BumperCrate` arms `emp_shunt` (`WeaponClass.Special`) and stuns/damages Rivals with 0 passenger panic in both Godot and Web.
- [ ] Rival wrecks spawn `BountyCrate` (`+$125`, `+25 Scrap`, boost, `+60 XP`) and rescued `PickupZone` if carrying a passenger.
- [ ] `TaxiMode` & `EndlessRoadMode` record accurate fare/tip/XP/Scrap stats into `SchemaVersion = 2` saves without breaking v1 records.
- [ ] Dispatch Rank & Scrap displayed in Godot (`RetroNeonCabShell`) and Web (`web/src/main.js`).
- [ ] `progression_bounty_smoke_test.gd`, full Godot smoke suite, `npm test`, and `npm run smoke` pass cleanly.
- [ ] `docs/loop-roadmap/PROGRESS.md` updated and Stage 01 Handoff Report emitted.
