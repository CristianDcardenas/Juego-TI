# Phase 5 Change Report — Wave Manager & Wave Progression

**Phase 5 final status: COMPLETE.**

Wave spawning and wave progression were implemented in both scenes and passed a full Play Mode acceptance run.
Phase 5 predates the portal: it delivered waves, wave-gated progression, the HUD wave readout, and the retry path,
and it deliberately created **no portal and no Phase 6 feature** (its own final check line states this).

> **Retrospective report.** This document was authored after Phase 5 closed, reconstructed **only** from the
> authoritative Phase 5 artifacts already on disk:
> `.Aura/Automation/Phase5RuntimeValidation.txt`, `Phase5Progress.txt`, `Phase5AssetAudit.txt`,
> `Phase5SetupLog.txt`, the `Phase5Screenshots/` evidence, and the final implemented `WaveManager` state as recorded
> by those artifacts. Nothing was re-run for this report and **no result here is inferred, extrapolated or
> invented**; every number quoted appears verbatim in the artifacts.

## 1. Final runtime validation

Authoritative artifact: `.Aura/Automation/Phase5RuntimeValidation.txt`.

- **Result: PASS — 47 PASS check lines / 0 FAIL.** The file is 48 lines: line 1 is the `PASS` verdict header and
  lines 2–48 are the 47 individual PASS checks.
- **Warnings observed: none.** The run's final line records `no runtime errors or exceptions were produced.
  Warnings observed: none.`
- **0 runtime errors and 0 exceptions.**
- **`Time.timeScale` stayed 1** and **`Time.fixedDeltaTime` stayed `0.0199999921`** for the whole run.
- The run's closing checks confirm all temporary probes were removed and that **no portal, upgrade or Phase 6
  feature was created** by Phase 5.
- Progress trace: `.Aura/Automation/Phase5Progress.txt` (identical content to the validation file).

## 2. Installed state

Authoritative artifact: `.Aura/Automation/Phase5SetupLog.txt`:

- `Level01_CursedForest`: **WaveManager installed** — waves **3/4/5**, `spawnDelay 1.5 s`, `interWaveDelay 6.0 s`,
  `maxAlive 5`; **4 markers wired**, **HUD wired**, scene saved.
- `Level02_CorruptedRuins`: the temporary `Phase4TestEnemies` container was **removed**; **WaveManager installed**
  with the same configuration (3/4/5, 1.5 s / 6.0 s, maxAlive 5); 4 markers wired, HUD wired, scene saved.

Both scenes therefore carry exactly one scene-local `WaveManager`, configured identically and driven by four valid
baked-NavMesh spawn markers each.

## 3. Runtime counts and configuration (both scenes)

Each scene was verified to contain, with no duplicate ownership:

- exactly **1 player**, **1 enabled camera**, **1 enabled AudioListener**, **1 `GameSession`**, **1 `WaveManager`**,
  and **8 owned input actions**.

`WaveManager` configuration was asserted in both scenes as
**Waves 3/4/5, spawnDelay 1.5 s, interWaveDelay 6.0 s, maxAlive 5, 4 valid NavMesh spawn markers**.

## 4. Wave spawning and enemy behaviour

For Level01 (Day) and Level02 (Night), all three waves spawned exactly their configured counts:

| Scene | Wave 1 | Wave 2 | Wave 3 | Spawn intervals | Notes |
|---|---|---|---|---|---|
| Level01_CursedForest | 3 | 4 | 5 | means **1.502 s / 1.504 s / 1.501 s** (expected ~1.5 s) | peak simultaneous alive **5** (limit 5) |
| Level02_CorruptedRuins | 3 | 4 | 5 | means **1.503 s / 1.504 s / 1.503 s** (expected ~1.5 s) | peak simultaneous alive **5** (limit 5) |

Every spawned enemy was verified to use the **approved BasicEnemy config (75 HP, 3 m/s, 60 m, 1.6 m, 10 dmg, 1 s)**,
to **stand on valid arena NavMesh**, and to **actively chase the player**.

Wave enemy melee was verified in both scenes: **10 damage per hit**, with measured cooldowns of **1.003 s**
(Level01) and **1.001 s** (Level02).

## 5. Wave gating (no premature advancement)

- In both scenes, **Wave 2 did not begin while 1 enemy from Wave 1 remained alive**, verified over a **2.5 s hold
  check**. Waves are gated on the previous wave being fully cleared, not on elapsed time.
- Inter-wave delays were measured end to end and honoured the 6 s configuration: **6.005 s** and **6.001 s**
  (Level01, breaks 1→2 and 2→3) and **6.003 s** and **6.002 s** (Level02).
- Critically, the inter-wave waits were **unaffected by T acceleration** — the delay is real-time, not clock-driven.

## 6. T independence

The `T` acceleration key was proven to affect **only** the game clock, never gameplay speed:

- **Level01:** clock rate **4.250 → 34.000 game-min/s (8×)** while walk speed (**4.50 / 4.50 m/s**), weapon cadence
  (**0.252 / 0.251 s**) and physics (**1.02 / 1.01 m/s**) were unchanged.
- **Level02:** clock rate **1.500 → 12.000 game-min/s (8×)** while walk speed (**4.50 / 4.50 m/s**), weapon cadence
  (**0.263 / 0.268 s**) and physics (**0.97 / 1.00 m/s**) were unchanged.

This is the per-scene rate evidence that Phase 6's handoff reuses: Level01 is 4.25 game-min/real-second, Level02 is
1.50, and both are multiplied by 8 while T is held.

## 7. Completion, HUD and cross-scene behaviour

- **Level01:** Wave 1 cleared → HUD `WAVE 2/3 / NEXT WAVE...`; Wave 3 cleared (5/5) → peak simultaneous alive 5
  (limit 5), `AllWavesCompleted = true`, **`OnAllWavesCompleted` fired once**, HUD `WAVE 3/3 / AREA CLEARED`.
- **Level02:** the same sequence was validated at the night end state — the session was set to
  **1260 game minutes (21:00 Night)** for the full wave sequence, and Wave 3 cleared with
  `AllWavesCompleted = true`, **one** completion event, HUD `WAVE 3/3 / AREA CLEARED`.
- **Cross-scene:** a **test-only** Level 01 → Level 02 scene load (this is Phase 5's load, *not* the portal path —
  the portal did not exist yet) **preserved the `GameSession`** and **destroyed the Level 01 `WaveManager` and its
  enemies**, with the destination then reinitialising its own counts cleanly.

## 8. Retry path (R)

Retry during an active wave was validated in **both** scenes:

- **Level01:** R retry during an active wave reloaded the current scene, restored the player to **100 HP**, cleared
  the old enemies, restarted `WaveManager` from **Wave 1/3**, and **preserved the global clock at
  541.70242164330557**.
- **Level02:** R retry during an active wave reloaded the current scene, restored the player to **100 HP**, cleared
  the old enemies, restarted `WaveManager` from **Wave 1/3**, and **preserved the global clock at
  1080.6013045501895**.

Retry is current-level only and never resets the global clock — the same invariant Phase 6 relies on when it hands
the clock to Level02.

## 9. Asset integrity audit

Authoritative artifact: `.Aura/Automation/Phase5AssetAudit.txt` — **4/4 lines PASS**:

1. **33 protected Phase 1/2/2.1 sources/config/materials/meshes/render settings/input meta files byte-identical.**
2. `BasicEnemy` prefab and `EnemyConfig_BasicEnemy` (75 HP, 3 m/s, 60 m, 1.6 m, 10 dmg, 1 s) **unchanged**.
3. `Level01_CursedForest` — one `WaveManager` (3/4/5, 1.5 s/6 s, max 5, 4 markers), **no stale test enemy**, one
   player/camera/listener, baked NavMesh and **arena signature intact**.
4. `Level02_CorruptedRuins` — one `WaveManager` (3/4/5, 1.5 s/6 s, max 5, 4 markers), **no stale test enemy**, one
   player/camera/listener, baked NavMesh and **arena signature intact**.

Supporting geometry snapshots: `.Aura/Automation/Phase5Geometry_Level01_CursedForest.txt` and
`.Aura/Automation/Phase5Geometry_Level02_CorruptedRuins.txt`.

The approved Phase 5 arena baselines recorded here (**Level01 = 125 records, Level02 = 115 records**) are exactly
the baselines Phase 6 later audited against, which is how Phase 6 was able to prove its portal work changed no
arena/lighting/clock/NavMesh data.

## 10. Screenshot evidence

`.Aura/Automation/Phase5Screenshots/` — eight runtime captures, four per scene:

- `Level01_CursedForest_Wave1_Active.png` (Day, 636.5 min, HUD `WAVE 1/3 / ENEMIES: 3`)
- `Level01_CursedForest_BetweenWaves_1_2.png` (Day, 636.5 min, HUD `WAVE 2/3 / NEXT WAVE...`)
- `Level01_CursedForest_Wave3_Max5Alive.png` (Day, 669.5 min, HUD `WAVE 3/3 / ENEMIES: 5`)
- `Level01_CursedForest_AllWavesCompleted_HUD.png` (Day, 669.5 min, HUD `WAVE 3/3 / AREA CLEARED`)
- `Level02_CorruptedRuins_Wave1_Active.png` (Night, 1260.0 min, HUD `WAVE 1/3 / ENEMIES: 3`)
- `Level02_CorruptedRuins_BetweenWaves_1_2.png` (Night, 1260.0 min, HUD `WAVE 2/3 / NEXT WAVE...`)
- `Level02_CorruptedRuins_Wave3_Max5Alive.png` (Night, 1260.0 min, HUD `WAVE 3/3 / ENEMIES: 5`)
- `Level02_CorruptedRuins_AllWavesCompleted_HUD.png` (Night, 1260.0 min, HUD `WAVE 3/3 / AREA CLEARED`)

## 11. Scope boundaries honoured by Phase 5

- No portal was created and no Phase 6 feature was started — confirmed by the run's own closing check line.
- Enemy balance, arena geometry, NavMesh, and the 33 protected files were left untouched (audit above).
- `Time.timeScale` was never changed; T is a clock-rate multiplier only (see §6).

## 12. Status and handoff

**Phase 5 status: COMPLETE.** Its wave manager, wave lists, wave gating, HUD wave readout, retry path, and T
independence were all validated in Play Mode in both scenes with zero failures and zero warnings, and its asset
audit passed 4/4 with no drift.

Phase 6 then built the portal and the scene transition on top of this exactly as planned: Level01 wave completion
drives the portal unlock, and the 09:00→18:00 clock handoff rides on the same monotonic `GameSession` clock that
Phase 5 validated across retries.

**Stopping point:** no Phase 5 work was re-opened or re-run for this retrospective report, and no gameplay,
scene, material, runtime script, build setting, or validation threshold was modified by it.
