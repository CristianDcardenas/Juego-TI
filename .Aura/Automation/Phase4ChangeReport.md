# Phase 4 — Final Acceptance and Developer Handoff

**Project:** Juego TI / Juego-TI, Unity 6000.6.3f1, URP  
**Final acceptance run:** Run 15  
**Verdict: PASS — 76 PASS / 0 FAIL. Phase 4 COMPLETE.**  
**Phase 5: NOT STARTED. Stop here.**

This report supersedes the Run 13 report, preserved verbatim in `.Aura/Automation/Phase4Run13Archive/Phase4ChangeReport.md`. It records continuation of the existing implementation, not a rebuild. Phases 1–3 were retained.

## 1. Authoritative evidence

- Final full-suite terminal evidence: `.Aura/Automation/Phase4RuntimeValidation.txt`.
- Final full-suite progress mirror: `.Aura/Automation/Phase4Progress.txt`.
- Both files begin `PASS` and contain 76 `PASS:` lines, no `FAIL:` lines.
- Final quantitative frames and raw values:
  - `.Aura/Automation/Phase4Screenshots/Level02_Night_SilhouetteSample.png`
  - `.Aura/Automation/Phase4Screenshots/Level02_Night_SilhouetteSample_EmissionOff.png`
  - the corresponding `.png.measurement.json` files (full-precision sampler values).
- Final Day and Sunset regression evidence:
  - `.Aura/Automation/Phase4Screenshots/Run15_Level01_Day_Enemy_Material.png`
  - `.Aura/Automation/Phase4Screenshots/Run15_Level01_Sunset_Enemy_Material.png`
  - each has a `.png.txt` sidecar with scene, exact clock, visual state, material values and resolution.
- Protected-file snapshots/audit: `.Aura/Automation/Phase4Run14Target/ProtectedBefore.txt` and `ProtectedAfter.txt`.
- Final editor/console state: `.Aura/Automation/Phase4Run15FinalEditorState.txt`.
- Historical evidence:
  - `.Aura/Automation/Phase4Run13Archive/`: original report, terminal/progress evidence and all original screenshots.
  - `.Aura/Automation/Phase4Run14FullArchive/`: failed intermediate full run at emission x1.70, 75 PASS / 1 FAIL, with screenshots.
  - `.Aura/Automation/Phase4Run14Target/`: HUD-free baseline and controlled fixed-pose A/B results, raw precision exports and material-change records.

The unprefixed full-suite screenshots are now Run 15. Older `Level01_Day_Enemy_Material.png` and `Level01_Sunset_Enemy_Material.png` remain historical; the **Run15_** versions above are the final-material visual regressions.

## 2. Inspection completed before modifications

Read the existing Run 13 report, latest runtime validation and progress files, the silhouette sampler/harness, GameHud implementation, existing automation drivers and baseline tools. Inspected the Run 13 Level02 Night and Level01 Day/Sunset screenshots, material metadata and BasicEnemy prefab components/dependencies.

Confirmed:

- Editor initially stopped; no compile errors.
- Run 13 terminal/progress evidence agreed: 75 PASS / 1 FAIL, criterion 3 only.
- Both scenes and both enemy materials matched the exact Run 13 SHA256 values.
- Body material used URP/Lit, genuinely enabled `_EMISSION`, RealtimeEmissive GI flags, emission `(0.011, 0.016, 0.028, 1)` and albedo `(0.2, 0.11, 0.11, 1)`.
- The existing silhouette mask, accent exclusion, 8 px margin / 20 px background band and +0.020 threshold matched the handoff.
- Existing protected Phase 1/2/2.1 baseline: 33 files, 0 mismatches.
- No gameplay reconstruction or assumption of missing functionality was made.

## 3. Exact changes

### 3.1 Harness HUD suppression — corrected root cause

`GameHud` is on the player. In `Awake`, it constructs **GameHudCanvas as a child of the player**, with every health/clock/hint/crosshair element beneath that canvas.

`NightSilhouette` had searched `hud.GetComponentInParent<Canvas>()`, which cannot find that child canvas. Thus the old code silently skipped suppression when the result was null; this was a hierarchy lookup defect, not evidence of an unknown canvas re-enabling race.

Changes in `Assets/Game/Editor/Phase4ValidationTools.cs`:

1. Find all HUD-owned child canvases with `hud.GetComponentsInChildren<Canvas>(true)`.
2. Require at least one canvas; otherwise reject a potentially contaminated sample.
3. Snapshot each canvas's enabled state and disable every owned canvas across both captures.
4. After settling frames, require that no active scene canvas is enabled before the quantitative capture.
5. Restore every canvas's original state in the existing `finally` block, together with material/enemy/navigation restoration.
6. Export the unchanged sampler's sample/control `Measurement` objects as JSON for full precision. This is evidence output only, not a new measurement or acceptance rule.

Both final sample and control were visually inspected: **no health panel, clock, hint or crosshair is drawn**. The HUD is restored afterwards, and subsequent functional HUD/death/retry checks pass.

### 3.2 Product change — body emission only

`Assets/Game/Materials/Enemy_GrayboxBody.mat`:

| Property | Inspected Run 13 state | Final state |
|---|---|---|
| `_EmissionColor` | `(0.011, 0.016, 0.028, 1)` | **`(0.02035, 0.0296, 0.0518, 1)`** |
| Emission RGB multiplier | 1.00 | **1.85**, same channel ratio |
| `_BaseColor` | `(0.2, 0.11, 0.11, 1)` | **unchanged** |
| `_EMISSION` | enabled | **unchanged, enabled** |
| GI flags | RealtimeEmissive | **unchanged** |

The serialized green emission value is `0.029600002` due to float representation. Values above express the intended decimal controls. No accent material property was edited. No other body property was deliberately changed. Edits used Unity's material API and saved only that material asset.

The retained correction is a low-intensity lift of the existing emission, not a shader replacement, new light, albedo brightening or HDR/neon effect. It is the smallest tested step that passed the **full acceptance pose**; it is not claimed to be a mathematically optimized global minimum.

### 3.3 Editor-only helpers / automation

Added:

- `Assets/Game/Editor/Phase4NightTargetTools.cs`: opt-in, editor-only targeted driver calling the original `NightSilhouette` coroutine and sampler. Provides a fixed runtime pose for sequential comparisons; not included in player builds or saved scenes.
- `.Aura/Automation/Phase4Run14.cs`: archive, material controls, targeted/full harness invocation, raw-value exports and protected audit driver. Its name covers both intermediate Run 14 work and the final Run 15 correction.
- `.Aura/Automation/Phase4Run15Visuals.cs`: runtime-only Day/Sunset visual regression fixture.
- `.Aura/Automation/Phase4Run15Audit.cs`: direct editor-console/state check and safe reload of the unchanged saved Forest scene.

No runtime gameplay C# file was edited. No additional gameplay architecture or feature was introduced.

## 4. Measurement rules — unchanged

`Assets/Game/Editor/NightSilhouetteSampler.cs` is **byte-identical** to its inspected state.

- Real renderer-triangle screen-space silhouette, not projected AABB.
- Body classified by the shared body material asset path.
- Accent renderers measured separately and excluded from body mean.
- Bottom-origin screen/texture mapping unchanged.
- Background: non-enemy pixels with Chebyshev distance **>8 and <=28** from the silhouette (8 px margin, 20 px band).
- Luma: `0.2126r + 0.7152g + 0.0722b`.
- Criterion 3: **maskedBodyMean - isolatedBackgroundMean >= +0.020**, unchanged.
- Emission-off control: throwaway runtime material instances, same mask, restored afterwards, no control-state asset writes.
- No threshold, mask rasterization, background selection, fog, exposure, DayNightCycle or Level02 lighting adjustment.

## 5. Controlled sequence and decisions

| Trial | Body emission multiplier of original | Body mean | Background mean | Difference | Decision |
|---|---:|---:|---:|---:|---|
| Run 13, prior HUD-contaminated acceptance pose | 1.00 | 0.147 | 0.171 | -0.024 | FAIL, retained as historical evidence |
| HUD-free full-HD fixed-pose baseline | 1.00 | 0.145630270 | 0.157461181 | **-0.011830911** | FAIL: material defect remains after HUD correction |
| Fixed-pose A | 1.60 | 0.174002990 | 0.157461181 | **+0.016541809** | FAIL; measured before next change |
| Fixed-pose B | 1.70 | 0.177985922 | 0.157461181 | **+0.020524740** | Target PASS; proceed to full regression |
| Full Run 14, actual chase pose | 1.70 | 0.174 (rounded harness value) | 0.158 | **+0.016** | 75 PASS / 1 FAIL; do not close Phase 4 |
| **Full Run 15, actual chase pose** | **1.85** | **0.178257421** | **0.157900572** | **+0.020356849** | **76 PASS / 0 FAIL** |

Each retained material change was followed by measurement; no unmeasured change was made after Run 15.

### Fixture/framing disclosure

The first preliminary HUD-free target used an inherited 1366x768 Game View and clipped the feet/background band. It was retained but **not used for final acceptance or material comparison**. The existing fixed 1920x1080 preset was restored. Only the runtime target player/camera was moved 0.9 m farther back to include the entire silhouette and band; the enemy and environment were not changed. A new original-material baseline was then taken before adjusting emission.

The valid fixed-pose baseline/A/B masks were identical: 108364 body pixels, 5128 accent pixels, 40802 background pixels, rows 149..720, columns 825..1094 at 1920x1080. Their background and emission-off control values were identical across steps. Old target `DistanceToTarget` text is cached enemy state after the controller was frozen, not an updated camera-distance measurement.

**The fixed-pose comparison and full acceptance pose are not interchangeable.** Run 14 demonstrated that: x1.70 passed the target pose but failed the real suite pose. That failed full run was preserved and the material corrected, not excused. Final acceptance uses Run 15's actual chase sample at reported 3.4 m.

## 6. Final exact Level02 Night result — 21:00 / 1260 minutes

Source: `Level02_Night_SilhouetteSample.png.measurement.json` and its emission-off counterpart.

1920x1080 frame; mask rows **144..646**, columns **844..1075**. Full silhouette and band fit within the frame.

| Statistic | Final sample | Emission-off control |
|---|---:|---:|
| Body pixels | 84286 | 84286 |
| Body mean | **0.17825742065906525** | **0.06917973607778549** |
| Body max | 0.28225332498550415 | 0.23098039627075195 |
| Body min | 0.05524705722928047 | 0.026875294744968414 |
| Accent pixels (excluded) | 3608 | 3608 |
| Accent mean | 0.1329950988292694 | 0.06201291084289551 |
| Accent max | 0.2696392238140106 | 0.22862274944782257 |
| Other enemy pixels | 0 | 0 |
| Background pixels | 35300 | 35300 |
| Background mean | **0.15790057182312012** | **0.1577577292919159** |
| Background max | 0.23098039627075195 | 0.23098039627075195 |
| Background min | 0.09425412118434906 | 0.09425412118434906 |
| Body minus background | **+0.02035684883594513 — PASS** | -0.0885779932141304 |
| Frame mean | 0.13488876819610596 | 0.1304202377796173 |
| Frame max | 0.4054972529411316 | 0.4054972529411316 |

Background breakdown, sample:

| Region | Pixels | Mean |
|---|---:|---:|
| Beside/between | 25754 | 0.16099756956100464 |
| Below feet | 5920 | 0.16144292056560516 |
| Above head | 3626 | 0.13005337119102478 |
| Total | 35300 | 0.15790057182312012 |

Control response:

- Body drop: **0.10907768458127976**.
- Background drop: **0.00014284253120422363** — small but **not exactly zero** in this final full-suite pair. Do not describe this pair as bit-identical background. The earlier fixed-pose baseline/A/B background controls were exactly unchanged.
- Both quantitative frames are HUD/crosshair-free. The body responds strongly to its own emission; the background changes by only approximately 0.000143.
- Threshold headroom is **0.00035684883594513**. This is a genuine but narrow pass for the specified sample, **not a guarantee of generous contrast at every possible distance, pose or background**. No threshold was lowered and no further brightening was made merely to increase the safety margin.

## 7. Final visual regressions

All three final-material images were inspected.

| Scene/time | Evidence | Verdict |
|---|---|---|
| Level01 Day, 563.643650568847 minutes / HUD 09:23 | `Run15_Level01_Day_Enemy_Material.png` | PASS: dark slate/plum body, hostile dark-red accents, visible shading; not neon or washed out |
| Level01 Sunset, **1050 minutes / exactly 17:30** | `Run15_Level01_Sunset_Enemy_Material.png` | PASS: remains dark, silhouette legible against warm sky; no bloom halo or obvious luminous-body effect |
| Level02 Night, **1260 minutes / exactly 21:00** | `Level02_Night_SilhouetteSample.png` | PASS: body is modestly lifted off immediate surroundings, still dark and appropriate; quantitative criterion passes |

The cool body tone is somewhat more noticeable against the warm Sunset environment. It was assessed as coherent enough for the temporary graybox visual, not neon, washed out or obviously self-illuminated. No production-art quality claim is made.

Day/Sunset used one runtime-only frozen prefab probe about 4.5 m in front of the camera. The installed enemy's renderers were temporarily hidden to avoid duplicate bodies; normal input/controllers were disabled only in that visual-test session. All of this was discarded on exiting Play Mode. No scene or prefab was saved with the fixture.

## 8. Full functional regression — Run 15

All functional checks passed in both existing scenes. Terminal evidence contains the exact results; highlights:

| Area | Level01 | Level02 |
|---|---|---|
| Installed enemy config | Approved 75 HP / 3 m/s / 60 m detection / 1.6 m melee / 10 damage / 1 s cooldown unchanged | Same, PASS |
| Runtime NavMesh | 579 vertices / 259 triangles, arena-confined | 453 vertices / 203 triangles, arena-confined |
| Spawn sampling / paths | All four spawn markers sampled; PathComplete, corners within arena | All four sampled; PathComplete, corners within arena |
| Cover navigation / chase | 30.02 m closed, 8.09 s, cover clearance 7.63 m, no stall or arena escape | 29.00 m closed, 5.99 s, clearance 1.43 m, no stall or escape |
| Walk normal / T | 4.500 / 4.500 m/s | 4.500 / 4.500 m/s |
| Weapon cadence normal / T | 0.2575 / 0.2614 s | 0.2580 / 0.2613 s |
| Clock normal / T | 4.250 / 34.000 game-min/s, x8 | 1.500 / 12.000 game-min/s, x8 |
| Melee damage | 100 -> 90 -> 80, exactly 10/hit, HUD 80/100 | Same, PASS |
| Melee cooldown normal / T | 1.0008 / 1.0008 s | 1.0055 / 1.0050 s |
| Clear LOS | Exactly 10 damage | Exactly 10 damage |
| Blocked LOS | 50 HP held for 1.8 s, no attack event; damage resumed on clear LOS | Same, PASS |
| Weapon damage/death | 75 -> 50 -> 25 -> 0, exactly three hits and exactly one death event | Same, PASS |
| Post-death | Attack/nav/collision shutdown, no further damage, visual hidden after 0.75 s | Same, PASS |

Additional Level01 regression checks passed:

- Out-of-range disengagement and re-engagement; no attacks beyond release range.
- Player death 30 -> 0 in three hits at 10 damage, one death event and death HUD.
- R retry reloads only the current level, destroys old player/enemy, restores player 100 HP and fresh enemy 75 HP.
- Retry preserves authoritative session clock at **767.6466059780214**, not a reset to 09:00.
- Test-only Level01 -> Level02 load preserves the same GameSession and destroys the previous scene's enemy.

Across the suite:

- One scene-local player, one enabled gameplay camera, one AudioListener, one GameSession, one test enemy and eight owned input actions; no duplicate ownership.
- T accelerates only the clock, not movement, weapon cadence, physics, navigation or melee cooldown.
- `Time.timeScale` remained 1; `Time.fixedDeltaTime` remained 0.0199999921.
- Temporary blockers/probes cleared. No waves, portal gameplay, upgrades or Phase 5 implementation created.
- No runtime errors or exceptions; harness-observed warnings: none.

Phase 1–3 preservation is supported by the 33-file historical protected baseline, the expanded continuation baseline, and the regression checks above. Sprint/jump were not newly remeasured in this continuation; their code/prefab settings were not changed and the approved prior Phase 3 validation remains authoritative.

## 9. Protected-state audit

### Game/scene protection

The expanded snapshot covers 173 existing files under Game (excluding editor harnesses), Scenes, Settings, ProjectSettings, plus the original silhouette sampler and input asset/meta. **171 are byte-identical**; the body material is the only intended product change. One unrelated project-setting difference is disclosed separately below.

| Asset | Inspected SHA256 | Final SHA256 |
|---|---|---|
| Body material | `9AADEFD09A59BF63ADC0765091224A921FC47CE8387225D0EB6A19941AD08E32` | `FF83001D212DC5C4BCAB531F76F79365C4D6235FDC0F2669ADC0B62B95814AEA` |
| Accent material | `E127A2558564316E96D1DFF03E797DFEF0FAF5452405E6C9CB0C3174B3BEEA91` | unchanged |
| Level01 scene | `761574D0BE2F86A4320E7DD98E994E66A797284056C335C7C6CECB626E05D466` | unchanged |
| Level02 scene | `1CFCE4F9BAF366FC06C36E369A17FB3DBC99D97447091054332A5853C4A264AA` | unchanged |

- `BasicEnemy.prefab`, enemy config, NavMesh assets, runtime scripts, DayNightCycle, day/night settings, lighting/render-pipeline/volume assets, input and player prefab are byte-identical in the expanded audit.
- **Collider unchanged:** CapsuleCollider radius **0.4**, height **1.8**, Y direction **1**, center **(0, 0.9, 0)**, non-trigger, enabled. Prefab hash equality additionally protects its full serialized layout.
- Level02 lighting, fog, exposure and scene file were not edited.
- Historical Phase3Baseline audit: **33 protected files / 0 mismatches**, rechecked after all runtime sessions.

### Unrelated setting discrepancy — not concealed or guessed away

`ProjectSettings/VersionControlSettings.asset` changed during the continuation window:

- baseline: `E7BDA45BF7A394745FEE1316E6C71FA676004D591AD1F3AA247FD3E4CEB86071`
- final: `E8884DACDC17EBF61EFF77D6AA150FB644F4D7132682DFEDD1A84F56B21F3DEC`
- current mode: **Unity Version Control**, `m_TrackPackagesOutsideProject: 0`.

No VCS-setting operation was issued by this continuation. Its cause/original setting content was **not established**. A read-only candidate-hash check did not match the original hash, so no speculative restoration was made. This is an explicit handoff discrepancy, not a claimed protected-file equality or a Phase 4 gameplay change.

## 10. Compilation, errors and final editor state

- Compilation checks clean after harness edits, after full Run 15 and after visual regressions.
- Run 15 terminal evidence explicitly records no runtime errors/exceptions and no observed warnings.
- The normal console retrieval connection was intermittently inconclusive during the final visual session. This was **not** interpreted as a clean result by itself.
- A subsequent direct in-editor `UnityEditor.LogEntries.GetCountsByType` check completed successfully: **0 errors, 0 warnings**. `EditorUtility.scriptCompilationFailed` was false. Evidence driver: `.Aura/Automation/Phase4Run15Audit.cs`; result file: `.Aura/Automation/Phase4Run15FinalEditorState.txt`.
- After Play Mode, transient in-memory scene dirtiness was discarded by reopening the saved Forest scene **only after verifying its original SHA256**. It was not saved over the protected scene.
- Final state: **Edit Mode, Level01_CursedForest open, sceneDirty false, compiling false, compileFailed false, console errors 0 / warnings 0**. Runtime probes and hidden-renderer changes were discarded with their Play session.

## 11. Existing caveats retained, not silently redefined

1. The **old** frame-wide `NightReadability` criteria 1 and 2 still use the legacy projected-AABB/ring path and its documented vertical mapping/HUD caveats. They were deliberately not rewritten and their thresholds remain 0.20 / 0.06. Their Run 15 PASS is not presented as independent quantitative proof of body readability. Criterion 3 now has its own valid HUD-free silhouette evidence and unchanged +0.020 gate.
2. Final criterion-3 margin is narrow, as quantified in section 6. Evidence establishes the specified acceptance sample and the three requested visual conditions, not every possible combat view.
3. The unrelated VCS setting discrepancy remains explicitly reported; no invented original value was written.

## 12. Handoff / stopping point

**Phase 4 is complete:** the existing functional foundation remains passing, the HUD suppression defect is fixed, the real silhouette readability criterion passes without weakening it, all requested visual regressions pass, compilation is clean and no new runtime errors were found.

Plan step 4 in `Assets/.Aura/plans/juego_ti_university_mvp_v1.md` is now checked complete with an appended Run 15 completion note and this report as the acceptance evidence. Step 5 remains unchecked. Historical earlier plan notes describe their original checkpoint, not the final status here.

**Phase 5 has not started. Do not proceed automatically.** No further implementation or enhancement is included in this handoff.
