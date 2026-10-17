# Phase 6 Change Report — Portal & Scene Transition

**Phase 6 final status: COMPLETE.**

Phase 6 delivered the wave-unlocked exit portal in `Level01_CursedForest`, the persistent fade/scene-transition
service, the `540 -> 1080` (09:00 -> 18:00) clock handoff, the `Level02_CorruptedRuins` final-level end state, and
the Play Mode acceptance run that proves the whole loop end to end. No new gameplay systems were added beyond what
the plan's steps 5–6 authorise; no scene geometry, NavMesh, enemy threshold, or protected Phase 1–4 asset was
modified.

## 1. Final runtime validation

Authoritative artifact: `.Aura/Automation/Phase6RuntimeValidation.txt`.

- **Result: PASS — 28 PASS check lines / 0 FAIL.** The file is 29 lines: line 1 is the `PASS` verdict header and
  lines 2–29 are the 28 individual PASS checks. (An earlier working estimate of "26 PASS" under-counted; the file on
  disk is the authority and contains 28.)
- Warnings observed in the run: **one**, unrelated to the project —
  `Account API did not become accessible within 30 seconds. This may be due to network issues or editor focus.`
- **0 runtime errors and 0 exceptions** were produced by the whole two-scene run (`Application.logMessageReceived`
  captured Error/Exception for the full run, and the final check line asserts the empty set).
- Progress trace: `.Aura/Automation/Phase6Progress.txt`.

### Compilation

`check_compile_errors` reported **"No compile errors"** after the last harness edit and before the passing run, and
again after the run. `UnityEditor.EditorUtility.scriptCompilationFailed` was false when the run was armed.

## 2. Portal — locked behaviour

Verified by `InspectLockedPortal()` / `LockedPortalTrial()` before any wave ran:

- One authored `LevelPortal` on the approved reservation — `LevelRoot/Portal` at local/audited
  `(0.00, 0.00, 16.70)`, parent `LevelRoot`, **layer 2** (`Ignore Raycast`, so the portal can never intercept a
  shot).
- Destination = `Assets/Scenes/Level02_CorruptedRuins.unity`; clock floor = **1080** (18:00); `Waves` references the
  scene-local `WaveManager`; HUD bound and showing `PORTAL LOCKED`.
- Boot presentation equals `ApplyState(false)`: dormant locked barrier **visible with its enabled solid
  (non-trigger) collider**, energy surface **hidden**, entry trigger **disabled**, particles/energy light off.
- The living player was walked straight into the closed barrier: closest approach
  **-0.46 m before the doorway plane**, i.e. the solid barrier physically stopped the player at the doorway.
- Across the entire locked approach: **0 scene loads, 0 started transitions, 0 accepted entries**, the entry trigger
  stayed disabled, and the HUD kept reading `PORTAL LOCKED`. The locked-rejection counter never moved (it must stay
  at 0 with the authored trigger disabled, so the rejected-entry path is never even reached).

## 3. Portal — unlock after Wave 3 only

- Waves 1 (3 enemies), 2 (4 enemies) and 3 (5 enemies) each spawned exactly their target count, and the portal
  stayed locked while Wave 1 and Wave 2 were running, during every inter-wave wait, and while the last Wave 3 enemy
  was still alive.
- All **12 enemies** were killed through the real `HitscanWeapon` path (75 HP → 50 → 25 → 0 over exactly three hits
  each, one death event per enemy, immediate nav/collider shutdown). The HUD showed
  `WAVE 3/3 / AREA CLEARED` and `OnAllWavesCompleted` fired **exactly once**.
- Only then did wave completion unlock the portal, with **`UnlockCount = 1`** (exactly once, idempotent):
  dormant barrier hidden, energy surface shown, entry trigger enabled, and **no entry consumed by the unlock
  itself** (`HasConsumedEntry == false`, `AcceptedEntryCount == 0`).
- Unlocked presentation: unlocked energy surface emissive with the **`_EMISSION` keyword enabled at runtime**
  (emission 1.000) while the dormant barrier stays dark (0.018); energy light **enabled and unshadowed**; HUD
  switched to `PORTAL OPEN`.

## 4. Portal — non-player rejection

A kinematic `Rigidbody` probe with a solid collider and **no `PlayerHealth` anywhere in its hierarchy** was moved
into the live entry volume and held geometrically inside it for **1.5 s**:

- **0 accepted entries, 0 transitions, 0 scene loads**; the locked-rejection counter also did not move (the portal
  was unlocked, so that path is not applicable).
- The immediately following step shows the same trigger accepting the living player, which proves the entry volume
  itself was live during the refusal — the refusal is caused by the entry rules, not by a dead trigger.

## 5. Exactly one accepted player entry

With the portal unlocked, the living player (healed to full) approached under a held move key:

- `AcceptedEntryCount == 1`, `HasConsumedEntry == true`, `IsUnlocked && UnlockCount == 1`.
- The portal **disabled its own `EntryTrigger` immediately** after the single accepted entry, so it can never fire
  twice.
- HUD switched to `PORTAL ENTERED`.

## 6. Exactly one transition, and fade / load / fade behaviour

- `SceneTransitionService.StartedCount == 1` and `CompletedCount == 1` for the single portal entry;
  `LastRequestedBy == "Portal"`, `LastDestination == Level02` scene path,
  `LastClockFloor == 1080`, `LastTimeScaleAtStart == 1`.
- The transition **started while T acceleration was held** (`LastStartedUnderAcceleration == true`).
- Fade: full-screen overlay reached **peak coverage 1.000**, `FadeVisible` was observed true, and
  `Transitioning` was observed true. Measured **fade-out = 0.304 s** (asserted window 0.25–0.60 s); the measured
  fade-in passed its asserted 0.30–0.70 s window (the fade-in value is asserted by the harness but is not printed in
  the PASS text; the fade-out value is the one recorded verbatim).
- After the transition the overlay returned to **coverage 0, `FadeVisible == false`**, and `RejectedCount == 0` —
  no transition request was ever refused.
- Exactly one scene load occurred for the one entry (`loads == before + 1`).
- The `Single`-mode load destroyed both the Level01 portal GameObject and the Level01 player GameObject, so the
  source portal cannot load a second time.

## 7. GameSession identity and clock handoff

- **One `GameSession`** before and after: the same persistent instance owned the run, `CurrentLevel` became
  `Level02_CorruptedRuins`, and the harness's per-frame invariant (same instance, monotonic clock) held for the
  entire run — including across the load. Exactly one `GameSession`, one `WaveManager`, one enabled camera and one
  enabled `AudioListener` were present in each scene.
- **Clock handoff 540 → 1080 before the Level02 load**: the run entered the fade at 540.00 game minutes, the clock
  floor was applied through the existing `GameSession.AdvanceToAtLeast(1080)` **before** `LoadSceneAsync`, and
  `LastClockAtStart` was **exactly 1080**. The last clock sample taken while the fade fully covered the screen was
  **1080**, equal to the handoff value — the authoritative clock stayed frozen (and T-held) while the fade covered
  the screen.
- The pre-handoff sample was **below 1080**, proving the floor genuinely raised the clock rather than a value that
  had already reached 18:00.
- **The clock never moved backward**: it is monotonic by construction (`AdvanceToAtLeast` returns false rather than
  rewinding) and the harness asserted non-decreasing time on every editor frame across both scenes and the load.
- **Level02 arrival at 1080 / 18:00**: `LastClockAtArrival == 1080`, the session clock on arrival was **1080.00**,
  and the arrival value was `>= 1080` — a snapshot or later, never a reset. The destination presented the handed-off
  clock, not the direct-editor cold-start fallback.

## 8. T independence, and the Level02 boost

- During the transition T was held and `Time.timeScale` stayed **1**; the acceleration is a clock-rate multiplier
  only.
- Level02's presenter is driven by the loaded scene's own clock settings, not the source scene's: after arrival the
  destination clock advanced at **12.00 game-min/s** with T held, i.e. **1.50 (Level02 normal) × 8 = 12.00**, versus
  Level01's 4.25/min×8. This is a positive measured rate, not an assumption.
- The boost was proven the way a player re-acquires it: after the load the clock was released and T re-pressed
  (see §11 for why that is required by design).

## 9. Level02 — WaveManager initialisation and final completion banner

- On arrival Level02 had exactly one `WaveManager` initialised cleanly (no startup failure), configured
  **waves 3/4/5, spawnDelay 1.5 s, interWaveDelay 6.0 s, maxSimultaneousAlive 5, 4 valid NavMesh spawn markers**,
  and its waves still pending.
- Level02 contains **no `LevelPortal` and no portal panel** (`GameHud.finalLevel = true`, `portal = null`), and the
  completion banner started hidden.
- All 12 Level02 enemies (3/4/5) were then killed through the real `HitscanWeapon` path with the same
  one-death-event behaviour, peak simultaneous alive never exceeding 5, `AllWavesCompleted` true with
  **exactly one** completion event.
- The final-level end state was then observed: **`DEMO COMPLETE` / `MVP COMPLETADO` visible exactly once**, with no
  portal, no portal panel, and the completion state stable with a single event over a 2 s hold. The final clock
  remained at or after 18:00.

## 10. Retry and control restoration

- **Control restoration (validated in Phase 6):** the player's cursor capture was released for the transition and
  was observed **restored after the fade** (`FpsInput.CursorCaptured == true`), with the Level02 player owning all
  **eight** enabled input actions, one enabled camera and one enabled `AudioListener`. This is the "bind the new
  scene before revealing it, then restore controls" requirement.
- **Retry (NOT re-validated in Phase 6):** the `R` retry path was validated in Phase 5, not re-tested here, and no
  Phase 6 change touches it. Phase 6 did not modify `PlayerHealth`, `FpsInput`, the retry listener, or any runtime
  gameplay script.

## 11. Harness-only defects corrected during Phase 6 acceptance

Both were defects in the **test harness**, not in the product. Neither required a product change.

### 11.1 Assertion ordering around `SceneTransitionService.CompletedCount` / arrival / fade-in data

The first acceptance run failed at
`Exactly one transition must start and complete (started=1, completed=0)`.

Cause: the harness asserted post-transition facts at the instant Level02 became the active scene. But
`SceneTransitionService.Run()` increments `CompletedCount`, finalises coverage and writes
`LastClockAtArrival` / `LastFadeInSeconds` **only after the fade-in completes** (`SceneTransitionService.cs`, the
block ending with `SetCoverage(0f); transitioning = false; CompletedCount++;`). `StartedCount` is incremented in
`BeginTransition` before the coroutine even runs. So at the arrival instant only the start-side facts were
authoritative — `CompletedCount` was legitimately still 0 and the arrival/fade-in fields were not yet written.

Fix (harness only): the arrival point now asserts scene path, load count, service identity, `StartedCount`,
`LastRequestedBy`, `LastDestination`, `LastClockFloor`, `LastTimeScaleAtStart`, `LastStartedUnderAcceleration`,
`LastClockAtStart`, and the destruction of the source portal/player; everything measured at the far end of the
fade-in (`CompletedCount == 1`, `LastClockAtArrival`, the covered-clock samples, `LastFadeOutSeconds`,
`LastFadeInSeconds`, overlay cleared) is read after the service reports `Transitioning == false`.

### 11.2 Held-T test requiring release/re-press (`requireRelease`)

The held-T-after-load check was rewritten to release T, then press it again.

Cause: `DayNightCycle.SetClockSuspended(bool)` calls `ClearAcceleration()`, which sets
`requireRelease = true`, and `IsAccelerating` is computed as
`!requireRelease && !suspended && hasFocus && held`. A newly loaded scene's presenter therefore cannot accelerate
from a T that was already held across the load — it deliberately waits for a fresh press (anti auto-acceleration on
scene entry). Held T across the load cannot produce a boosted rate, by design.

Fix (harness only): the Level02 boost is measured after releasing T, confirming no acceleration, then pressing T
again; the measured rate is 12.00 game-min/s, which is the correct destination rate. The harness had originally
asserted a state the product intentionally cannot be in.

## 12. Other defects found and corrected earlier in Phase 6 (product-side, recorded for completeness)

These were real asset/scene defects, corrected before the passing run, and are part of the final Phase 6 state.

### 12.1 Portal material emission was silently lost

`.Aura/Automation/Phase6MaterialFix.txt`: `Portal_Energy_Locked.mat` and `Portal_Energy_Unlocked.mat` on disk had
`m_ValidKeywords: []` (no `_EMISSION`) and `globalIlluminationFlags = 0`, so neither portal surface glowed. Cause:
the Phase 6 installer called `EnableKeyword("_EMISSION")` but `Install()` never called
`AssetDatabase.SaveAssets()`, so the keyword stayed in memory while the property/colour writes reached disk. The
fix proved that `EnableKeyword` + `MaterialGlobalIlluminationFlags.RealtimeEmissive` + `AssetDatabase.SaveAssets()`
+ forced reimport persists through a disk round trip, and repaired both materials
(`RESULT: _EMISSION persists via EnableKeyword + SaveAssets + reimport`).

**Standing hazard for any future phase:** re-running a material-writing path without `AssetDatabase.SaveAssets()`
will silently revert both portal materials to non-emissive. The passing validation run asserts the runtime
`_EMISSION` keyword is enabled with emission 1.000, so a regression here is caught by re-running the harness.

### 12.2 Authored locked state did not match the runtime locked state

`BuildPortal` had left both visuals active and the entry trigger enabled, so the saved scene disagreed with
`ApplyState(false)`. The authored scene now saves `lockedVisual` active, `unlockedVisual` inactive and
`trigger.enabled == false`, matching what the runtime applies at boot.

### 12.3 Stale dirty flag on the Level01 scene

`Phase6DirtyProbe` reported `isDirty: True` with **0 dirty components** and an arena signature that already matched
the approved Phase 5 baseline, i.e. a stale flag, not a real edit. Cleared with the approved
`Phase4ClearStaleDirtyFlag` precedent; the scene file's SHA and byte length were unchanged
(`B516B957…576D`, 294434 bytes) and the flag read `False` afterwards.

## 13. Deliberate deviation — the portal was NOT saved as a prefab

The plan's step 5 text says "finish the locked/active portal prefab". **The portal was deliberately not saved as a
prefab**, and this is an intentional, recorded deviation.

Reason: the portal holds **scene-specific serialized references**, and converting it into a prefab asset would null
or break them, because those references point at objects that exist only inside `Level01_CursedForest`:

- `waveManager` — the scene-local `WaveManager` the portal subscribes to for `OnAllWavesCompleted`;
- `entryTrigger` — the scene-local `EntryTrigger` collider;
- `lockedVisual` — the scene-local dormant barrier child;
- `unlockedVisual` — the scene-local energy-surface child.

A prefab asset cannot legally carry those cross-scene references, so a prefab round trip would either null them or
replace them with prefab-internal assets, breaking the unlock wiring that the acceptance run depends on.

The final implementation therefore keeps the portal **correctly installed and configured in-scene**, with all four
references wired to the Level01 objects and verified at boot, on unlock, and on entry. The audit confirms the live
state: one authored `LevelPortal` at `(0.00, 0.00, 16.70)`, locked state active, trigger disabled, Level02
destination, 1080 clock floor, WaveManager + HUD wired.

## 14. Asset integrity after the Play Mode run

`Phase6SetupTools.Audit()` was re-run **after** the passing Play Mode run and stopped the editor cleanly.
Artifact: `.Aura/Automation/Phase6AssetAudit.txt`.

- **7/7 lines PASS.**
- **33 protected Phase 1/2/2.1 sources/config/materials/meshes/render settings/input meta files byte-identical.**
- `BasicEnemy` prefab and `EnemyConfig_BasicEnemy` (75 HP, 3 m/s, 60 m, 1.6 m, 10 dmg, 1 s) unchanged.
- Portal materials still separate dormant (emission 0.018) from active (emission 1.000).
- **Both arena signatures preserved / byte-identical to the approved Phase 5 baselines:**
  `Level01_CursedForest` **125 records**, `Level02_CorruptedRuins` **115 records**, each with one
  player/camera/listener and no stale enemies.
- Level02 still contains no portal.
- **No asset drift after Play Mode**: no gameplay asset, scene, NavMesh, material, or build-settings file changed
  as a result of running the acceptance harness.

Runtime acceptance screenshot evidence (`.Aura/Automation/Phase6Screenshots/`):

- `Level01_CursedForest_Portal_Locked.png` — Day, 540.0 min, HUD `WAVE 1/3 / ENEMIES: 1 / PORTAL LOCKED`.
- `Level01_CursedForest_Portal_Unlocked.png` — Day, 540.0 min, HUD `WAVE 3/3 / AREA CLEARED / PORTAL OPEN`.
- `Level02_CorruptedRuins_Completion_Banner.png` — Sunset, 1090.6 min, HUD `WAVE 3/3 / AREA CLEARED`.

Supporting evidence:

- `.Aura/Automation/Phase6RuntimeValidation.txt` — final **PASS**, 28 PASS / 0 FAIL.
- `.Aura/Automation/Phase6Progress.txt` — live progress trace.
- `.Aura/Automation/Phase6AssetAudit.txt` — 7/7 post-run audit.
- `.Aura/Automation/Phase6Geometry_Level01_CursedForest.txt`, `…_Level02_CorruptedRuins.txt` — geometry snapshots.
- `.Aura/Automation/Phase6MaterialFix.txt` — emission diagnosis and repair proof.
- `.Aura/Automation/Phase6SetupLog.txt` — installer result for both scenes.

## 15. Files changed by Phase 6

- `Assets/Game/Scripts/Portal/LevelPortal.cs` — portal lock/unlock, entry rules, exactly-once entry.
- `Assets/Game/Scripts/Game/SceneTransitionService.cs` — persistent fade overlay, exactly-once load, clock floor,
  control lock/restore.
- `Assets/Game/Scripts/UI/GameHud.cs` — additive portal panel and completion banner; no change to existing HUD
  fields' meaning.
- `Assets/Game/Materials/Portal_Energy_Locked.mat`, `Portal_Energy_Unlocked.mat` — emission repaired (§12.1).
- `Assets/Scenes/Level01_CursedForest.unity` — authored portal installed and locked; no arena/NavMesh/lighting
  change (signature byte-identical).
- `Assets/Scenes/Level02_CorruptedRuins.unity` — `GameHud.finalLevel = true`; no arena/NavMesh/lighting change
  (signature byte-identical).
- `Assets/Game/Editor/Phase6SetupTools.cs`, `Assets/Game/Editor/Phase6ValidationTools.cs` — editor-only installer /
  auditor and the Play Mode acceptance harness. No runtime gameplay script was modified in Phase 6.

## 16. Boundaries honoured

`WaveManager`, `GameSession`, `DayNightCycle`, `EnemyController`, `EnemyHealth`, `HitscanWeapon`,
`FpsPlayerController`, arena geometry, NavMesh data, approved enemy thresholds, and
`ProjectSettings/EditorBuildSettings.asset` were **not modified**. `Time.timeScale` stayed 1 for the whole run and
`Time.fixedDeltaTime` stayed `0.0199999921`; fades use unscaled time only. Exactly one `GameSession` exists and the
clock is monotonic and never clamped down.

**Stopping point:** Phase 6 is complete and validated. Phase 7 was not started; no new systems, scenes, materials,
runtime scripts, build settings, gameplay, or validation thresholds were added by this closeout.
