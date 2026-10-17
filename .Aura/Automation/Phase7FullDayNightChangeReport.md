# Phase 7 Change Report — Full Day/Night Cycle Revision & Authoritative Night Gate

**Phase 7 (cycle revision) final status: COMPLETE for the clock/presentation scope.**

This report records the revision of the day/night cycle from a *per-level, ceiling-limited* progression to a
*single unbounded monotonic clock*, the removal of the 18:00 `Level02` entry floor, and the re-confirmation of the
Phase 4 authoritative night gate. Runtime evidence of record:
`.Aura/Automation/Phase7FullDayNightValidation.txt`.

## 1. What was actually wrong

The unbounded architecture already existed and did not need to be written: `GameSession` owns one monotonic
absolute clock (`CurrentTime`), `LocalTimeOfDay` maps it onto a repeating day with a positive modulo,
`AdvanceToNextOccurrenceOfTimeOfDay` moves forward only, and `DayNightCycle` derives its presentation from
`DayNightSettings.Evaluate(abs)` every 0.1 s. Nothing in the shipped code clamps the clock.

The single functional defect in the project was an **authoring value**: `Level02_CorruptedRuins` carried
`editorColdStartMinutes = 1080`, so a direct Editor entry into the second level still began at 18:00 even though
the model was unbounded. `Level01`'s portal also still handed off to 1080 (Phase 6's `540 -> 1080` design).

Fix (scene authoring only, no gameplay code touched):
`.Aura/Automation/Phase7CycleSceneAuthor.cs` re-wrote and re-read both scenes from disk:

| Scene | Key | Before | After |
|---|---|---|---|
| `Level01_CursedForest` | `editorColdStartMinutes` | 540 | **540** (already correct, re-asserted) |
| `Level01_CursedForest` | `Portal.handoffLocalMinutes` | 1080 (18:00) | **540** (09:00) |
| `Level02_CorruptedRuins` | `editorColdStartMinutes` | **1080 (18:00)** | **540 (09:00)** |

`minutesPerRealSecond` (4,25 / 1,5), `accelerationMultiplier` (8) and both `DayNightSettings` assets were left
exactly as they were. Evidence: `.Aura/Automation/Phase7CycleSceneAuthor.txt` — "verified + saved" for both
scenes, `done`.

## 2. Superseded statements in earlier phases

These are now factually obsolete. They are recorded here so no later phase re-asserts them.

| Source | Statement | Status now |
|---|---|---|
| `Phase2ChangeReport.md` (rate table) | `Level01 … Progression ceiling 1050 / 17:30`; `Level02 … 1260 / 21:00` | **Superseded.** No scene clamps advancement. `Level01` reached abs **3420,00 = 09:00 of the following day**, i.e. 2370 minutes past the old Forest ceiling, in one monotonic walk. |
| `Phase2ChangeReport.md` §"Ceilings and direct start" | "Forest advancement stopped exactly at **1050 / 17:30**" and "Ruins advancement stopped exactly at **1260 / 21:00**; visuals hold at Night beyond the last key" | **Superseded.** Presentation beyond 21:00 is a real interpolated segment chain (`Night 1260 -> LateNight 1380 -> DeepNight 1440 -> PreDawn 1740 -> Dawn 1800`), not a held last key. |
| `Phase21ChangeReport.md` | "Clock inspector values retained: … **1260 progression ceiling**, … 8x T multiplier, **1080 Editor cold-start value**" | **Superseded.** No 1260 ceiling; the `Level02` Editor cold-start value is **540**. |
| `Phase6ChangeReport.md` §intro and §2 | the `540 -> 1080` (09:00 -> 18:00) clock handoff; "clock floor = **1080** (18:00)" | **Superseded.** `Portal.handoffLocalMinutes = 540`, and a handoff is a forward advance to the *next* occurrence of 09:00, not a jump to 18:00. |
| Phase 3/4/5 acceptance runs | every run pinned `Level02` at 1260 / 21:00 as the *only* reachable night state | Still valid as measurements (1260 is a legal, reachable minute) but no longer describes the limit of the cycle. |

Nothing else in those phases is contradicted: the key ladder, the interpolation, the per-level palette
multipliers, the sun yaw turn and the enemy-silhouette criteria all still hold.

## 3. Behaviour now guaranteed

- **Monotonic.** `GameSession.CurrentTime` never decreases. It is never reset to 0/540, never re-derived from a
  local time, never rolled back on portal handoff or retry. Portal and all forward jumps use
  `AdvanceToNextOccurrenceOfTimeOfDay`, whose candidate is `current - local + target`, `+1440` only when the
  candidate is genuinely earlier (float-noise tolerance, not an epsilon fudge on the clock).
- **Unbounded.** Both levels walked `1800,00 -> 1980,00 -> 2490,00 -> 2700,00 -> 3420,00` absolute minutes with
  `0` snaps and `0` clamps.
- **Smooth across midnight.** `Continuity(step = 1)`: max sun-intensity step **0,0137** (at 390), max sun-colour
  step **0,0191** (at 330), wrap errors `0,0000` / `0,0001` / `0,019 deg`, `repeatExact True`,
  `noBackwardsWrap True`. 00:00 is interpolated between `LateNight 1380`/`DeepNight 0` and `PreDawn 300`.
- **Forward-only handoff.** From abs `5018,7667` (11:38) the portal landed at `6300,0000` (09:00 next
  occurrence), arrival `6300,0227`, `movedBackwards False`, fade `0,8770 / 0,3482` unscaled.
- **Survives retry.** Retry at local 1335 (22:15) reloaded the scene and kept the session: abs
  `9981,5390`, `sessionSame True`.
- **T accelerates the clock and nothing else.** `Level01` live hold: `643,9745 -> 2226,0694` in `46,5322 s` =
  **34,0000** game-min/s exactly (`4,25 x 8`), crossing midnight, with `Time.timeScale 1,0000`. `Level02`:
  `1,5000 -> 12,0000`, ratio `8,0000`. Every gameplay tuning value is identical with T held and released, and no
  gameplay script reads `GameSession`/`CurrentTime`.

## 4. Authoritative night gate — unchanged and re-confirmed

The Phase 4 full-HD acceptance gate for `Level02` night (1260 / 21:00) was **not weakened**:
`bodyMean - backgroundMean >= 0.020` at 1920x1080 (Game View preset index 3), HUD-free, 8 px margin,
20 px band.

Current record — `.Aura/Automation/Phase4Run14Target/Baseline_HudFree.txt`:

```
PASS: masked body mean 0,227 / max 0,327 / min 0,055 from 121965 px; accent mean 0,110 / max 0,291 from 6310 px;
isolated background mean 0,194 … body - background 0,033 (frame mean 0,176 / max 0,535);
Clock: 1260; distance 2,897658; HUD restored True; runtime errors 0
```

`0,033 >= 0.020` → PASS. The emission control (same mask, `_EMISSION` disabled) reads body `0,088`
(**down 0,139**) against an unchanged background `0,194` (down `0,000`), which proves the mask is on the enemy and
the band is enemy-independent.

For the before/after pair, the archived pre-emission-fix sample
`.Aura/Automation/Phase4Run14Target/Baseline_HudFree_FullHD_Exact.txt` records
`bodyMean 0.14563`, `backgroundMean 0.15746`, `difference -0.01183` — i.e. the enemy was **darker than** its
surroundings by 0,0118 before the correction and is **brighter by** 0,033 after it.

The overwritten Phase 4 record was preserved first as `Baseline_HudFree_PrePhase7.txt` /
`Progress_PrePhase7.txt`.

## 5. Plate set (deterministic, named)

`.Aura/Automation/Phase7FullDayNightPlates.cs` drives one Play Mode session per scene, freezes gameplay
(`FpsInput`, `FpsPlayerController`, `HitscanWeapon`, `WaveManager`, `EnemyController`, `EnemyHealth` disabled),
heals the player to 100, suspends the day/night clock so no plate drifts, fixes the camera at
`(0,00, 1,69, -13,00)` / euler `(0,00, 0,00, 0,00)` / fov `76,0`, then advances with
`AdvanceToNextOccurrenceOfTimeOfDay` + `RefreshPresentation()` and writes **one explicitly named PNG per stop**.
`Time.timeScale` is not modified. Each stop is asserted at capture time against its target local minute; both runs
reported `0` mismatches.

Output folder: `.Aura/Automation/Phase7FullDayNightScreenshots/`

| File | Scene | Absolute | Local | State |
|---|---|---|---|---|
| `Level01_01_Dawn_06-00.png` | Level01 | 1800,00 | 06:00 | Dawn |
| `Level01_02_Day_09-00.png` | Level01 | 1980,00 | 09:00 | Day |
| `Level01_03_Sunset_17-30.png` | Level01 | 2490,00 | 17:30 | Sunset |
| `Level01_04_Night_21-00.png` | Level01 | 2700,00 | 21:00 | Night |
| `Level01_05_NextDay_09-00.png` | Level01 | 3420,00 | 09:00 | Day (following cycle) |
| `Level02_01_Dawn_06-00.png` | Level02 | 1800,00 | 06:00 | Dawn |
| `Level02_02_Day_09-00.png` | Level02 | 1980,00 | 09:00 | Day |
| `Level02_03_Sunset_17-30.png` | Level02 | 2490,00 | 17:30 | Sunset |
| `Level02_04_Night_21-00.png` | Level02 | 2700,00 | 21:00 | Night |
| `Level02_05_NextDay_09-00.png` | Level02 | 3420,00 | 09:00 | Day (following cycle) |

Every frame is 1920x1080 with the same fixed camera, so any luma difference inside a pair is the cycle itself.
Per-plate photometry is in `Level01_PlateStatus.txt` / `Level02_PlateStatus.txt`, e.g. `Level01` Day
`sun 1,450 rgb 1,000/0,960/0,850, ambientSky 0,480/0,600/0,720, fog 0,0080` vs `Level01` Night
`sun 0,100 rgb 0,360/0,520/0,950, ambientSky 0,520/0,600/0,760, fog 0,0190`; `Level02` Day
`sun 1,135` (= key 1,32 x 0,86) with `ambientSky 0,433/0,426/0,621` and `fog 0,0123` (= 0,0085 x 1,45).

## 6. Deliberately NOT changed

- `Enemy_GrayboxBody.mat` (`_EmissionColor 0.034595/0.050320/0.088060`, `_BaseColor 0.2/0.11/0.11`,
  `_EMISSION`) and `Enemy_GrayboxAccent.mat`.
- `FpsInput.OnDeath -> SetClockSuspended(true)` (death intentionally freezes the clock).
- `HitscanWeapon`, `WaveManager`, NavMesh, player movement, portal lock logic, fade timings, and both scenes'
  art geometry.
- The night gate threshold, margin/band, and 1920x1080 preset-index-3 condition.

## 7. Open items

- Phase 7 **Stages D/E were not started** and remain paused by design.
- `Phase7GateArm.RestoreView()` was never called; the recorded and target Game View index were both `3`, so no
  state was left inconsistent.
- **Known limitation (carried forward, not a regression):** `Level02` twilight/night readability for FPS combat.
  The gate above is what keeps that limitation bounded rather than unchecked.
