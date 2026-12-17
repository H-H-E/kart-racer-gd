# PAIN TAXI — Nested Retention Loop Roadmap

> **Baseline Commit:** `d6f804b` (`Merge pull request #25 from codecraft3r/codex/pain-taxi-web`)
> **Canonical Domain Glossary:** [CONTEXT.md](../../CONTEXT.md)
> **Original Design Baseline:** [TacticalTaxis_GDD.md](../TacticalTaxis_GDD.md) · [web/README.md](../../web/README.md)
> **How to Execute Any Stage:** Read [META_INSTRUCTIONS.md](./META_INSTRUCTIONS.md) first, then check [PROGRESS.md](./PROGRESS.md).

This folder contains the complete, agent-executable blueprint for evolving **PAIN TAXI** (both the **Godot 4.6.3 C#** edition and the **Three.js / WASM** Web edition) into a tightly coupled **Minutes → Hours → Days** nested retention loop without sacrificing its immediate Crazy Taxi / Burnout arcade readability.

---

## 1. Text Reference of the Target Retention Loop

```text
================================================================================
DAYS (Long-Term Retention & Meta Loop)
================================================================================
  [Hours] ──► (Finished Solo Content)
                  ├──► [New Characters] ──("Try something new")──────────► [Hours]
                  └──► [New Raids]      ──("Push yourself Further")──────► [Hours]

  [Hours] ──► [Achievements] ──("Change Up How you play")────────────────► [Hours]

  [Hours] ──("Low Chance Unlockables Drive Replay")──► [Cosmetics]
          ◄──("Leads to showing off so you go back to play")──┘

  ------------------------------------------------------------------------------
  HOURS (Session & Progression Loop)
  ------------------------------------------------------------------------------
    [Minutes] ──► [Experience] ──► [Level Up]
        │                              ├──("Grants")──► [New Skills]
        │                              │                    └──("Which add variety to")──► [Minutes]
        │                              │
        │                              └──("Unlocks")──► [New Tradeskills]
        │                                                    └──("Drives you to")──► [New Locations]
        │                                                                                ├──► [New Enemies] ───────────────► [Minutes]
        │                                                                                └──► [New Resources to Obtain]
        │                                                                                         └──► [New Craftable Weapons] ──► [Minutes]

    ............................................................................
    MINUTES (Core Moment-to-Moment Loop)
    ............................................................................
                     ┌──────────────┐
               ┌────►│    Fight     │────┐
               │     └──────────────┘    ▼
        ┌──────────────┐          ┌──────────────┐
        │   Explore    │◄─────────│     Loot     │
        └──────────────┘          └──────────────┘
    ............................................................................
  ------------------------------------------------------------------------------
================================================================================
```

---

## 2. PAIN TAXI Domain Translation Matrix

All roadmap stages preserve PAIN TAXI's strict vocabulary from [CONTEXT.md](../../CONTEXT.md) (`Endless Run`, `Shift`, `Cash Quota`, `Fare`, `Rival`, `Pit Stop`):

| Loop Diagram Node | PAIN TAXI Concrete Feature | Delivered By |
| :--- | :--- | :--- |
| **Minutes: Explore ↔ Fight ↔ Loot** | Scout high-value **Fares** & crates (`Explore`) → Fire weapons, **EMP Shunt** (`BumperCrate`), or ram **Rivals** (`Fight`) → Collect **Bounty Crates**, **Rescued Fares**, Nitrous & **Scrap** (`Loot`) + `ThrillSeeker` combat tips | [Stage 01](./STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md) |
| **Hours: Experience → Level Up** | Persistent **Dispatch XP** & **Dispatch Rank** earned in both **Downtown Shift** and **Endless / Daily Road** (even on quota failure) | [Stage 01](./STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md) |
| **Hours: New Skills → Variety in Minutes** | **Pit Stop Skill Draft** (3 seeded cards + 1 reroll from a 12-skill rank-unlocked pool) replacing the static 4-button Pit Stop | [Stage 02](./STAGE_02_PIT_STOP_SKILLS_AND_CAB_PERKS.md) |
| **Days: New Characters ("Try something new")** | 6 **Signature Cab Passives**, smoothed dual-path cab unlocks, and 5-tier **Cab Mastery** per vehicle | [Stage 02](./STAGE_02_PIT_STOP_SKILLS_AND_CAB_PERKS.md) |
| **Hours: New Tradeskills → New Locations** | 4 **Dispatcher Permits** (`Downtown Standard`, `Waterfront Concierge`, `Night-Haul Contraband`, `Lockdown Interceptor`) unlocking 4 distinct **City Districts** + 4 rotating **Endless Road Biome Sectors** | [Stage 03](./STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md) |
| **Hours: New Locations → New Enemies** | 4 distinct **Rival Archetypes** (`Hustler`, `Enforcer`, `Gunner`, `Metro Interceptor` triggered by player **Heat**) tied to Districts/Shifts/Sectors | [Stage 03](./STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md) |
| **Hours: New Resources → Craftable Weapons** | 3-resource economy (**Scrap Metal**, **Neon Cells**, **Contraband Tech**) + **Garage Chop-Shop** crafting 4 new `WeaponClass.Special` gadgets (`Oil Slick`, `EMP Horn`, `Side-Window Flak`, `Bounty Harpoon`) + Mk.II upgrades + `RepairShop` ammo reload | [Stage 04](./STAGE_04_RESOURCES_AND_CHOP_SHOP_CRAFTING.md) |
| **Days: Achievements ("Change Up How you play")** | 18 playstyle-bending **Dispatch Challenges** + 3 rotating **Daily Contracts** rewarding XP, resources, and exclusive cosmetics | [Stage 05](./STAGE_05_ACHIEVEMENTS_AND_FLEET_COSMETICS.md) |
| **Days: Cosmetics (Low-Chance Unlock → Show Off)** | **Golden Fares** & **Ace Rivals** rolling pity-protected rare drops across 5 cosmetic slots for **all 6 cabs**, replicated over ENet & WebRTC + **Fleet Showroom** + **Run Card** | [Stage 05](./STAGE_05_ACHIEVEMENTS_AND_FLEET_COSMETICS.md) |
| **Days: New Raids ("Push yourself Further")** | **Syndicate Boss Shifts** (Shift 4, 6, 8… solo events), **Rush Hour Heist** (2–4 player Co-op Raid mode in ENet & PeerJS), **Daily City Mutator Contracts**, and **Endless Road Pace Split Ghosts** | [Stage 06](./STAGE_06_ENDGAME_BOSS_SHIFTS_AND_COOP_RAIDS.md) |

---

## 3. Stage Overview & Schema Progression

| Stage | Instruction File | Primary Loop Closed | Schema Version | Depends On |
| :--- | :--- | :--- | :--- | :--- |
| **Stage 01** | [STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md](./STAGE_01_COMBAT_BOUNTIES_AND_RECORDS.md) | `Minutes` Fight→Loot + `Hours` Experience/Rank | `v1 → v2` | Baseline (`d6f804b`) |
| **Stage 02** | [STAGE_02_PIT_STOP_SKILLS_AND_CAB_PERKS.md](./STAGE_02_PIT_STOP_SKILLS_AND_CAB_PERKS.md) | `Hours` Skills + `Days` Cab Passives & Mastery | `v2 → v3` | Stage 01 |
| **Stage 03** | [STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md](./STAGE_03_PERMITS_DISTRICTS_AND_RIVAL_FACTIONS.md) | `Hours` Permits → Districts → Rival Factions | `v3 → v4` | Stage 01, Stage 02 |
| **Stage 04** | [STAGE_04_RESOURCES_AND_CHOP_SHOP_CRAFTING.md](./STAGE_04_RESOURCES_AND_CHOP_SHOP_CRAFTING.md) | `Hours` Resources → Craftable Weapons & Ammo | `v4 → v5` | Stage 01, Stage 03 |
| **Stage 05** | [STAGE_05_ACHIEVEMENTS_AND_FLEET_COSMETICS.md](./STAGE_05_ACHIEVEMENTS_AND_FLEET_COSMETICS.md) | `Days` Achievements, Rare Drops & Fleet Cosmetics | `v5 → v6` | Stage 02, Stage 03, Stage 04 |
| **Stage 06** | [STAGE_06_ENDGAME_BOSS_SHIFTS_AND_COOP_RAIDS.md](./STAGE_06_ENDGAME_BOSS_SHIFTS_AND_COOP_RAIDS.md) | `Days` Boss Shifts, Co-op Raids & Daily Mutators | `v6 → v7` | Stage 03, Stage 04, Stage 05 |

---

## 4. Dependency Graph

```mermaid
flowchart LR
    S0["Baseline d6f804b"] --> S1["Stage 01: Combat Bounties & Dispatch XP (v2)"]
    S1 --> S2["Stage 02: Pit Stop Skills & Cab Perks (v3)"]
    S2 --> S3["Stage 03: Permits, Districts & Rival Factions (v4)"]
    S3 --> S4["Stage 04: 3-Resource Economy & Chop-Shop (v5)"]
    S2 -.->|"Skill & Cab telemetry hooks"| S5["Stage 05: Achievements & Fleet Cosmetics (v6)"]
    S4 --> S5
    S5 --> S6["Stage 06: Boss Shifts, Co-op Raids & Mutators (v7)"]
```

```text
Baseline (d6f804b)
   └─► Stage 01 (v2: Bounties + EMP Shunt + Dispatch XP/Rank + Scrap)
          └─► Stage 02 (v3: 12-Skill Pit Stop Draft + 6 Cab Perks + Cab Mastery)
                 └─► Stage 03 (v4: 4 Permits + 4 Districts + 4 Highway Sectors + 4 Rival Archetypes + Heat)
                        └─► Stage 04 (v5: Scrap/Neon/Tech + 4 Craftable Special Weapons + Mk.II + Ammo Reload)
                               └─► Stage 05 (v6: 18 Achievements + Daily Contracts + Golden Fares/Ace Rivals + 6-Cab Cosmetics)
                                      └─► Stage 06 (v7: Solo Boss Shifts + Online Co-op Raid + Daily City Mutators + Pace Splits)
```

> **Note on Stage 05 early prototyping:** Achievement telemetry hooks (`white_glove`, `zero_pit_ironman`, `drift_king`, `pacifist_highway`) can be wired right after Stage 02/03, **but full Stage 05 completion depends on Stage 03 (`Districts` / `MetroInterceptor`) and Stage 04 (`Side-Window Flak` / 3-resource jackpots)** so every achievement, drop roll, and cosmetic requirement resolves cleanly.

---

## 5. Quick Start

1. Read [META_INSTRUCTIONS.md](./META_INSTRUCTIONS.md) completely before touching code.
2. Check [PROGRESS.md](./PROGRESS.md) for current stage status, schema version, and recent session notes.
3. Open the next `Not Started` / `In Progress` stage document (`STAGE_01` → `STAGE_06`), read every listed codebase anchor, and execute Phases **A → B → C → D** in order.
4. Update [PROGRESS.md](./PROGRESS.md) and emit the Handoff Report before ending your session.
