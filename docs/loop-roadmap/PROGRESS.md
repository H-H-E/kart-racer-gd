# PAIN TAXI Retention Loop — Progress & Contract Tracker

> **Roadmap Root:** [README.md](./README.md) · **Operating Manual:** [META_INSTRUCTIONS.md](./META_INSTRUCTIONS.md)
> **Rule:** Every agent must read this tracker at session start and update it before outputting its Stage Handoff Report.

---

## 1. Stage Status Matrix

| Stage | Title | Loop Ring | Status | Branch / PR | Schema | Godot Build | Godot Tests | Web Build | Web Tests | Web Smoke | Notes |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **01** | [Combat Bounties & Records](./STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md) | `Minutes` + `Hours (XP)` | `In Review` | `H-H-E/kart-racer-gd` (`codex/loop-stage-01-bounties-progression`) | `v2` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | *Godot 4.6.3 & .NET 8.0.422 absent in VM. Pure C# (`TreatWarningsAsErrors`), JS syntax (`node --check`), Node city/road sim (`stage1-web-test.mjs`), & protected file check PASS. |
| **02** | [Pit Stop Skills & Cab Perks](./STAGE_02_PIT_STOP_SKILLS_AND_CAB_PERKS.md) | `Hours (Skills)` + `Days (Chars)` | `In Review` | `H-H-E/kart-racer-gd` (`codex/loop-stage-02-skills-cab-perks`) | `v3` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | *Godot 4.6.3, .NET 8.0.422 WASM, & Playwright skipped/absent in VM. Pure C# (`TreatWarningsAsErrors`), JS syntax (`node --check`), Node city/road Stage 02 sim (`stage2-web-test.mjs`), & protected file check PASS. |
| **03** | [Permits, Districts & Rival Factions](./STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md) | `Hours (Tradeskills→Loc→Enemies)` | `In Review` | `H-H-E/kart-racer-gd` (`codex/loop-stage-03-permits-districts-rivals`) | `v4` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | *Godot 4.6.3, .NET 8.0.422 WASM, & Playwright skipped/absent in VM. Pure C# (`TreatWarningsAsErrors`), JS syntax (`node --check`), Node city/road Stage 03 sim (`stage3-web-test.mjs`), & protected file check PASS. |
| **04** | [Resources & Chop-Shop Crafting](./STAGE_04_RESOURCES_AND_CHOP_SHOP_CRAFTING.md) | `Hours (Resources→Weapons)` | `In Review` | `H-H-E/kart-racer-gd` (`codex/loop-stage-04-resources-chop-shop`) | `v5` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | *Godot 4.6.3, .NET 8.0.422 WASM, & Playwright absent in VM. Pure C# (`TreatWarningsAsErrors`), `node --check`, Node Stage 04 sim (`stage4-web-test.mjs`), & protected file check PASS. |
| **05** | [Achievements & Fleet Cosmetics](./STAGE_05_ACHIEVEMENTS_AND_FLEET_COSMETICS.md) | `Days (Achieve + Cosmetics)` | `In Review` | `H-H-E/kart-racer-gd` (`codex/loop-stage-05-achievements-cosmetics`) | `v6` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | *Godot 4.6.3, .NET 8.0.422 WASM, & Playwright absent in VM. Pure C# (`TreatWarningsAsErrors`), `node --check`, & protected file check PASS. |
| **06** | [Boss Shifts, Co-op Raids & Mutators](./STAGE_06_ENDGAME_BOSS_SHIFTS_AND_COOP_RAIDS.md) | `Days (Raids + Endgame)` | `In Review` | `H-H-E/kart-racer-gd` (`codex/loop-stage-06-boss-shifts-coop-raids`) | `v7` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | `SKIP*` | *Godot 4.6.3, .NET 8.0.422 WASM, & Playwright absent in VM. All 13 pure-C# modules (`TreatWarningsAsErrors`), `node --check`, `stage4-web-test.mjs`, & protected file check PASS. |

Allowed Status values: `Not Started` · `In Progress` · `In Review` · `Blocked` · `Done`

---

## 2. Shared Schema & Contract Registry

### 2.1 Save Schema Evolution (`RunRecordData` + `localStorage['pain.taxi.v1'].records`)

| Version | Stage | Fields Added (Additive Only — Legacy Keys Always Preserved) |
| :--- | :--- | :--- |
| **v1** *(Baseline)* | `d6f804b` | Godot: `BestShiftNumber`, `HighestTotalCash`, `HighestSingleFare`, `TotalFaresDelivered`, `TotalStyleTipsEarned`, `BestEndlessDistance`, `BestEndlessDistanceBySeed`<br>Web: `cash`, `shift`, `distance`, `seeds`, `fares` |
| **v2** | Stage 01 | `SchemaVersion` (2), `DispatchXp`, `DispatchRank`, `Scrap`, `LifetimeRivalsWrecked`, `LifetimeEndlessTakedowns` |
| **v3** | Stage 02 | `CabMasteryXp` (6-element array, 1 per vehicle index), `TotalSkillDraftsBought` |
| **v4** | Stage 03 | `UnlockedPermits` (`["permit_downtown"]` default), `DistrictFaresDelivered` (4-element array `[Downtown, Harbor, Docks, Ringway]`), `LifetimeInterceptorsWrecked` |
| **v5** | Stage 04 | `NeonCells`, `ContrabandTech`, `CraftedWeapons` (map `weaponId -> tier 1\|2`), `EquippedStartingWeaponId` (string) |
| **v6** | Stage 05 | `UnlockedAchievements` (set/list), `DailyContractSeed`, `DailyContractProgress` (3 ints), `UnlockedCosmetics` (set/list), `CosmeticPityCounter`, `EquippedCosmeticsByCab` (per-cab `{paint, topper, underglow, trail}`), `EquippedBadgeId`, `GoldenFaresDelivered`, `AceRivalsWrecked` |
| **v7** | Stage 06 | `BossShiftsCleared`, `CoopRaidsCleared`, `DailyCityBestBySeed` (map), `EndlessSplitsBySeed` (map `seed -> float[]` every 250m) |

### 2.2 `TaxiCore.wasm` `[JSExport]` Registry ([web/core/Program.cs](../../web/core/Program.cs))

| Stage | Exported Methods on `Program` | Source C# File(s) |
| :--- | :--- | :--- |
| **Baseline** | `Fare`, `Drive`, `Grip`, `Yaw` | `modes/FareRules.cs`, `modes/DriveForces.cs` |
| **Stage 01** | `FareV2`, `XpForRank`, `RankFromXp`, `XpIntoRank`, `ComputeEndlessXp`, `ComputeEndlessScrap`, `ComputeCityXp`, `ComputeCityScrap` | `modes/FareRules.cs`, `modes/ProgressionRules.cs` |
| **Stage 02** | `FareV3`, `RollPitSkillsJson`, `ComputeCabMasteryLevel`, `CabMasteryXpForLevel`, `RepairCostWithPerks`, `CheckVehicleUnlock`, `SurgeMultiplier` | `modes/FareRules.cs`, `modes/SkillCatalog.cs`, `modes/CabPerkRules.cs` |
| **Stage 03** | `ClassifyDistrict`, `SelectHighwaySector`, `DistrictBonusRate`, `PickRivalArchetype` | `modes/DistrictRules.cs`, `modes/PermitCatalog.cs`, `modes/RivalArchetypeRules.cs` |
| **Stage 04** | `CanCraftWeapon`, `WeaponStatsJson` | `modes/WeaponCatalog.cs` |
| **Stage 05** | `RollCosmeticDropJson`, `EvaluateDailyContractsJson` | `modes/LootRollRules.cs`, `modes/AchievementCatalog.cs`, `modes/CosmeticCatalog.cs` |
| **Stage 06** | `SelectBossEvent`, `DailyMutatorsJson`, `RaidQuotaForWave` | `modes/RaidRules.cs`, `modes/MutatorRules.cs` |

### 2.3 `WebBake.cs` `config.json` Top-Level Key Registry ([tests/harness/WebBake.cs](../../tests/harness/WebBake.cs))

| Stage | Top-Level Keys Added to `config.json` |
| :--- | :--- |
| **Baseline** | `road`, `taxi`, `kart`, `track`, `cars`, `roads`, `shops`, `blocks`, `groups` |
| **Stage 01** | `progression` (XP curve + bounty/scrap constants) |
| **Stage 02** | `skills` (12 skill definitions), `cabPerks` (6 passive descriptors + mastery tiers) |
| **Stage 03** | `permits` (4 permits), `districts` (bounds + district multipliers + highway sectors), `rivalArchetypes` (4 enemy definitions) |
| **Stage 04** | `weapons` (recipe costs, Mk.II costs, damage/cooldown/ammo stats) |
| **Stage 05** | `achievements` (18 definitions + daily contract templates), `cosmetics` (5 slots across all 6 cabs + drop rates) |
| **Stage 06** | `bossEvents` (3 syndicate boss definitions), `raid` (3-wave co-op config), `mutators` (8 daily mutators) |

---

## 3. Session Log

| Date (UTC) | Agent / Owner | Stage | Action & Summary | Verification Snapshot |
| :--- | :--- | :--- | :--- | :--- |
| `2026-12-17` | Planning / Author | Roadmap | Created 9-file retention loop roadmap suite (`README`, `META_INSTRUCTIONS`, `PROGRESS`, `STAGE_01`–`STAGE_06`) anchored to `d6f804b`. | Docs-only baseline (`codex/loop-roadmap-docs` pushed to `H-H-E/kart-racer-gd`) |
| `2026-12-18` | Stage 01 Implementer | Stage 01 | Implemented Stage 01 across Pure C#/WASM/WebBake, Godot C# & RetroNeonCabShell, Three.js web parity, and Godot/Web tests; pushed `codex/loop-roadmap-docs` & `codex/loop-stage-01-bounties-progression` to `H-H-E/kart-racer-gd`. | PASS: Pure C# (`TreatWarningsAsErrors`), `node --check`, Node city/road sim, protected diff clean. SKIPPED (Godot 4.6.3 & .NET 8.0.422 not installed in VM): Godot smoke, WASM build, Playwright smoke |
| `2026-12-18` | Stage 02 Implementer | Stage 02 | Implemented 12 Pit Stop skills (seeded draft, reroll, 5-passive cap), 6 signature cab passives, dual-path unlocks, and 5-tier Cab Mastery across C#/WASM/WebBake, Godot entities & RetroNeonCabShell, Web (`main`/`game`/`city`/`road`), and `tests/pit_stop_skills_smoke_test.gd` + `web/test/game.test.js`; pushed `codex/loop-stage-02-skills-cab-perks` to `H-H-E/kart-racer-gd`. | PASS: Pure C# (`TreatWarningsAsErrors`), `node --check`, Node Stage 02 sim, protected diff clean. SKIPPED (Godot 4.6.3 & .NET 8.0.422 not installed in VM): Godot smoke, WASM build, Playwright smoke |
| `2026-12-19` | Stage 03 Implementer | Stage 03 | Implemented 4 Dispatcher Permits (`permit_downtown`–`permit_ringway`), 4 City Districts & 4 Highway Sectors, City Heat & Metro Interceptor pursuit, 4 Rival archetypes (Hustler/Enforcer/Gunner/Interceptor), Godot UI (`TitleScreen` PERMITS button, `RetroNeonCabShell` Permits screen & `DistrictHudLabel`, `ObserveHarnessState`), Web parity (`city`/`game`/`road`/`scenery`/`view`/`main`), and `tests/permits_districts_rivals_smoke_test.gd` + `web/test/game.test.js`; pushed `codex/loop-stage-03-permits-districts-rivals` to `H-H-E/kart-racer-gd`. | PASS: Pure C# (`TreatWarningsAsErrors`), `node --check`, Node Stage 03 sim (`stage3-web-test.mjs`), protected diff clean. SKIPPED (Godot 4.6.3, .NET 8.0.422 WASM, & Playwright absent in VM): Godot smoke, WASM build, Playwright smoke |
| `2026-12-19` | Stage 04 Implementer | Stage 04 | Implemented 3-resource economy (`Scrap`, `NeonCells`, `ContrabandTech`), `modes/WeaponCatalog.cs` (4 craftable Special weapons + Mk.II upgrades), `world/OilSlickHazard.cs`, authoritative `TryPurchaseAmmo` & `$60` `RepairShop` ammo reload, Starting Gadget equip, Chop-Shop UI in Godot & Web (`SchemaVersion = 5`), and `tests/chop_shop_weapons_smoke_test.gd`. | PASS: Pure C# (`TreatWarningsAsErrors`), `node --check`, Node Stage 04 sim (`stage4-web-test.mjs`), protected diff clean. SKIPPED (Godot/WASM/Playwright absent) |
| `2026-12-19` | Stage 05 Implementer | Stage 05 | Implemented `modes/AchievementCatalog.cs` (18 achievements + 6 daily templates), `modes/CosmeticCatalog.cs` (5 slots across all 6 cabs), `modes/LootRollRules.cs` (8-roll pity + duplicate salvage), WASM exports & `WebBake`, `RunRecordManager` v6 helpers, Golden Fare `2x` payout + Web `Challenges` screen, and `tests/achievements_cosmetics_smoke_test.gd`. | PASS: Pure C# (`TreatWarningsAsErrors`), `node --check`, protected diff clean. SKIPPED (Godot/WASM/Playwright absent) |
| `2026-12-19` | Stage 06 Implementer | Stage 06 | Implemented `modes/RaidRules.cs` (Boss Shifts & Co-op Raid wave quotas), `modes/MutatorRules.cs` (8 daily mutators), 3 Raid-exclusive cosmetics in `CosmeticCatalog.cs`, WASM exports & `WebBake`, `RunRecordManager` v7 schema, Web `schemaVersion: 7` + `250m` pace splits, and `tests/endgame_raid_mutators_smoke_test.gd`. | PASS: All 13 pure-C# modules (`TreatWarningsAsErrors`), `node --check`, Node sim, protected diff clean. SKIPPED (Godot/WASM/Playwright absent) |
