# Stage 06: Syndicate Boss Shifts, Online Co-op Raids & Daily Mutators

- **Stage ID:** `STAGE_06`
- **Target Loop Edges Closed:**
  - `Days`: `Hours (Finished Solo Content) ──► New Raids ──("Push yourself Further")──► Hours`
- **Prerequisite Stages:** [Stage 03](./STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md), [Stage 04](./STAGE_04_RESOURCES_AND_CHOP_SHOP_CRAFTING.md), [Stage 05](./STAGE_05_ACHIEVEMENTS_AND_FLEET_COSMETICS.md) (`SchemaVersion == 6`)
- **Suggested Scoped Branch:** `codex/loop-stage-06-boss-shifts-coop-raids`
- **Save Schema Bump:** `v6 → v7`
- **Estimated Files Touched:** ~18 files (2 new C#, 1 new Godot smoke test, ~15 edited across C#, networking, `WebBake.cs`, `web/core/`, `web/src/`, `web/test/`)

---

## 1. Goal & Player Experience

Once players unlock Permits, Craftables, and Tier-3 Skills across Shifts 1–3, the existing Endless Run scales only via `+$250` quota steps and Rival count (`max 6`). Online multiplayer is currently pure PvP (`rivals = 0` in Web PeerJS, no team objective in Godot ENet), and Daily runs exist only on Endless Road.

After **Stage 06**, endgame players have three crisp ways to push themselves further and show off their builds/cosmetics:
1. **Solo Syndicate Boss Shifts (Even Shifts `4, 6, 8…`):** Deterministic pinnacle events (`Syndicate Convoy`, `Blackout Rush Hour`, `Syndicate Turf War`) featuring a **350 HP Boss Limo** and guaranteed Rare+ Cosmetic Rolls.
2. **Online Co-op Raid — "Rush Hour Heist" (2–4 Players, Godot ENet & Web PeerJS):** A 3-Wave co-op mode with shared Team Cash Quotas, host-authoritative AI Enforcers/Gunners/Boss Limo, teammate **Escort Bonuses**, Raid-exclusive cosmetics, and a **Team Podium Screen**.
3. **Daily City Mutator Contracts & Endless Road Pace Ghosts:** Daily seeded City runs with 2 deterministic gameplay mutators, plus lightweight `250 m` split ghosts showing `+ / -` personal-best delta on Endless & Daily Road.

---

## 2. Locked Design & Tuning Tables

### 2.1 Solo Syndicate Boss Shifts (`modes/RaidRules.cs` — Shifts `4, 6, 8…`)

When `shiftNumber >= 4 && shiftNumber % 2 == 0`, select event deterministically: `eventIndex = Math.Abs(runSeed + shiftNumber * 13) % 3`:

| Event ID | Name | Visual & World Rules | Victory / Boss Objective & Reward |
| :--- | :--- | :--- | :--- |
| `syndicate_convoy` (0) | **SYNDICATE CONVOY** | Spawns a **Boss Limo** (`350 HP`, stretched gold/crimson armored chassis, `1.05x` speed) + `2` `Enforcer` escorts patrolling the `Ringway` outer perimeter. Damaging Boss Limo drops `$50` cash sparks every `75 HP` lost. | Wrecking the Boss Limo awards **`+$1,000` instant Cash Quota surge**, **`+100 Contraband Tech`**, `+400 XP`, and **1 guaranteed Rare+ Cosmetic Roll**. |
| `blackout_surge` (1) | **BLACKOUT RUSH HOUR** | Ambient directional light drops to `0.18` energy (`scenery.js` darkens sky); **only VIP & Golden Fares spawn**; `MetroInterceptor` patrols active from `0%` Heat; Cash Quota `1.35x`. | Clearing the Shift grants **`2.0x` Dispatch XP & Resources** + `+150 Scrap`. |
| `turf_war` (2) | **SYNDICATE TURF WAR** | `2x` `WeaponPickup` density; all Rivals spawn as `Enforcer` or `Gunner`; Rival Bounty payouts `2.0x` (`$250`). | Clearing the Shift grants **`+75 Contraband Tech`**, `+350 XP`, and **1 guaranteed Rare+ Cosmetic Roll**. |

### 2.2 Online Co-op Raid — "Rush Hour Heist" (`2–4` Players)

- **Lobby Toggle:** `COMPETITIVE SHIFT (PvP)` vs `RUSH HOUR RAID (CO-OP)` in [`MultiplayerLobby`](../../MultiplayerLobby.cs), [`RetroNeonCabShell`](../../ui/RetroNeonCabShell.cs), and [`web/src/main.js`](../../web/src/main.js#L137-L165).
- **Wave Structure:** 3 sequential **120-second Waves** with a **20-second synchronized Team Pit Stop** countdown between Waves:
  - **Wave 1 (Street Takeover):** Shared Team Cash Quota = `$1,800 * playerCount`. Rivals: `2` `Hustler` + `2` `Enforcer`.
  - **Wave 2 (Armored Lockdown):** Shared Team Cash Quota = `$2,600 * playerCount`. Rivals: `2` `Enforcer` + `2` `Gunner` + `1` `MetroInterceptor`.
  - **Wave 3 (Syndicate Boss Wave):** Shared Team Cash Quota = `$3,500 * playerCount`. Spawns the **350 HP Boss Limo** + `2` `Enforcer` + `2` `Gunner` (capped at `6` total AI Rivals to keep network traffic bounded).
- **Team Synergy Mechanics:**
  - **Shared Bank & Team Quota:** Every player's fare delivery and Rival Bounty adds to the shared Team Cash Quota (while each player still holds personal Pit cash for upgrades between waves).
  - **Escort Bonus:** Any teammate who damages or wrecks a Rival within **`15.0 m`** of an allied player carrying a passenger gains **`+50%` Bounty cash & `+50%` XP**, with HUD callout `"ESCORT BONUS!"`.
- **Raid Completion Rewards (Team clears Wave 3):**
  - Unlocks `badge:syndicate_slayer` (from Stage 05 placeholder) + `150 Contraband Tech` + `500 Dispatch XP`.
  - Triggers **1 Raid-Exclusive Cosmetic Roll** from the Raid Pool (`paint:raid_crimson_chrome`, `topper:syndicate_siren`, `underglow:boss_aura` — registered in `CosmeticCatalog` / `RaidRules`).
  - Opens **Team Podium Screen** showing each player's driver name, badge, customized cab preview, fares delivered, takedowns, and total cash contributed.

### 2.3 Daily City Mutators (`modes/MutatorRules.cs`) & Endless Pace Splits

On any UTC day, `DailyMutators(DailyRunSeed())` selects **2 distinct mutators** from an 8-mutator catalog for the new **DAILY CITY** menu mode:

| ID | Name | Rule Override | Score / XP Mult |
| :--- | :--- | :--- | :---: |
| `all_vips` | **VIP GALA** | `100%` of pickups spawn as `VIP` (`maxDmg = 25`) | `1.20x` |
| `glass_cannons` | **GLASS CANNONS** | Player & Rivals start with `50` max HP; all weapon damage `2.0x` | `1.25x` |
| `double_rockets` | **ORDNANCE SURGE** | All weapon crates drop `6` Rockets; fire cooldown halved | `1.15x` |
| `no_repair_bays` | **NO PIT SERVICE** | Street `RepairShop` bays closed; only Pit Stop repairs between Shifts | `1.30x` |
| `hyper_drift` | **SLIPPERY STREETS** | Drift grip `-20%`, drift speed boost & style tips `2.0x` | `1.20x` |
| `interceptor_swarm` | **HOT PURSUIT** | Heat starts at `100` every Shift (permanent `MetroInterceptor` chase) | `1.35x` |
| `golden_rush` | **GOLD RUSH** | Golden Fare spawn chance `12% → 45%` | `1.15x` |
| `speed_demon` | **OVERDRIVE** | All player cabs `+20%` top speed & acceleration | `1.15x` |

**Endless / Daily Road Personal-Best Pace Splits:**
- Sample elapsed run time (`float seconds`) at every **`250 m`** checkpoint (`250, 500, 750, …`, max 80 splits = `20,000 m`) for `EndlessSplitsBySeed[roadKey]`.
- During subsequent runs on the same seed, display live split delta at each `250 m` crossing (`-1.24s AHEAD` in cyan / `+0.85s BEHIND` in pink) and place a translucent cyan holographic **Pace Gate** on the road ahead at your PB's interpolated Z position (`pbDistAt(elapsedTime)`).

---

## 3. Shared Pure-C#, WASM & `WebBake.cs` Data Contracts

### 3.1 New File: `modes/RaidRules.cs` (Pure C#, No `using Godot;`)

```csharp
using System;

public static class RaidRules
{
    public enum BossEventKind { SyndicateConvoy = 0, BlackoutSurge = 1, TurfWar = 2 }

    public readonly record struct BossEventDef(
        BossEventKind Kind,
        string Id,
        string Name,
        string BannerText,
        float QuotaMultiplier,
        float RewardMultiplier,
        int BossHp);

    public static readonly BossEventDef[] BossEvents =
    {
        new(BossEventKind.SyndicateConvoy, "syndicate_convoy", "SYNDICATE CONVOY", "BOSS LIMO ON RINGWAY — WRECK FOR +$1,000!", 1.00f, 1.50f, 350),
        new(BossEventKind.BlackoutSurge, "blackout_surge", "BLACKOUT RUSH HOUR", "LIGHTS OUT • VIPS ONLY • 2X XP & RESOURCES", 1.35f, 2.00f, 0),
        new(BossEventKind.TurfWar, "turf_war", "SYNDICATE TURF WAR", "HEAVY WEAPONS • 2X BOUNTIES • ARMED RIVALS", 1.15f, 1.75f, 0)
    };

    public const int RaidWaveCount = 3;
    public const double RaidWaveSeconds = 120.0;
    public const double RaidPitSeconds = 20.0;
    public const float EscortRadiusMeters = 15.0f;

    public static bool IsBossShift(int shiftNumber) => shiftNumber >= 4 && shiftNumber % 2 == 0;

    public static BossEventKind SelectBossEvent(int runSeed, int shiftNumber)
        => (BossEventKind)(Math.Abs(runSeed + shiftNumber * 13) % 3);

    public static int RaidQuotaForWave(int wave, int playerCount)
    {
        int players = Math.Clamp(playerCount, 1, 4);
        int basePerPlayer = wave switch { 1 => 1800, 2 => 2600, _ => 3500 };
        return basePerPlayer * players;
    }
}
```

### 3.2 New File: `modes/MutatorRules.cs` (Pure C#, No `using Godot;`)

```csharp
using System;
using System.Text.Json;

public static class MutatorRules
{
    public readonly record struct MutatorDef(string Id, string Name, string Description, float RewardMultiplier);

    public static readonly MutatorDef[] All =
    {
        new("all_vips", "VIP GALA", "100% VIP fares", 1.20f),
        new("glass_cannons", "GLASS CANNONS", "50 max HP; 2x weapon damage", 1.25f),
        new("double_rockets", "ORDNANCE SURGE", "6x Rocket pickups & fast fire", 1.15f),
        new("no_repair_bays", "NO PIT SERVICE", "Street repair bays closed", 1.30f),
        new("hyper_drift", "SLIPPERY STREETS", "2x drift speed & style tips", 1.20f),
        new("interceptor_swarm", "HOT PURSUIT", "Metro Interceptors start active", 1.35f),
        new("golden_rush", "GOLD RUSH", "45% Golden Fare spawn rate", 1.15f),
        new("speed_demon", "OVERDRIVE", "+20% top speed & acceleration", 1.15f)
    };

    public static (int First, int Second) PickDailyMutators(int dailySeed)
    {
        uint h = (uint)dailySeed * 2654435761u;
        int a = (int)(h % (uint)All.Length);
        h = (h ^ (h >> 13)) * 1597334677u;
        int b = (int)(h % (uint)(All.Length - 1));
        if (b >= a) b++;
        return (a, b);
    }

    public static string DailyMutatorsJson(int dailySeed)
    {
        var (a, b) = PickDailyMutators(dailySeed);
        return JsonSerializer.Serialize(new[] { All[a], All[b] });
    }
}
```

### 3.3 `web/core/TaxiCore.csproj`, `Program.cs`, `WebBake.cs` & Schema v7
- Add `RaidRules.cs` and `MutatorRules.cs` to `web/core/TaxiCore.csproj`.
- Add 3 Raid-exclusive cosmetics (`raid_crimson_chrome`, `syndicate_siren`, `boss_aura`) to `modes/CosmeticCatalog.cs` so `CosmeticCatalog` remains the single cosmetic source of truth.
- Add `[JSExport]` on `Program`:
  - `IsBossShift(int shift)` → `bool`
  - `SelectBossEvent(int runSeed, int shift)` → `int`
  - `DailyMutatorsJson(int dailySeed)` → `string`
  - `RaidQuotaForWave(int wave, int playerCount)` → `int`
- Export in `WebBake.cs` `config.json`:
  - `bossEvents = RaidRules.BossEvents`
  - `raid = new { waves = RaidRules.RaidWaveCount, waveSeconds = RaidRules.RaidWaveSeconds, pitSeconds = RaidRules.RaidPitSeconds, escortRadius = RaidRules.EscortRadiusMeters }`
  - `mutators = MutatorRules.All`
- **Save Schema v7 (`RunRecordData` + `localStorage['pain.taxi.v1'].records`):**
  - `SchemaVersion = 7`
  - `int BossShiftsCleared` (`0`)
  - `int CoopRaidsCleared` (`0`)
  - `Dictionary<string, int> DailyCityBestBySeed` (`new()`)
  - `Dictionary<string, float[]> EndlessSplitsBySeed` (`new()`, keyed by `"z:" + seed` in Godot / string seed in Web)

---

## 4. Codebase Anchors to Read First

- [modes/TaxiMode.cs](../../modes/TaxiMode.cs) (lines 143–270, 409–440, 878–1067)
- [MultiplayerManager.cs](../../MultiplayerManager.cs) (lines 79–180)
- [MultiplayerLobby.cs](../../MultiplayerLobby.cs) (lines 1–111)
- [GameManager.cs](../../GameManager.cs) (lines 68–133, 302–420)
- [modes/EndlessRoadMode.cs](../../modes/EndlessRoadMode.cs) (lines 70–175)
- [ui/RetroNeonCabShell.cs](../../ui/RetroNeonCabShell.cs) (lines 374–395, 525–555, 1182–1239)
- [web/src/network.js](../../web/src/network.js) (lines 1–93)
- [web/src/main.js](../../web/src/main.js) (lines 51–68, 137–208)
- [web/src/city.js](../../web/src/city.js) · [web/src/road.js](../../web/src/road.js) · [web/src/view.js](../../web/src/view.js)

---

## 5. Step-by-Step Implementation Plan

### Phase A — Pure C# Endgame Rules, WASM & `WebBake.cs`
1. Create `modes/RaidRules.cs` and `modes/MutatorRules.cs` (zero `using Godot;`).
2. Add the 3 Raid-exclusive cosmetics (`raid_crimson_chrome`, `syndicate_siren`, `boss_aura`) into `modes/CosmeticCatalog.cs`.
3. Wire into `web/core/TaxiCore.csproj`, add `[JSExport]`s in `web/core/Program.cs`, and export `bossEvents`, `raid`, `mutators` in `tests/harness/WebBake.cs`.
4. Run `dotnet build kart_racer.sln --nologo --warnaserror`.

### Phase B — Godot Boss Shifts, Co-op Raid, Daily City & Pace Ghosts
1. **Boss Shifts (`TaxiMode.cs`, `GameManager.cs`, `KartAIController.cs`):**
   - At `StartMatch()` when `_endlessRunActive && RaidRules.IsBossShift(_shiftNumber)`:
     - Select `BossEventKind` deterministically; apply `QuotaMultiplier`.
     - `SyndicateConvoy`: spawn **Boss Limo** (`Kart` with `OwnerPeerId = 199`, `MaxHealth = 350`, `Scale` `1.0x, 1.0x, 1.35x` stretch luxury cab + gold/crimson glow, patrolling `Ringway` waypoints; every `75 HP` lost drops a `$50` mini-bounty; wrecking it awards `$1,000`, `100 Tech`, `400 XP`, and `Rare+` Cosmetic Roll!).
     - `BlackoutSurge`: set `DirectionalLight3D.LightEnergy = 0.18f`, force VIP/Golden pickups, start Heat at `100`, apply `2.0x` XP/Resources.
     - `TurfWar`: double `WeaponPickup` spawns, force `Enforcer`/`Gunner` Rivals, `2.0x` Bounty cash, award `75 Tech` + `Rare+` Cosmetic Roll on Shift clear.
2. **Online Co-op Raid (`MultiplayerManager.cs`, `MultiplayerLobby.cs`, `GameManager.cs`, `TaxiMode.cs`, `RetroNeonCabShell.cs`):**
   - Add `MatchMode` enum (`CompetitiveShift`, `CoopRaid`) synced from host on `SyncSeedRpc` (or companion `SyncMatchConfigRpc`) and selectable in `BuildMultiplayerScreen()` (`HOST RAID (CO-OP)` alongside `HOST RUSH`).
   - In `CoopRaid` mode:
     - `TaxiMode` runs Waves `1..3` (`120s` each) separated by `20s` `MatchPhase.Intermission` Team Pit Stops (`ContinueCoopWave()` runs automatically on timer expiry).
     - Host spawns capped AI Rivals (`<= 6`, including Wave 3 **Boss Limo**) using existing `SpawnPlayerRpc` / snapshot loop (`id >= 100`) so all clients see AI Rivals smoothly!
     - Any player's fare delivery or bounty increments shared `_teamRaidCash`; clearing `RaidQuotaForWave` advances Wave cleanly; clearing Wave 3 triggers `MatchPhase.Finished` **Team Podium** awarding `CoopRaidsCleared++`, `badge:syndicate_slayer`, `150 Tech`, `500 XP`, and a Raid-exclusive cosmetic roll!
     - Track `Escort` bonus (`+50%` XP & bounty if attacker wrecks Rival within `15m` of a teammate carrying a passenger).
3. **Daily City Mutators & Endless Pace Splits (`TaxiMode.cs`, `EndlessRoadMode.cs`, `RunRecordManager.cs`, `RetroNeonCabShell.cs`):**
   - Add `StartDailyCityRun()` button on Main Menu applying `MutatorRules.PickDailyMutators(DailyRunSeed())` and recording `DailyCityBestBySeed`.
   - Record `250 m` timestamps on `EndlessRoadMode`; compare against `RunRecordManager.Load().EndlessSplitsBySeed` to trigger HUD split delta + glowing cyan **Pace Gate** ring on the highway (`_paceGate` node cleaned up in `EndlessRoadDirector.Deactivate()`).

### Phase C — Three.js Web Edition Parity (`web/src/*`)
1. **`web/src/main.js`:**
   - Migrate `pain.taxi.v1` to `schemaVersion: 7` (`bossShifts: 0`, `coopsCleared: 0`, `dailyCity: {}`, `splits: {}`).
   - Add **Daily City** button on Home screen showing active daily mutators (`VIP GALA + OVERDRIVE`).
   - In `online()`, add mode selector (`Competitive PvP` vs `Co-op Raid`), display mode badge to joining drivers before host clicks `Start`.
   - Add **Team Podium** results view for Co-op Raid victory (showing per-driver badge, fares, cash, and Share Run Card).
2. **`web/src/city.js`, `web/src/game.js`, `web/src/network.js`:**
   - Implement `Syndicate Convoy` (350 HP Boss Limo), `Blackout Surge`, and `Turf War` on Shift `4, 6, 8…` + Daily City mutator flags (`g.mutators`).
   - In `web/src/network.js` when `mode === 'raid'`:
     - Host simulates up to `6` AI Rivals (`Hustler`/`Enforcer`/`Gunner`/`BossLimo`), broadcasts `{raid: {wave, quota, teamCash, waveTime, aiCars: [[id,x,z,yaw,kind,hp], ...]}}` at `20 Hz` (validating finite coordinates & `aiCars.length <= 6` on clients).
     - Clients send fare deliveries (`{raidCash: amount}`) and hits (`{raidHit: [aiId, dmg]}`) to host for authoritative validation (`amount <= 2500`, `dmg <= 100`).
     - Shared Team Pit Stop (`20s` countdown) between Waves 1→2→3, then Team Podium on Wave 3 clear.
3. **`web/src/road.js`, `web/src/scenery.js` & `web/src/view.js`:**
   - Record `250 m` splits in `tickRoad`, emit split delta `g.notice('-1.2s PACE!', 'near')`, and pass `paceZ` to `view.js` to position a single reused holographic cyan **Pace Gate** (`TorusGeometry` / arch).
   - Darken sky/fog/sun lighting cleanly during `Blackout Surge` Boss Shift.

### Phase D — Automated Tests
1. **New Godot Smoke Test `tests/endgame_raid_mutators_smoke_test.gd`:**
   - Verifies `RaidRules.IsBossShift(4) == true`, `SelectBossEvent` determinism, `RaidQuotaForWave(3, 2) == 7000`, and `MutatorRules.PickDailyMutators` returns 2 distinct indices.
   - Simulates Shift 4 `syndicate_convoy`, damages & wrecks the `350 HP` Boss Limo, verifies `+$1,000` surge + `100 Tech` + `BossShiftsCleared` persisted in `SchemaVersion == 7`.
   - Simulates Endless Road `250 m` / `500 m` split capture and verifies second run computes non-zero split delta with clean `_cleanup()` (zero `ObjectDB` leaks).
   - Verifies two-instance Godot `CoopRaid` handshake if multiplayer harness available (or authoritative wave progression on local server + registered peer IDs).
2. **Update `web/test/game.test.js`:**
   - Assert `forces.IsBossShift(4)`, `forces.RaidQuotaForWave(2, 3) === 7800`, `forces.DailyMutatorsJson(20261217)` returns 2 distinct mutators.
   - Simulate `syndicate_convoy` Boss Limo wreck in `city.js`, Daily City mutator (`glass_cannons` sets `hp === 50`), and `250 m` pace splits in `tickRoad`.

---

## 6. Pitfalls, Invariants & Non-Goals

- **Trap 1 — WebRTC Bandwidth & Client Bounds Validation (`web/src/network.js`):** Never trust raw client `{raidCash}` or unbounded `{aiCars}` payloads! Host enforces `Number.isFinite`, range bounds (`|x| <= 200`, `|z| <= 200`), array cap `<= 6`, and reasonable per-fare cash ceiling.
- **Trap 2 — Existing Multiplayer Tests (`tests/multiplayer_two_instance_smoke.gd` & `web/test/rooms.mjs`):** Default multiplayer flow MUST remain `CompetitiveShift` unless `CoopRaid` is explicitly selected so existing multiplayer tests pass with zero changes.
- **Trap 3 — `BlackoutSurge` lighting cleanup:** Restore `DirectionalLight3D.LightColor` and `LightEnergy` on `ExitToMainMenu()` / `ResetMatch()` / next Shift so the blackout doesn't bleed into the Main Menu or next run!
- **Trap 4 — `ObjectDB` cleanup for Pace Gate & Boss Limo:** Free `_paceGate` in `EndlessRoadDirector.Deactivate()` and Boss Limo in `GameManager.ResetSoloSession()` / `ResetNetworkSession()`.
- **Non-Goals:** External cloud backend/database accounts (all saves remain local JSON/localStorage + P2P ENet/WebRTC).

---

## 7. Verification Commands & Expected Outputs

```sh
dotnet build kart_racer.sln --nologo --warnaserror
"$GODOT" --headless --path . --script res://tests/endgame_raid_mutators_smoke_test.gd
pwsh -File ./tools/dev.ps1 test -GodotPath "$GODOT"
(cd web && npm run build && npm test && npm run smoke)
# Optional online broker test when internet is available:
(cd web && node test/rooms.mjs)
git diff --exit-code -- project.godot kart_racer.csproj global.json
```

---

## 8. Stage Definition of Done (DoD)

- [ ] `RaidRules.cs` and `MutatorRules.cs` compiled into Godot & `TaxiCore.wasm` and exported via `WebBake.cs`.
- [ ] All 3 Solo Syndicate Boss Shifts (`Syndicate Convoy`, `Blackout Surge`, `Turf War`) playable and rewarding on Shifts `4, 6, 8…` in both Godot and Web.
- [ ] 2–4 player Co-op Raid (`Rush Hour Heist`) works over Godot ENet and Web PeerJS with 3 waves, shared Team Quota, Escort Bonus, Raid cosmetics, and Team Podium.
- [ ] Daily City Mutators (8-mutator pool) and `250 m` Endless/Daily Pace Splits ship on both editions (`SchemaVersion = 7`).
- [ ] `endgame_raid_mutators_smoke_test.gd`, full Godot smoke suite, `npm test`, and `npm run smoke` pass cleanly.
- [ ] `docs/loop-roadmap/PROGRESS.md` marked `Done` across Stages 01–06 and Stage 06 Handoff Report emitted.
