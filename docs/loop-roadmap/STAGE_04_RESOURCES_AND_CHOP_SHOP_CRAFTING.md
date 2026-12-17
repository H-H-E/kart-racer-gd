# Stage 04: 3-Resource Economy, Craftable Special Weapons & Chop-Shop

- **Stage ID:** `STAGE_04`
- **Target Loop Edges Closed:**
  - `Hours`: `New Locations ──► New Resources to Obtain ──► New Craftable Weapons ──► Minutes`
- **Prerequisite Stages:** [Stage 01](./STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md), [Stage 03](./STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md) (`SchemaVersion == 4`)
- **Suggested Scoped Branch:** `codex/loop-stage-04-resources-chop-shop`
- **Save Schema Bump:** `v4 → v5`
- **Estimated Files Touched:** ~16 files (1 new C#, 1 new Godot projectile/hazard helper if needed, 1 new Godot smoke test, ~13 edited across C#, WebBake, `web/core/`, `web/src/`, `web/test/`)

---

## 1. Goal & Player Experience

Even after unlocking Districts and Rivals in Stage 03, players only pick up two street weapons (`Rocket` and `Assault`), `WeaponClass.Special` is mostly limited to the temporary `BumperCrate` EMP Shunt, and [`GameManager.TryPurchaseAmmo`](../../GameManager.cs#L833-L843) sits unused. Meanwhile, [TacticalTaxis_GDD.md](../TacticalTaxis_GDD.md#L51) originally promised driver-side window combat and an economy-driven weapon/repair loop.

After **Stage 04**:
1. **Every District & Rival feeds a specific crafting resource:**
   - **Scrap Metal** (`Scrap` migrated cleanly) → dropped by `Enforcers`, Docks crates, and Endless Road wrecks.
   - **Neon Cells** → earned in **Neon Harbor** fares/pickups and **Waterfront Causeway** highway boost pickups.
   - **Contraband Tech** → dropped by `Gunners`, `Metro Interceptors`, **Lockdown Ringway** fares, Shift 3+ clears, and `2,000 m+` highway milestones.
2. **Garage Chop-Shop:** Players spend resources in a new **Chop-Shop** tab to permanently craft **4 tactical `WeaponClass.Special` gadgets** (and upgrade each to **Mk.II**), unlocking them into street `WeaponPickup` pools and allowing **1 equipped Starting Gadget** on Shift 1!
3. **Repair Bays double as Ammo Depots:** Stopping at a [`RepairShop`](../../RepairShop.cs) tops off your equipped weapon magazine for `$60` alongside or independent of hull repair.

---

## 2. Locked Design & Tuning Tables

### 2.1 3-Resource Economy & Drop Table

| Resource | Save Key (`v5`) | Downtown Sources | Endless / Daily Road Sources |
| :--- | :--- | :--- | :--- |
| **Scrap Metal** | `Scrap` *(kept key name for compatibility; UI displays `SCRAP`)* | Bounty Crates (`25`, `50` vs `Enforcer`), Docks fares (`+35`), Destructible Crates (`10`), Shift clear (`30 * shift`) | `1` per `40 m`, `+15` per takedown (`+25%` in Viaduct sector) |
| **Neon Cells** | `NeonCells` | Harbor fare delivered (`+15`), Harbor street pickups/crates (`+10`), Boost pickups (`+5`) | `Boost` pickups (`+6`), Waterfront sector (`+20` per `1,000 m` crossed) |
| **Contraband Tech** | `ContrabandTech` | `Gunner` wreck (`+15`), `MetroInterceptor` wreck (`+30`), Ringway fare delivered (`+20`), Shift 3+ clear (`+25`) | `Gunner`/`Interceptor` highway takedown (`+15`), every `2,000 m` milestone (`+25`) |

### 2.2 Four Craftable Weapons & Mk.II Upgrades (`modes/WeaponCatalog.cs`)

| ID | Name | Craft Cost (`Mk.I`) | Upgrade Cost (`Mk.II`) | Charges (`Mk.I / Mk.II`) | Mechanics & Combat Identity |
| :--- | :--- | :--- | :--- | :---: | :--- |
| `oil_slick` | **OIL SLICK DROPPER** | `100 Scrap, 40 Neon` | `150 Scrap, 60 Tech` | `4 / 6` | Drops slick (`3.2m` radius; Mk.II `4.4m`) `2.8m` behind cab for `12s`. Pursuing Rivals crossing it spin out (`2.2s` stun), take `20` dmg, and count as attacker-attributed. `0` player panic! |
| `emp_horn` | **EMP HORN** | `80 Scrap, 90 Neon` | `120 Neon, 80 Tech` | `3 / 4` | `11m` (`Mk.II: 14m`) radial pulse disabling Rivals for `2.5s`, dealing `30` dmg, **cancelling Rival boarding**, and stealing `+1` Nitrous (`+0.25` boost Web) per hit Rival (`Mk.II`). `0` passenger panic. |
| `side_flak` | **SIDE-WINDOW FLAK** | `140 Scrap, 60 Tech` | `200 Scrap, 120 Tech` | `6 / 9` | Fires a `45°` shotgun cone out the **driver-side left/right window** (auto-picks side nearest Rival within `24m`, defaults left if none), dealing `35` (`Mk.II: 45`) dmg + `22` lateral shove impulse. Honors `TacticalTaxis_GDD.md:51`! |
| `magnet_harpoon` | **BOUNTY HARPOON** | `100 Neon, 100 Tech` | `160 Neon, 160 Tech` | `3 / 4` | Fires forward `32m` tether (`28°` cone); yanks target Rival off-line (`-50%` speed for `2.0s`), deals `25` dmg, and **immediately transfers `$75` cash (`Mk.II: $110`) + `15 Scrap` to the player** even without wrecking! |

**Unlock & Loadout Rules:**
- Crafting `Mk.I` unlocks the weapon permanently:
  1. It enters the city's [`WeaponPickup`](../../world/WeaponPickup.cs) pool (`Rocket`, `Assault`, plus all player-crafted `Special` IDs).
  2. You can equip **1 crafted weapon** in the Garage Chop-Shop as your **Starting Gadget** (`EquippedStartingWeaponId`), spawning with it on Shift 1!
- Upgrading to `Mk.II` buffs every future pickup and starting spawn of that weapon to `Tier 2` stats.

### 2.3 RepairShop Ammo Reload Contract
- **Cost:** `$60` flat (`AmmoReloadCost = 60`).
- **Behavior:** When a player stops in a [`RepairShop`](../../RepairShop.cs) (or Web repair pad) with an equipped weapon below its max magazine (`weapon.Ammo < maxAmmo`), the bay automatically repairs hull AND reloads ammo to full (charging `RepairCost + 60` if damaged, or `$60` standalone if at `100 HP` and missing ammo — only when not carrying a passenger). Uses `GameManager.TryPurchaseAmmo`.

---

## 3. Shared Pure-C#, WASM & `WebBake.cs` Data Contracts

### 3.1 New File: `modes/WeaponCatalog.cs` (Pure C#, No `using Godot;`)

```csharp
using System;
using System.Text.Json;

public static class WeaponCatalog
{
    public const int AmmoReloadCost = 60;

    public readonly record struct WeaponDef(
        string Id,
        string Name,
        string DropHint,
        int CraftScrap,
        int CraftNeon,
        int CraftTech,
        int UpgradeScrap,
        int UpgradeNeon,
        int UpgradeTech,
        int AmmoMk1,
        int AmmoMk2,
        int DamageMk1,
        int DamageMk2,
        float Range,
        float CooldownSeconds);

    public static readonly WeaponDef[] Craftables =
    {
        new("oil_slick", "OIL SLICK DROPPER", "Scrap: Enforcers/Docks • Neon: Harbor", 100, 40, 0, 150, 0, 60, 4, 6, 20, 25, 3.2f, 0.45f),
        new("emp_horn", "EMP HORN", "Scrap: Docks • Neon: Harbor/Highway", 80, 90, 0, 0, 120, 80, 3, 4, 30, 35, 11.0f, 0.55f),
        new("side_flak", "SIDE-WINDOW FLAK", "Scrap: Docks • Tech: Gunners/Ringway", 140, 0, 60, 200, 0, 120, 6, 9, 35, 45, 24.0f, 0.35f),
        new("magnet_harpoon", "BOUNTY HARPOON", "Neon: Harbor • Tech: Gunners/Interceptors", 0, 100, 100, 0, 160, 160, 3, 4, 25, 35, 32.0f, 0.50f),
    };

    public static WeaponDef? Find(string id) { /* ... */ }

    public static bool CanCraftOrUpgrade(string id, int currentTier, int scrap, int neon, int tech)
    {
        WeaponDef? def = Find(id);
        if (def == null || currentTier >= 2) return false;
        if (currentTier <= 0)
            return scrap >= def.Value.CraftScrap && neon >= def.Value.CraftNeon && tech >= def.Value.CraftTech;
        return scrap >= def.Value.UpgradeScrap && neon >= def.Value.UpgradeNeon && tech >= def.Value.UpgradeTech;
    }

    public static string WeaponStatsJson(string id, int tier)
    {
        WeaponDef? def = Find(id);
        if (def == null) return "{}";
        bool mk2 = tier >= 2;
        return JsonSerializer.Serialize(new {
            id = def.Value.Id,
            name = def.Value.Name,
            ammo = mk2 ? def.Value.AmmoMk2 : def.Value.AmmoMk1,
            damage = mk2 ? def.Value.DamageMk2 : def.Value.DamageMk1,
            range = def.Value.Range,
            cooldown = def.Value.CooldownSeconds,
            tier = mk2 ? 2 : 1
        });
    }
}
```

### 3.2 `web/core/TaxiCore.csproj`, `Program.cs`, `WebBake.cs` & Schema v5
- Add `WeaponCatalog.cs` to `web/core/TaxiCore.csproj`.
- Add `[JSExport]` on `Program`:
  - `CanCraftWeapon(string id, int currentTier, int scrap, int neon, int tech)` → `bool`
  - `WeaponStatsJson(string id, int tier)` → `string`
- Export in `WebBake.cs` `config.json`:
  - `weapons = new { ammoReloadCost = WeaponCatalog.AmmoReloadCost, craftables = WeaponCatalog.Craftables }`
- **Save Schema v5 (`RunRecordData` + `localStorage['pain.taxi.v1'].records`):**
  - `SchemaVersion = 5`
  - `int NeonCells` (`0`)
  - `int ContrabandTech` (`0`)
  - `Dictionary<string, int> CraftedWeapons` (`new()`, values `1` or `2`; null-guarded in `Load()`)
  - `string EquippedStartingWeaponId` (`""`)
  - Migration rule: keep `Scrap` intact (`ScrapMetal` alias property `[JsonIgnore]` in C# if helpful so `Scrap` JSON key never breaks v2–v4 saves!).

---

## 4. Codebase Anchors to Read First

- [GameManager.cs](../../GameManager.cs) (lines 670–735, 809–849)
- [Kart.cs](../../Kart.cs) (lines 1522–1659)
- [world/WeaponPickup.cs](../../world/WeaponPickup.cs) (lines 1–170)
- [RepairShop.cs](../../RepairShop.cs) (lines 264–310, 442–491)
- [modes/TaxiMode.cs](../../modes/TaxiMode.cs) (lines 375–408)
- [modes/RunRecordManager.cs](../../modes/RunRecordManager.cs)
- [ui/RetroNeonCabShell.cs](../../ui/RetroNeonCabShell.cs) (lines 946–1055)
- [web/src/game.js](../../web/src/game.js) (lines 56–70) · [web/src/city.js](../../web/src/city.js) · [web/src/main.js](../../web/src/main.js) · [web/src/view.js](../../web/src/view.js)

---

## 5. Step-by-Step Implementation Plan

### Phase A — Pure C# Catalog, WASM & `WebBake.cs`
1. Create `modes/WeaponCatalog.cs` (zero `using Godot;`).
2. Add `WeaponCatalog.cs` to `web/core/TaxiCore.csproj` and add `CanCraftWeapon` + `WeaponStatsJson` `[JSExport]`s in `web/core/Program.cs`.
3. Update `tests/harness/WebBake.cs` to export `weapons`.
4. Run `dotnet build kart_racer.sln --nologo --warnaserror`.

### Phase B — Godot Resources, 4 Craftable Weapons, Ammo Reload & Chop-Shop UI
1. **Update `modes/RunRecordManager.cs`:**
   - Add v5 fields (`NeonCells`, `ContrabandTech`, `CraftedWeapons`, `EquippedStartingWeaponId`) + migration (`SchemaVersion = 5`).
   - Add `AwardResources(int scrapDelta, int neonDelta, int techDelta)` and `TryCraftOrUpgradeWeapon(string weaponId)` and `TryEquipStartingWeapon(string weaponId)`.
2. **Resource Drops (`GameManager.cs`, `TaxiMode.cs`, `EndlessRoadMode.cs`, `EndlessRoadPickup.cs`, `BountyCrate.cs`):**
   - Extend `BountyCrate` to carry `ScrapAmount`, `NeonAmount`, `TechAmount` determined by Rival archetype (`Enforcer`: `50 Scrap`; `Gunner`: `15 Tech`; `Interceptor`: `30 Tech`).
   - Award `NeonCells` on Harbor fares (`+15`) / Boost pickups (`+6`), and `ContrabandTech` on Ringway fares (`+20`), Shift 3+ clears (`+25`), and Endless Road `2,000m`+ crossings (`+25`).
3. **Implement the 4 `WeaponClass.Special` Weapons (`Kart.cs`, `GameManager.cs`, `WeaponPickup.cs`, `world/OilSlickHazard.cs`):**
   - Extend `GameManager.Weapon` with `public string WeaponId` and `public int Tier` (`1` or `2`), `public int MaxAmmo`. Sync `WeaponId` and `Tier` in `SyncPlayerStateRpc`.
   - When starting solo/city session (`GameManager.StartSoloSession()`), if `records.EquippedStartingWeaponId` is crafted (`tier >= 1`), equip it immediately for `peerId == 1`.
   - In `TaxiMode.SpawnWeaponPickups()` and `WeaponPickup.cs`, include player's crafted `WeaponId`s in the random street pickup rotation (using `RunSeed + count * 37` deterministic pick) and apply `Tier` stats + `overclocked_ordnance` ammo multiplier.
   - Implement `ExecuteShot()` handlers for all 4 `WeaponId`s:
     - `oil_slick`: spawn lightweight `world/OilSlickHazard.cs` (`Area3D` box/disc, `12s` TTL, tracked in `TaxiMode` & cleaned up on `ResetMatch()`/`_ExitTree()`), triggering `2.2s` spinout/stun + `20`/`25` dmg + attacker attribution on Rivals.
     - `emp_horn`: radial `11m`/`14m` pulse, `30`/`35` dmg, `2.5s` stun, clears nearby Rival boarding timers, grants `+1` Nitrous per hit Rival (`Mk.II`), `0` player panic; play `AudioManager.Cue.Warning` + expanding cyan ring VFX.
     - `side_flak`: find nearest Rival within `24m` to choose driver-left (`-Basis.X`) or passenger-right (`+Basis.X`); cone check (`dot >= cos(22.5°)`) hits all Rivals in cone (`35`/`45` dmg + `22 * Mass` lateral shove + `AssaultFire` cue + brief muzzle cone mesh).
     - `magnet_harpoon`: forward `32m` check (`dot >= cos(14°)`); slows hit Rival `-50%` for `2.0s`, deals `25`/`35` dmg, draws brief cyan beam line (`0.25s`), awards `$75` (`$110` Mk.II) cash + `15 Scrap` instantly.
4. **Wire `RepairShop` Ammo Reload (`RepairShop.cs`, `GameManager.cs`):**
   - Refactor `GameManager.TryPurchaseAmmo(int id, int cost)` (keep old 3-arg signature `[Obsolete]` or forward to new authority-safe version reading `state.CurrentWeapon` server-side!) to restore `CurrentWeapon.Ammo = CurrentWeapon.MaxAmmo`.
   - In `RepairShop._PhysicsProcess` / `CompleteRepair` / `TryGetPromptForLocalKart`, allow stopping when `health < 100 || needsAmmo`, display `"PIT STOP — REPAIR & RELOAD $X"` or `"AMMO RELOAD $60"`, and execute both cleanly.
5. **Garage Chop-Shop UI (`ui/RetroNeonCabShell.cs`):**
   - Add a `CHOP SHOP` button on Main Menu / Garage that opens a dedicated Chop-Shop view (or toggle panel inside Garage) listing `SCRAP / NEON / TECH` balances, the 4 craftable gadgets with costs & `DropHint` strings, `[CRAFT]` / `[UPGRADE MK.II]` buttons, and `[EQUIP STARTING]` toggle.
   - Update gameplay `_weaponLabel` to display `OIL SLICK [4]`, `EMP HORN [3]`, `SIDE FLAK [6]`, `HARPOON [3]`.

### Phase C — Three.js Web Edition Parity (`web/src/*`)
1. **`web/src/main.js`:**
   - Migrate `pain.taxi.v1` to `schemaVersion: 5` (`neon: 0`, `tech: 0`, `crafted: {}`, `startingWeapon: ''`).
   - Add **Chop Shop** button & screen (`chopShop()`): render `SCRAP / NEON / TECH` totals, craft/upgrade buttons using `forces.CanCraftWeapon`, and starting weapon selector.
   - Pass `records.crafted` and `records.startingWeapon` into `create(config, mode, seed, settings, events)`.
2. **`web/src/game.js`, `web/src/city.js`, `web/src/road.js` & `web/src/view.js`:**
   - Equip `startingWeapon` at `initCity(g)` when set and crafted.
   - Implement `oil_slick`, `emp_horn`, `side_flak` (lateral cone!), and `magnet_harpoon` inside `fire(g, dt)` in `web/src/game.js`, plus active `oil_slick` hazard items in `city.js` (`ttl: 12`, spinout `2.2s` stun).
   - Award `NeonCells` & `ContrabandTech` in `city.js` & `road.js` matching Section 2.1 and save them in `finish()`.
   - Update `updateRepairShop(g, dt)` in `web/src/city.js` to reload depleted/partial weapons for `$60` even at `100 HP`.
   - Render `oil_slick` puddles and brief harpoon/flak/EMP visual pulses in `web/src/view.js` using pooled lightweight geometries.

### Phase D — Automated Tests
1. **New Godot Smoke Test `tests/chop_shop_weapons_smoke_test.gd`:**
   - Verifies v4 → v5 migration preserves `Scrap` & adds `NeonCells`/`ContrabandTech`.
   - Crafts all 4 weapons & upgrades one to Mk.II, equips starting gadget, launches solo session and verifies starting weapon armed.
   - Fires `oil_slick` (hits following Rival), `emp_horn` (stuns without panic), `side_flak` (hits lateral Rival), `magnet_harpoon` (awards `$75` cash + `15 Scrap`).
   - Verifies `RepairShop` reloads partial weapon ammo at `100 HP` for `$60`.
2. **Update `web/test/game.test.js`:**
   - Assert `forces.CanCraftWeapon` and `forces.WeaponStatsJson` for Mk.I & Mk.II.
   - Simulate equipping `side_flak` & `magnet_harpoon` in `city.js`, firing laterally/forward against a Rival, and repairing/reloading at a `repairShop`.

---

## 6. Pitfalls, Invariants & Non-Goals

- **Trap 1 — `GameManager.TryPurchaseAmmo(int, Weapon, int)` security note in `todo.md:228`:** Keep the old signature forwarding or replace caller-supplied weapon trust by looking up `state.CurrentWeapon` authoritatively server-side!
- **Trap 2 — `ObjectDB` leaks from `OilSlickHazard` & shot VFX:** Every spawned hazard node or flash/beam mesh MUST be tracked in `TaxiMode` and `QueueFree()`d in `ResetMatch()` and `CompleteEndlessShift()`.
- **Trap 3 — Preserving `BumperCrate` EMP Shunt (`Stage 01`):** Do **not** overwrite `emp_shunt` with `emp_horn`; `emp_shunt` remains the free 1-charge street pickup (`WeaponId = "emp_shunt"`), while `emp_horn` is the crafted 3/4-charge weapon (`WeaponId = "emp_horn"`).
- **Non-Goals for Stage 04:** Achievements, Daily Contracts, Golden Fares, and Fleet Cosmetics (Stage 05); Boss Limo / Co-op Raid (Stage 06).

---

## 7. Verification Commands & Expected Outputs

```sh
dotnet build kart_racer.sln --nologo --warnaserror
"$GODOT" --headless --path . --script res://tests/chop_shop_weapons_smoke_test.gd
pwsh -File ./tools/dev.ps1 test -GodotPath "$GODOT"
(cd web && npm run build && npm test && npm run smoke)
git diff --exit-code -- project.godot kart_racer.csproj global.json
```

---

## 8. Stage Definition of Done (DoD)

- [ ] `modes/WeaponCatalog.cs` compiled into Godot & `TaxiCore.wasm` and exported via `WebBake.cs`.
- [ ] `Scrap`, `NeonCells`, and `ContrabandTech` drop from their assigned Districts, Rivals, and Highway Sectors in both Godot and Web.
- [ ] All 4 craftable weapons (`oil_slick`, `emp_horn`, `side_flak`, `magnet_harpoon`) + Mk.II upgrades + Starting Gadget equip + `RepairShop` `$60` ammo reload work identically in Godot and Web.
- [ ] Garage Chop-Shop UI ships in both Godot and Web (`SchemaVersion = 5`).
- [ ] `chop_shop_weapons_smoke_test.gd`, full Godot smoke suite, `npm test`, and `npm run smoke` pass cleanly.
- [ ] `docs/loop-roadmap/PROGRESS.md` updated and Stage 04 Handoff Report emitted.
