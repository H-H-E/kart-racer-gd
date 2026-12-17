# Meta-Instructions: Executing the PAIN TAXI Retention Loop Roadmap

This document is the **mandatory operating manual** for any AI agent or engineer implementing Stages `01` through `06` of the PAIN TAXI retention loop roadmap.

---

## 1. Hierarchy of Authority

When instructions appear to conflict, resolve them strictly in this order (highest priority first):

1. **Explicit User Request** in the active conversation.
2. **Repository Governance & Canonical Contracts:** [CONTEXT.md](../../CONTEXT.md), [.github/PROJECT_WORKFLOW.md](../../.github/PROJECT_WORKFLOW.md), [.github/workflows/verify.yml](../../.github/workflows/verify.yml), and [.github/workflows/web.yml](../../.github/workflows/web.yml).
3. **Target Stage Document:** `docs/loop-roadmap/STAGE_XX_*.md`.
4. **This Meta-Instruction Manual:** `docs/loop-roadmap/META_INSTRUCTIONS.md`.
5. **Legacy Docs & Code Comments:** (`todo.md`, `docs/TacticalTaxis_GDD.md`, inline comments) — preserve unrelated docstrings/comments, and update `docs/loop-roadmap/PROGRESS.md` when state changes.

### Canonical Domain Vocabulary ([CONTEXT.md](../../CONTEXT.md))

Always use these exact player-facing and code-facing terms:

| Preferred Term | Meaning | Never Use |
| :--- | :--- | :--- |
| **Endless Run** | Single-player session of consecutive Shifts until Cash Quota failure | Campaign, match (for solo) |
| **Shift** | Timed round within an Endless Run | Level, stage, wave (for solo) |
| **Cash Quota** | Minimum shift cash required to advance | Winning cash target, score target |
| **Fare** | Passenger job from pickup to drop-off | Mission, quest |
| **Rival** | AI taxi driver competing/disrupting during a Shift | Enemy, bot |
| **Pit Stop** | Paused intermission after a cleared Shift | Shop, results screen |

*(Exception: Stage 06's **Co-op Raid** explicitly introduces 3 timed **Waves** inside an online co-op session so players distinguish co-op waves from solo Endless Run Shifts.)*

---

## 2. Mandatory Pre-Flight Checklist (Run Before Editing Any Code)

Execute these 4 steps before creating or editing any source file:

1. **Read Core Context:**
   - [CONTEXT.md](../../CONTEXT.md)
   - [.github/PROJECT_WORKFLOW.md](../../.github/PROJECT_WORKFLOW.md)
   - [web/README.md](../../web/README.md)
   - [docs/loop-roadmap/PROGRESS.md](./PROGRESS.md)
   - The full target `docs/loop-roadmap/STAGE_XX_*.md` file.
2. **Verify Git State & Branch Permissions:**
   - Run `git status --short` and `git branch -vv`.
   - Confirm all prerequisite stages in [PROGRESS.md](./PROGRESS.md) are present on your branch (or merged to `master`).
   - **Rule from [.github/PROJECT_WORKFLOW.md](../../.github/PROJECT_WORKFLOW.md):** Never switch branches, change another branch, merge, rebase, reset, force-push, or rewrite git history without explicit human confirmation. If you are on `master` and want a scoped branch (`codex/loop-stage-XX-...`), ask the human first unless the user already instructed you to create/use a branch.
3. **Probe Available Local Toolchain:**
   Run once at session start and record what is available in your working notes:
   ```sh
   dotnet --version
   which godot godot4 2>/dev/null || echo "GODOT=${GODOT:-unset}"
   node -v && npm -v
   which pwsh xvfb-run 2>/dev/null || true
   git lfs ls-files | head -n 5
   ```
   - Note what CI requires ([.github/workflows/verify.yml](../../.github/workflows/verify.yml)): `.NET 8.0.422` (`global.json`), `Godot 4.6.3-stable-mono`, `pwsh`, `xvfb-run`, Node `22.22+`.
4. **Read Stage Codebase Anchors:**
   - Read every file and line range listed in Section 5 (*Codebase Anchors to Read First*) of the target Stage file **before** writing code. Line numbers in stage docs are anchored to `d6f804b` and may shift slightly after earlier stages land — verify symbol names (`_Ready`, `Calculate`, `Bake`, `tickCity`, etc.) in the current file.

---

## 3. Architectural Invariants (Non-Negotiable Rules)

Violating any of these will break CI (`verify.yml` / `web.yml`), cross-edition parity, or existing save files:

### 3.1 Single Source of Truth in Pure C# (`modes/` → `TaxiCore.wasm` & `WebBake.cs`)
- **Rule:** Put all deterministic rules, progression formulas, XP curves, payout modifiers, catalogs, district classification, loot rolls, and mutator calculations inside pure C# files in `modes/*.cs` with **zero `using Godot;` dependency**.
- **WASM Export:** Include each pure C# file in [web/core/TaxiCore.csproj](../../web/core/TaxiCore.csproj) via `<Compile Include="../../modes/<File>.cs" />` and expose numeric/JSON-returning helpers with `[JSExport]` on `Program` in [web/core/Program.cs](../../web/core/Program.cs).
- **Config Bake:** Serialize static catalogs (skills, cab perks, permits, recipes, achievements, cosmetics, mutators) inside [tests/harness/WebBake.cs](../../tests/harness/WebBake.cs) into `web/public/game/config.json`.
- **Never duplicate formulas in JavaScript:** JS (`web/src/*.js`) reads `config.json` tables and calls `forces.*` exported from `TaxiCore.wasm`.

### 3.2 Dual-Edition Parity (Godot C# ↔ Three.js Web)
- Every stage ships for **both** Godot (`*.cs`, `ui/*.cs`, `tests/*.gd`) and Web (`web/src/*.js`, `web/src/game.css`, `web/test/game.test.js`, `web/test/smoke.mjs`).
- Do **not** mark a stage `Done` in [PROGRESS.md](./PROGRESS.md) if only Godot or only Web is implemented.

### 3.3 Authority, Determinism & Network Safety
- **Godot Authority:** Every gameplay mutation (cash, score, health, bailout, weapon pickup/fire, bounty drops, repairs, permits/skills in match, boss/raid waves) MUST execute only when `!Multiplayer.HasMultiplayerPeer() || Multiplayer.IsServer()`. Clients send intent RPCs (`RpcMode.AnyPeer`) validated by `Multiplayer.GetRemoteSenderId() == OwnerPeerId` and monotonic sequence numbers (`Kart.cs:269-296, 1538-1559`).
- **WebRTC Authority ([web/src/network.js](../../web/src/network.js)):** Host (`this.isHost`) validates distance/bounds/arrays strictly on incoming PeerJS messages (e.g., `Math.abs(x) <= 200`, finite numbers, clamped array lengths) and broadcasts authoritative state.
- **Seeded Randomness:** Never use unseeded `GD.RandRange` or `Math.random()` for run-defining choices (Pit Stop skill drafts, Daily Contracts, Boss Event selection, highway sector hazards, Loot drops). Use deterministic hashes/RNG seeded from `RunSeed` / `g.seed` / `DailyRunSeed()`.

### 3.4 Save Schema Backward Compatibility & Migration
- **Godot save file:** `user://pain_taxi_records.json` resolved via `HarnessProfile.Resolve(...)` in [modes/RunRecordManager.cs](../../modes/RunRecordManager.cs) — **critical** so smoke tests never pollute real player records!
- **Web save key:** `localStorage['pain.taxi.v1']` in [web/src/main.js](../../web/src/main.js#L10-L18). Keep the `'pain.taxi.v1'` storage key unchanged so existing players keep their progress, and migrate in-memory using `records.schemaVersion`!
- **Never delete or rename existing keys:**
  - Godot preserved keys: `BestShiftNumber`, `HighestTotalCash`, `HighestSingleFare`, `TotalFaresDelivered`, `TotalStyleTipsEarned`, `BestEndlessDistance`, `BestEndlessDistanceBySeed`.
  - Web preserved keys: `records.cash`, `records.shift`, `records.distance`, `records.seeds`, `records.fares`.
- **Null-safe deserialization:** Every new `Dictionary`/`List`/`array` property added to `RunRecordData` MUST have a `??= new(...)` guard in `RunRecordManager.Load()` and safe hydration defaults in `web/src/main.js`.
- **Monotonic schema version:** Bump `SchemaVersion` exactly per Stage (`v1 → v2 → ... → v7`) and log every change in [PROGRESS.md](./PROGRESS.md).

### 3.5 CI Build, Leak, Asset & Touch Guardrails
1. **Zero C# warnings:** `dotnet build kart_racer.sln --nologo --warnaserror` and `dotnet build kart_racer.csproj -warnaserror` must emit 0 warnings and 0 errors.
2. **Untouched Project Config Files:** `verify.yml` runs:
   `git diff --exit-code -- project.godot kart_racer.csproj global.json`
   Godot's SDK-style `kart_racer.csproj` automatically compiles all `*.cs` files (except excluded folders). **Do not edit `project.godot`, `kart_racer.csproj`, or `global.json`.**
3. **Zero `ObjectDB` Leaks & Zero `SCRIPT ERROR` in Godot Tests:**
   - Any new Godot smoke test MUST follow `tests/*smoke_test.gd` naming (auto-discovered by [tools/dev.ps1](../../tools/dev.ps1#L165)) and copy the `_cleanup()` teardown pattern from [tests/single_player_level_smoke_test.gd](../../tests/single_player_level_smoke_test.gd#L221-L250) (freeing spawned nodes, releasing audio resources via `HarnessProbe`, awaiting `audio_drain.gd`, calling `CollectManagedResources`).
   - Any dynamic node spawned at runtime (`BountyCrate`, projectiles, hazards, boss cars, particles, labels, timers, tweens) MUST be parented cleanly inside the match/chunk/mode tree and freed on `ResetMatch()`, `Deactivate()`, or `_ExitTree()`.
4. **WebBake Primitive Reflection Trap ([tests/harness/WebBake.cs](../../tests/harness/WebBake.cs#L50-L52)):**
   `WebBake.Settings(...)` only serializes fields with `[Export]` where `FieldType.IsPrimitive` (`int`, `float`, `bool`). Never assume `string[]` or custom structs `[Export]`ed on `TaxiMode`/`Kart` are auto-exported by `Settings()` — serialize explicit objects in `WebBake.Bake()` instead.
5. **GLB Size Cap (< 2.5 MB) & Procedural Assets:**
   [web/test/game.test.js](../../web/test/game.test.js#L21-L25) fails if any `.glb` in `dist/game/` reaches `2,500,000` bytes. Build new props, toppers, underglow, hazards, crates, and rival visual variants using lightweight procedural meshes, shaders, or vertex/material tinting — never drop raw multi-megabyte `.glb` files.
6. **Keep Generated Artifacts Untracked:** Never commit `web/public/`, `web/dist/`, `artifacts/harness/*`, or `artifacts/visual/captures/*`.
7. **Touch Control Reachability ([web/test/smoke.mjs](../../web/test/smoke.mjs#L39-L51)):**
   `smoke.mjs` asserts `document.querySelectorAll('[data-key]').length === 6` and zero blocked touch buttons in both `390x844` (portrait) and `844x390` (landscape). Reuse existing triggers (`fire`, `repair`, `boost`, `drift`) or place HUD badges with `pointer-events: none` so touch controls are never overlapped or altered in count without explicit Stage approval.

---

## 4. Standard Execution Cadence

Execute every stage in these 4 strict phases:

1. **Phase A — Pure C# Rules, WASM Exports & `WebBake.cs`**
   - Implement/extend pure C# modules in `modes/`.
   - Wire into [web/core/TaxiCore.csproj](../../web/core/TaxiCore.csproj) and [web/core/Program.cs](../../web/core/Program.cs).
   - Export static tables/config in [tests/harness/WebBake.cs](../../tests/harness/WebBake.cs).
   - Run `dotnet build kart_racer.sln --nologo --warnaserror` immediately to verify C# compilation before touching scene/UI code.
2. **Phase B — Godot Runtime, Save Migration, Audio/VFX & Shell UI**
   - Update `RunRecordManager.cs`, `GameManager.cs`, `Kart.cs`, `TaxiMode.cs`, `EndlessRoad*.cs`, `TrackBuilder.cs`, `RepairShop.cs`, `ui/RetroNeonCabShell.cs`, and showroom scripts as specified in the stage.
   - Ensure `ObserveHarnessState()` in `ui/RetroNeonCabShell.cs` exposes any new telemetry fields needed by tests/harness.
   - Reuse existing cues from [audio/AudioManager.cs](../../audio/AudioManager.cs) (`Cue` enum) or add synthesized/manifest-checked cues without breaking `audio_manifest_smoke_test.gd` / `audio_system_smoke_test.gd`.
3. **Phase C — Three.js Web Parity**
   - Update `web/src/game.js`, `web/src/city.js`, `web/src/road.js`, `web/src/view.js`, `web/src/scenery.js`, `web/src/network.js`, `web/src/main.js`, `web/src/game.css`, and `web/index.html`.
   - Mirror `AudioManager` cue mappings in `web/src/audio.js` using existing shipped OGG/WAV assets (`ONE_SHOTS`).
   - Run `cd web && npm run build` to verify `WebBake` + WASM publish + `pack.mjs` + Vite bundle succeed.
4. **Phase D — Verification, Cleanup & Handoff**
   - Implement all Godot smoke tests (`tests/*smoke_test.gd`) and Web unit/smoke assertions (`web/test/game.test.js`, `web/test/smoke.mjs`).
   - Run the complete Verification Command Suite (Section 5).
   - Update [PROGRESS.md](./PROGRESS.md) (status, verification columns, schema registry check, and dated session log).
   - Produce the structured Stage Handoff Report (Section 7).

### Handling Partial Local Environments
If a tool required for a full verification gate is absent locally (for example, `GODOT` 4.6.3 Mono binary, `pwsh`, `wasm-tools` workload, or Playwright Chromium):
- Run every check that **is** installed (e.g., `dotnet build`, `node --test`, syntax/schema checks).
- **Never** mark a skipped check as Passed. Record `SKIPPED (missing <tool>)` in both [PROGRESS.md](./PROGRESS.md) and the Stage Handoff Report, and list the exact CI command still required.

---

## 5. Verification Command Reference

Run from `/home/antigravity/codecraft3r/kart-racer-gd` (unless `cd web` is shown):

```sh
# 1. C# Zero-Warning Build (Godot solution + project)
dotnet build kart_racer.sln --nologo --warnaserror

# 2. Toolchain Verification (CI Parity)
pwsh -File ./tools/dev.ps1 verify -GodotPath "$GODOT"
pwsh -NoProfile -File ./tests/harness_runner_tests.ps1

# 3. Godot Import + Full Smoke Test Suite + 180-frame Boot + Leak Diagnostics
pwsh -File ./tools/dev.ps1 test -GodotPath "$GODOT"

# 4. Run a Single Focused Godot Smoke Test Quickly During Iteration
"$GODOT" --headless --path . --script res://tests/single_player_level_smoke_test.gd

# 5. Headful Visual Capture Check (CI Parity)
xvfb-run --auto-servernum pwsh -File ./tools/dev.ps1 capture \
  -GodotPath "$GODOT" -State gameplay \
  -Output artifacts/harness/ci/gameplay.png -TimeoutSeconds 180

# 6. Performance Budget Check (Advisory CI Parity)
xvfb-run --auto-servernum "$GODOT" --path . \
  --perf-scenario=solo-default --perf-output=artifacts/performance/ci \
  --perf-warmup=6 --perf-duration=10
pwsh -File ./tools/check-perf-budget.ps1 -SummaryPath artifacts/performance/ci

# 7. Web Build (C# + Godot WebBake + WASM + Vite) + Unit Tests + Playwright Chromium Smoke
(cd web && npm run build && npm test && npm run smoke)

# 8. WebRTC Two-Peer Room Smoke (Optional, Requires Internet Access to PeerJS Broker)
(cd web && node test/rooms.mjs)

# 9. Clean Config Guardrail Check (Must Output Empty Diff)
git diff --exit-code -- project.godot kart_racer.csproj global.json
git status --short
```

---

## 6. Stop-and-Escalate Triggers

Stop implementing, leave the workspace clean/coherent, and ask the human (or hand back to planning) if **any** of the following occur:

1. **Git Governance Boundary:** You need to switch branches, merge, rebase, reset, or push changes.
2. **Pre-existing Baseline Failure:** A test unrelated to your stage fails on unmodified baseline code.
3. **Config File Conflict:** A feature appears to require editing `project.godot`, `kart_racer.csproj`, or `global.json`.
4. **Performance Budget Regression:** Frame CPU time or draw calls exceed [perf/budgets.json](../../perf/budgets.json) after your stage changes.
5. **GLB Size Budget Breach:** Any generated `web/dist/game/*.glb` exceeds `2.5 MB` (`2,500,000` bytes).
6. **Ambiguous Tuning / Design Fork:** A tuning value or interaction rule conflicts with an already-implemented stage or user feedback.

---

## 7. Stage Handoff Report Template

Every agent completing or pausing a stage MUST end its final message with this exact structure (and mirror the summary into [PROGRESS.md](./PROGRESS.md)):

```markdown
## Stage XX Handoff Report — <Stage Title>
- **Status:** Complete | Partial (Blocked / Interrupted)
- **Branch / Commit:** `<branch>` @ `<sha>`
- **Loop Edges Closed:** <e.g., Minutes Fight→Loot; Hours XP→Rank>

### Changes by Layer
- **Shared Pure C# / WASM / WebBake:** <files + symbols>
- **Godot C# Gameplay & UI:** <files + symbols>
- **Three.js Web Edition:** <files + symbols>
- **Automated Tests:** <new/updated test files>

### Schema & Contract Delta
- **Save SchemaVersion:** `vX → vY` (fields added: `...`)
- **New `TaxiCore.wasm` `[JSExport]`s:** `...`
- **New `WebBake` `config.json` keys:** `...`

### Verification Matrix
| Check | Command | Result | Notes |
| :--- | :--- | :--- | :--- |
| C# Build | `dotnet build kart_racer.sln --nologo --warnaserror` | PASS / FAIL / SKIP | ... |
| Godot Smoke Suite | `pwsh -File ./tools/dev.ps1 test` | PASS / FAIL / SKIP | ... |
| Visual Capture | `pwsh -File ./tools/dev.ps1 capture -State gameplay` | PASS / FAIL / SKIP | ... |
| Web Build & Unit Tests | `cd web && npm run build && npm test` | PASS / FAIL / SKIP | ... |
| Web Chromium Smoke | `cd web && npm run smoke` | PASS / FAIL / SKIP | ... |
| Clean Config Diff | `git diff --exit-code -- project.godot kart_racer.csproj global.json` | PASS / FAIL | ... |

### Open Risks / Next Stage Notes
- <Any skipped checks, edge cases, or tuning feedback for the next agent>
```

---

## 8. Copy-Paste Prompt Library

Use these prompts directly when starting or continuing work on a stage:

### Prompt 1 — Start a New Stage
```text
Implement Stage 0X of the PAIN TAXI retention loop roadmap.
First read docs/loop-roadmap/META_INSTRUCTIONS.md, docs/loop-roadmap/PROGRESS.md, CONTEXT.md, and the complete Stage 0X file under docs/loop-roadmap/.
Follow the Pre-Flight Checklist, read every listed Codebase Anchor before editing, and implement Phases A → B → C → D in order (Pure C#/WASM/WebBake, Godot C#, Three.js Web parity, and automated tests).
Keep project.godot, kart_racer.csproj, and global.json untouched.
When finished, run all available verification commands, update docs/loop-roadmap/PROGRESS.md, and output the Stage Handoff Report.
```

### Prompt 2 — Resume an Interrupted Stage
```text
Resume work on Stage 0X in docs/loop-roadmap/.
Read docs/loop-roadmap/META_INSTRUCTIONS.md, docs/loop-roadmap/PROGRESS.md, the Stage 0X instruction file, and inspect `git status` and `git diff`.
Identify which tasks in Stage 0X Phases A–D are already implemented vs remaining, finish the remaining items without duplicating or regressing completed work, run the full verification matrix, update docs/loop-roadmap/PROGRESS.md, and provide the Stage Handoff Report.
```

### Prompt 3 — Audit & Parity Review Before Merge
```text
Perform a strict audit of Stage 0X against docs/loop-roadmap/STAGE_0X_*.md, docs/loop-roadmap/META_INSTRUCTIONS.md, CONTEXT.md, and CI workflows (.github/workflows/verify.yml and .github/workflows/web.yml).
Verify:
1. All pure-C# rules are shared via TaxiCore.wasm or WebBake.cs (no diverged JS math).
2. Godot and Three.js Web editions match every locked constant, schema field, and UX flow.
3. Save migration cleanly loads older SchemaVersion data without losing legacy records.
4. No ObjectDB leaks, compiler warnings, oversized GLBs (>=2.5MB), or blocked touch controls exist.
Run all local verification commands and report exact Pass/Fail/Gap findings with file:line references.
```

### Prompt 4 — Post-Playtest Balance & Tuning Pass
```text
Adjust tuning constants for Stage 0X based on this playtest feedback: <PASTE FEEDBACK>.
Update the authoritative constants in the pure C# files in modes/ (not hardcoded JS copies), update any affected constants/tables in docs/loop-roadmap/STAGE_0X_*.md, rebuild TaxiCore.wasm and WebBake config.json (`cd web && npm run build`), run all Godot and Web tests, and log the tuning adjustment in docs/loop-roadmap/PROGRESS.md.
```
