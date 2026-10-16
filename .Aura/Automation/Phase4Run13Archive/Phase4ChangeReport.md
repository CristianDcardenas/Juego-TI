# Phase 4 — Acceptance Change Report

**Project:** Juego TI (Unity 6000.6.3f1, URP) · **Run id:** run 13 — the run executed after the criterion-3 measurement was replaced with a silhouette mask · **Supersedes:** the run-12 edition of this report

**Verdict: FAIL — 1 acceptance check failed (the corrected NightReadability criterion 3). Everything else passed.**

Terminal evidence: `.Aura/Automation/Phase4RuntimeValidation.txt`. Live mirror: `.Aura/Automation/Phase4Progress.txt`.
Run-12 evidence, preserved before run 13 overwrote it: `.Aura/Automation/Phase4Run12RuntimeValidation.txt`, `.Aura/Automation/Phase4Run12_Level02_Night_Enemy_Readable.png`.

Final line of the latest completed run:

```
FAIL - 1 acceptance check(s) failed during the run
...
PASS: Time.timeScale stayed 1 and Time.fixedDeltaTime stayed 0.0199999921 for the whole run;
      no runtime errors or exceptions were produced. Warnings observed: none.
```

**Final acceptance count: 75 PASS / 1 FAIL.**

---

## 1. Phase 4 status

- **Phase 4 installation is complete.**
- **Phase 4 functional validation is effectively complete.** Every functional assertion in both levels passed in run 13 (75 of 76 results). No functional check failed and none regressed (see §4).
- **Phase 4 overall acceptance is still FAIL**, because the night readability criterion 3 remains unsatisfied — now measured correctly, and now measured as a **negative** contrast.
- **Phase 5 has not started and must not start.**

Plan step 4 in `Assets/.Aura/plans/juego_ti_university_mvp_v1.md` remains unchecked. Phase 4 is **not** marked complete.

---

## 2. What was changed in this run — and what was not

The only change set for run 13 is the **criterion-3 measurement**. Nothing in the product was touched.

| File | Change |
|---|---|
| `Assets/Game/Editor/NightSilhouetteSampler.cs` | **New** silhouette-mask sampler (rasterised enemy triangles → body / accent / other; Chebyshev distance field → isolated background band) |
| `Assets/Game/Editor/Phase4ValidationTools.cs` | **Added** `NightSilhouette` / `CaptureFile` / `Saved` / `LoadFrame` and the `SilhouetteMargin = 8` / `SilhouetteBand = 20` constants; **added** the `NightSilhouette` call in the `ApproachTrial` night block; **removed** the criterion-C gate from `NightReadability` |
| `.Aura/Automation/Phase4Run13.cs` | **New** read-only run driver (arm / poll / hash) |
| `.Aura/Automation/Phase4OrientationProbe.cs`, `Phase4NightFrameProbe.cs` | **New** read-only probes (frame-origin and run-12 frame statistics) |

**Not changed:** `Enemy_GrayboxBody.mat`, `Enemy_GrayboxAccent.mat`, Level 02 lighting, fog, exposure, `DayNightCycle`, gameplay code, NavMesh, the collider, the enemy configuration, the harness's existing assertions, and the thresholds 0.20 / 0.06 / 0.02.

Exact pre-run → post-run file digests (`.Aura/Automation/Phase4Run13.cs`, `Digest()`), taken before arming and again after Play Mode stopped:

| File | SHA256 (before **and** after) | Bytes |
|---|---|---|
| `Assets/Game/Materials/Enemy_GrayboxBody.mat` | `9AADEFD09A59BF63ADC0765091224A921FC47CE8387225D0EB6A19941AD08E32` | 3956 |
| `Assets/Game/Materials/Enemy_GrayboxAccent.mat` | `E127A2558564316E96D1DFF03E797DFEF0FAF5452405E6C9CB0C3174B3BEEA91` | 3939 |
| `Assets/Scenes/Level01_CursedForest.unity` | `761574D0BE2F86A4320E7DD98E994E66A797284056C335C7C6CECB626E05D466` | 276710 |
| `Assets/Scenes/Level02_CorruptedRuins.unity` | `1CFCE4F9BAF366FC06C36E369A17FB3DBC99D97447091054332A5853C4A264AA` | 271173 |

All four are byte-identical before and after. The `Level01_CursedForest` digest and byte length are the same values this report has carried since the run-11 edition, so the scene is unchanged from its original protected state and no `SaveScene` occurred.

The run-12 material change (enabling `_EMISSION` + `m_LightmapFlags: 1` on `Enemy_GrayboxBody.mat`, with `_EmissionColor` left at `{0.011, 0.016, 0.028, 1}` and the albedo untouched) is **still in force and unchanged**; its full record, the source-level reason both fields are needed, and the URP emission gate are in the run-12 edition of this report and are not repeated here.

**No emission was added or increased in this run.** The criterion-3 failure was not answered by brightening the enemy.

---

## 3. The criterion-3 measurement, corrected

### 3.1 Why the projected-AABB/ring was replaced

The previous method sampled every pixel inside the enemy's projected capsule AABB and compared that mean with a ring drawn around the same rectangle. **A projected capsule AABB is not a silhouette:**

- its corners project outside the mesh, so they are background pixels counted as "enemy";
- it encloses the ground visible between and beneath the legs, and the space the mesh does not cover;
- the HUD crosshair is drawn inside it, at the exact centre of frame.

The run-12 edition already recorded this as the §4 finding, and recorded the symptom: the ring mean rose +0.014 with a provably static environment. That made `bodyMean` a statistic about a rectangle rather than about the enemy, which is not a defensible basis for a readability verdict either way.

There was a second, structural defect in the same method. `NightReadability` maps the enemy's viewport bounds to texture rows as `top = (1 - maxY) * h`, `bottom = (1 - minY) * h`. The frame-origin probe showed the frame is **bottom-origin**, so that mapping samples the **vertically mirrored** region — not the enemy's box at all. It went unnoticed because the enemy is near the vertical centre of the frame and the box is nearly symmetric about it.

### 3.2 The frame-origin proof

`ScreenCapture` PNGs loaded through `ImageConversion.LoadImage` come back bottom-origin: **texture row 0 holds the bottom of the picture.** Measured on `Level02_Night_Enemy_Readable.png` (1080 rows):

| Feature | Known screen position | Measured rows |
|---|---|---|
| `TimeHint` ("Mantén T…", bottom-centre) | bottom | 0–107 |
| Crosshair | screen centre | 432–647 |
| `HealthPanel` (anchor (0,1), top-left) | top | 937–1020 |
| `ClockPanel` (anchor (1,1), top-right) | top | 937–1020 |

Therefore **mask row y == `WorldToScreenPoint` y is the identity**, and no `(1 - y)` mirror belongs anywhere in this path. The corrected sampler uses the identity. (`NightReadability`'s mirrored mapping was left untouched, as instructed; it still affects only criteria 1 and 2.)

### 3.3 The corrected metric — mathematical definition

`NightSilhouetteSampler.Build` rasterises **every triangle of the enemy's own enabled renderers** through the gameplay camera with an edge-function fill into a screen-space mask:

```
kind(x,y) = Body   if that pixel is covered by a renderer whose sharedMaterial asset is Enemy_GrayboxBody.mat
          = Accent if covered by a renderer whose sharedMaterial asset is Enemy_GrayboxAccent.mat
          = Other  if covered by any other material on the enemy
          = None   otherwise
```

Classification is by **material asset path** (`AssetDatabase.GetAssetPath`), so it is the enemy's real geometry that fills the mask, not a bounding volume. `Build` returns null if fewer than 500 body pixels are covered.

`distance(x,y)` = Chebyshev pixel distance to the nearest non-`None` pixel, by two-pass chamfer, clamped at `margin + band + 1` (the clamp only affects pixels already beyond the band, so no selectable pixel is changed by it).

`Measure(frame, mask, margin=8, band=20)` then reports, over a 1920×1080 frame:

| Statistic | Pixel set |
|---|---|
| `bodyMean` / `bodyMax` / `bodyMin` | `kind == Body` **only** |
| `accentMean` / `accentMax` | `kind == Accent` — reported separately, **never folded into the body mean** |
| `backgroundMean` / `Max` / `Min` | `kind == None && distance > 8 && distance <= 28` |
| `belowMean` / `besideMean` / `aboveMean` | that same band split by row: below `mask.minY`, inside the mask's rows (including the inter-leg gap), above `mask.maxY` |
| `difference` | `bodyMean − backgroundMean` |

Luma is `0.2126r + 0.7152g + 0.0722b`, unchanged. The requirement is unchanged:

```
bodyMean − backgroundMean >= +0.020
```

`margin = 8` px and `band = 20` px were declared as constants before any sample was taken and were not adjusted afterwards. The margin exists to clear the silhouette's own edge, its antialiasing and any bloom that belongs to the enemy rather than to its surroundings; the band is wide enough to average a real patch of surroundings.

### 3.4 The validity control

A second frame is captured through the **same mask** with `_EMISSION` disabled on throwaway runtime instances of the body renderers (`renderer.material` + `DisableKeyword("_EMISSION")`, restored and destroyed in a `finally`; **no asset is written**). This is a reduction from the shipped state, and it is what makes the verdict evidence about the enemy instead of an assertion about a rectangle.

`bodyDrop = masked.bodyMean − unlit.bodyMean` must be `> 0` — a physical precondition, not a readability threshold. If switching the enemy's own emission off does not darken the pixels the mask calls the body, the mask is not measuring the enemy.

**The control passed, decisively:**

| Frame | Body mean | Background mean |
|---|---|---|
| Masked (shipped state) | **0.147** | **0.171** |
| `_EMISSION` disabled on runtime instances | **0.066** | **0.171** |

- `bodyDrop = +0.081` — the body pixels respond to the enemy's own emission, so the mask **is** on the enemy.
- `backgroundDrop = 0.000` — the background band is completely independent of the enemy, so it contains no enemy pixels, no edge bleed and **no bloom spill from the emissive body**. The margin is adequate.

This is the check the old AABB/ring method never had, and it is why the run-13 number can be read as a measurement rather than as an instrument artifact.

---

## 4. Run 12 → Run 13 comparison

### 4.1 The corrected measurement (run 13, Level 02 night, 21:00)

Reproduced verbatim from `.Aura/Automation/Phase4RuntimeValidation.txt`:

```
FAIL: Level 02 night silhouette readability .../Level02_Night_SilhouetteSample.png
(21:00, enemy body silhouette at 2,9 m): Level02_CorruptedRuins: the enemy body does not read lighter
than the ground and background it is seen against at 21:00 -
masked body mean 0,147 / max 1,000 / min 0,023 from 114647 px;
accent mean 0,112 / max 0,253 from 5008 px (excluded from the body mean);
isolated background mean 0,171 / max 1,000 / min 0,051 from 41232 px outside a 8 px margin and
inside a 20 px band (beside/between 0,159 from 30768 px, below the feet 0,251 from 6664 px,
above the head 0,132 from 3800 px);
body - background -0,024 (frame mean 0,134 / max 1,000);
the mask covers 114647 body px and 5008 accent px in rows 69..655 and columns 824..1095 of the 1920x1080 frame;
emission control (the same mask on a frame with _EMISSION disabled on runtime instances):
body mean 0,066 (down 0,081), accent mean 0,063, background mean 0,171 (down 0,000);
masked body mean - isolated background mean = -0,024, required >= 0.020.
```

**The enemy body is measured as darker than the surroundings it is seen against.** The requirement is +0.020; the measurement is **−0.024**, a shortfall of **0.044**.

The background band decomposes as:

| Part of the band | Pixels | Mean luma |
|---|---|---|
| Below the feet (the floor at the enemy's own position) | 6664 | **0.251** |
| Beside / between the legs | 30768 | 0.159 |
| Above the head | 3800 | 0.132 |
| **Whole band** | **41232** | **0.171** |

The band is dominated by a **bright floor immediately below and behind the enemy (0.251)**, which is far brighter than the enemy's emissive body (0.147). That, not the ring, is what defeats criterion 3.

### 4.2 Criterion summary

| # | Criterion | Run 12 (AABB/ring) | Run 13 (silhouette mask) | Result |
|---|---|---|---|---|
| 1 | `enemyMax >= 0.20` | 0.933 | 0.933 | **PASS** — but HUD-derived (see 4.4) |
| 2 | `enemyMax − ringMean >= 0.06` | 0.800 | 0.800 | **PASS** — but HUD-derived (see 4.4) |
| 3 | `bodyMean − backgroundMean >= +0.020` | 0.000 (AABB box vs ring) | **−0.024** (body silhouette vs isolated band) | **FAIL** — shortfall 0.044 |

### 4.3 What run 12's 0.000 actually was

Run 12's `enemyMean 0.133` and `ringMean 0.133` were **both** the emissive body level. The night-frame probe measured the body's emissive pixel value independently: sRGB of the linear emission `{0.011, 0.016, 0.028}` is **0.1324**, and 14.8 % of the frame sits at luma 0.12–0.15 — the body's own level. So the run-12 difference of exactly 0.000 was **not** an artifact of the rectangle symmetric-error-cancelling; it was, coincidentally, close to the truth.

The corrected measurement does not confirm that reading; it **worsens** it. The AABB box's background mixture had been flattering the enemy, because the box's corners fell on dark sky and dark mid-frame wall, while the enemy's real surroundings at its feet are the bright floor (0.251). Run 13 measures the real thing: **the emissive body is 0.024 darker than its surroundings.**

Note also that the run-12 `ground patch max 0,078` — used in earlier editions to argue the environment was static — was sampled through the **mirrored** mapping (§3.1), i.e. not at the enemy's feet at all. The first correct measurement of the floor at the enemy's position is 0.251 (below-the-feet band mean).

### 4.4 Criteria 1 and 2 remain HUD-derived

In the night frame the maximum possible body pixel is the emissive level, ≈0.132. An `enemyMax` of 0.933 **cannot** be an enemy pixel; it is the white crosshair and the HUD text, which lie inside the old sampled box. Criteria 1 and 2 therefore still pass on interface pixels, not on the enemy. They were left exactly as they were, per instruction, and are unchanged between runs. They are not evidence that the enemy is readable.

### 4.5 The night artifact frame (frame-wide line) in run 13

```
PASS: Level 02 night readability .../Level02_Night_Enemy_Readable.png (21:00, graybox enemy at 3,8 m):
enemy luminance mean 0,132 / max 0,933; adjacent background mean 0,132 / max 0,231;
ground patch max 0,075; wall/pillar patch max 0,405 (sampled 175x375 px in 1920x1080).
```

This line now evaluates only criteria 1 and 2 (the criterion-C gate was removed from it and moved to the silhouette sample), which is why it reports PASS in run 13 where the same line reported FAIL in run 12.

### 4.6 No functional regression

| | Run 12 | Run 13 |
|---|---|---|
| PASS | 74 | **75** |
| FAIL | 1 | **1** |
| Identity of the FAIL | frame-wide night readability, criterion C, 0.000 | night **silhouette** readability, criterion 3, −0.024 |

The accounting is exact. Run 12's single failing line was the frame-wide night readability (verified in the preserved run-12 file). In run 13 that line became a PASS — it no longer evaluates criterion C — and exactly one new line (the silhouette sample) was added and failed. One line moved FAIL → PASS, one line was added as FAIL: 75 PASS / 1 FAIL. Because run 13's FAIL count is still exactly 1 and that one line is the new silhouette check, **no other check can have failed**, and no run-12 PASS was withdrawn. Runtime errors: none. Warnings observed: none.

---

## 5. Functional acceptance results (run 13)

**All functional checks passed.** Kept separate from the visual acceptance failure: the FAIL in §1/§4 is a readability measurement; nothing below failed.

### 5.1 Level 01 — `Level01_CursedForest` (full suite PASS)

| Area | Measured result |
|---|---|
| NavMesh | One `NavMeshSurface` on `LevelRoot/Environment`, `Level01_CursedForest_NavMesh.asset`, bake bounds `(41.10, 8.90, 41.10)`, runtime **579 verts / 259 tris**, confined to the arena (max \|x\| = 19.83, max \|z\| = 19.00) |
| EnemySpawn validation | Spawn 1 `(-15.00, 0.00, 13.00)` → 0.067 m off-mesh, 34.63 m path, `PathComplete`; Spawn 2 `(0.00, 0.00, 16.00)` → 0.067 m, 29.00 m; Spawn 3 `(15.00, 0.00, 10.00)` → 0.067 m, 27.47 m; Spawn 4 `(-16.00, 0.00, -3.00)` → 0.067 m, 18.87 m. Every corner inside the arena |
| Cover navigation | Baked cover blocks the straight 29.62 m spawn→player line (raycast hit at `(-7.05, 0.07, -0.33)`), so navigation turns through 4 corners over 34.03 m |
| Boot / runtime counts | One scene-local player, one enabled gameplay camera, one AudioListener, one GameSession, one Phase 4 test enemy, eight owned input actions with no duplicate ownership |
| Walk speed | 4.500 / 4.500 m/s normal / T (expected 4.5 both) |
| Weapon cadence | 0.2728 / 0.2627 s normal / T (25 damage, 0.25 s interval) |
| Physics | 0.968 / 0.958 m/s normal / T — unchanged by the clock accelerator |
| Clock | 4.250 game-min/s normally and 34.000 with T held (×8), while physics, movement, cadence and navigation stayed untouched; `Time.timeScale` stayed 1, `fixedDeltaTime` 0.0199999921 |
| Detection | Player at 25.00 m detected → Chase with an active NavMeshAgent; no attack fired at that range |
| Chase | Closed 30.02 m to melee in 8.00 s, peak clearance 7.63 m around baked cover, cruise 2.942 m/s (2.692 m/s with T) from 1704/601 samples, never stalling > 1.5 s, never leaving the arena (max \|x\|,\|z\| = 15.00) |
| Melee range | Entered Attack only at valid melee range (1.285 m) with clear line of sight |
| 10 damage per hit | 100 → 90 → 80 HP, **exactly 10 damage per hit**, 2 attack events, HUD `80 / 100` |
| ~1 second cooldown | **1.0010 s**, stand-off 1.204 m within the 1.60 m range (closest 1.204 m, floor 0.625 m), facing 0.0° |
| T isolation | With T held the enemy landed 2 attacks on the **same 1.0042 s cooldown** as the measured 1.0010 s without T; player 80 → 60. The accelerator does not touch combat timing |
| Clear LOS | Exactly 10 damage, 60 → 50 |
| Blocked LOS | Cover across the eye→chest line: player held at 50 HP for **1.8 s** (> the 1.0 s cooldown) with **no attack event** — no damage through cover |
| Resumed LOS damage | Damage resumed at exactly 10 per hit once the line was clear again, 50 → 40 |
| Disengage / re-engage | Retreating 11.78 m returned the enemy to Chase within one sense tick and suppressed damage at 40 HP; it re-engaged only after closing back inside the 1.6 m range (1.37 m), with no attack beyond the 2.0 m release range |
| Player death | 3 hits at 10 damage took the player 30 → 0; one death event and the death HUD observed |
| R retry | Reloaded only the current level, destroyed the old player and enemy, restored 100 HP with one fresh enemy at 75 HP, and **preserved the session clock at 767.64270601177122** (not reset to 09:00) |
| Weapon 75 → 50 → 25 → 0 | First hit through the real LMB path took the enemy 75 → 50 on its own capsule; the full sequence ran **75 → 50 → 25 → 0 over exactly three hits** totalling 75 damage |
| Enemy death exactly once | **Exactly one death event** across the whole sequence |
| Post-death shutdown | Attacks stopped, navigation and collision disabled, one death event, no further player damage, visual hidden after 0.75 s, no recurring exceptions |
| Scene hand-off | The same scene-local enemy was used for navigation, melee, LOS, death/retry and the weapon sequence; the Level 01 → Level 02 load preserved the session and destroyed the previous scene's enemy with its scene |

### 5.2 Level 02 — `Level02_CorruptedRuins` (full tail PASS)

| Area | Measured result |
|---|---|
| NavMesh | One `NavMeshSurface` on `LevelRoot/Environment`, `Level02_CorruptedRuins_NavMesh.asset`, bake bounds `(41.10, 6.98, 41.10)`, runtime **453 verts / 203 tris**, confined to max \|x\| = 19.00, max \|z\| = 19.00 |
| EnemySpawn validation | Spawn 1 `(-16.75, 0.00, 12.00)` → 0.089 m off-mesh, 33.52 m path, `PathComplete`; Spawn 2 `(0.00, 0.00, 16.00)` → 0.067 m, 29.32 m; Spawn 3 `(15.00, 0.00, 10.00)` → 0.070 m, 28.35 m; Spawn 4 `(-16.00, 0.00, -3.00)` → 0.067 m, 19.84 m |
| Cover navigation | Cover blocks the straight 28.39 m spawn→player line (raycast hit at `(-0.25, 0.07, 13.33)`), forcing a 4-corner 28.65 m detour |
| Walk / cadence / physics | 4.500 / 4.500 m/s · 0.2606 / 0.2599 s · 1.012 / 1.013 m/s — unchanged by the accelerator |
| Clock | 1.500 → 12.000 game-min/s (×8 with T); reached **1260 min = 21:00** with HUD and visual state agreeing; `Time.timeScale` 1, `fixedDeltaTime` 0.0199999921 |
| Detection | Player at 15.48 m detected → Chase with an active NavMeshAgent; no attack at that range |
| Chase | Closed 29.00 m to melee in 5.76 s, peak clearance 1.42 m around baked cover, cruise 2.913 m/s (2.906 m/s with T) from 1133/589 samples, never leaving the arena (max \|x\|,\|z\| = 16.00) |
| Melee range | Entered Attack only at valid melee range (1.233 m) with clear line of sight |
| 10 damage per hit | 100 → 90 → 80 HP, **exactly 10 damage per hit**, 2 attack events, HUD `80 / 100` |
| ~1 second cooldown | **1.0006 s**, stand-off 1.185 m within the 1.60 m range (closest 1.185 m, floor 0.625 m), facing 0.0° |
| T isolation | With T held: 2 attacks on the **same 1.0050 s cooldown** as 1.0006 s without T; player 80 → 60 |
| Clear LOS | Exactly 10 damage, 60 → 50 |
| Blocked LOS | Player stayed at 50 HP for **1.8 s** (> the 1.0 s cooldown) with **no attack event** |
| Resumed LOS damage | Exactly 10 per hit, 50 → 40 |
| Weapon 75 → 50 → 25 → 0 | First hit via the real LMB path 75 → 50; sequence **75 → 50 → 25 → 0 over exactly three hits** |
| Enemy death exactly once | **Exactly one death event** |
| Post-death shutdown | Attacks stopped, navigation and collision disabled, one death event, no further player damage, visual hidden after 0.75 s, no recurring exceptions |
| Runtime counts | One player, one enabled gameplay camera, one AudioListener, one GameSession, one Phase 4 test enemy, eight owned input actions, no duplicate ownership |
| Cleanup | Temporary probes and blockers cleared; no gameplay enemy, wave, portal or upgrade object created |
| **No runtime errors** | `Time.timeScale` stayed 1 and `Time.fixedDeltaTime` stayed 0.0199999921 for the whole run; **no runtime errors or exceptions**, warnings observed: **none** |

**The chase-stall watchdog was re-armed around the new sample.** `NightSilhouette` deliberately holds the enemy still for about a second to take its two frames, so `ApproachTrial` restarts the stall timer from the enemy's post-sample position. Without that, the harness's own pause would have been reported as an enemy stall (the watchdog allows 1.5 s). The measured chase evidence above is otherwise untouched: both scenes still required 1704/601 and 1133/589 cruise samples and both met the ±0.4 m/s cruise bound. Continuous approach sampling is also suspended during the sample and the resumption frame is dropped (its `dt` exceeds the 0.25 s window), so the freeze cannot be recorded as navigation.

---

## 6. Measurement-integrity caveats

Recorded honestly rather than resolved by choosing a flattering rule.

1. **The HUD is still drawn in the silhouette sample frame.** `NightSilhouette` disables the canvas found by `hud.GetComponentInParent<Canvas>()`, but the captured frame clearly still shows the `SALUD` panel, the `21:00 / Night` clock, the `Mantén T` hint and the crosshair. The stated premise "a frame the interface is not drawn over" is therefore **not fully satisfied**, and the cause was not instrumented. The crosshair sits on the enemy's chest, inside the body mask.
   **This cannot explain the failure, and it can only have flattered the enemy.** The crosshair is a small bright feature inside a 114 647-pixel body sample; even generously assuming 2 000 interface pixels at ~0.5 luma, the body mean could be inflated by at most ≈0.006, against a shortfall of 0.044. Removing the interface would make the difference *more* negative, not less. The emission control is unaffected either way: the interface contributes identically to both frames, so the measured `bodyDrop` of +0.081 is purely the enemy's emission. The background band's 0.000 drop confirms no interface or enemy element in the band moved between frames.
2. **The background band's brightest component is the floor at the enemy's feet (0.251).** This is a property of Level 02's night graybox floor slabs, not of the enemy, and it is what the criterion measures against — as the criterion asks.
3. **Timing mismatch (pre-existing, not introduced here).** The frame-wide `NightReadability` sample is computed after its 0.45 s wait while the PNG was rendered earlier, so the enemy moves slightly between the render and the AABB read (run 13: 3.8 m reported for the frame-wide line, 2.9 m for the silhouette line). **This does not affect the silhouette measurement**, which freezes the enemy and the camera across both of its captures and its mask build, so mask and pixels agree by construction.
4. **The mirrored-mapping defect in `NightReadability` remains** (§3.1). It was left in place by instruction, so criteria 1 and 2 are computed from the vertically flipped region. It does not affect the corrected criterion 3.
5. **`enemyMax 0.933` in the silhouette sample** is the crosshair/interface white, not an enemy pixel (the emissive body ceiling is ≈0.132). Only the mean-based criterion 3 is used for the silhouette verdict.
6. **Residual, unused by the verdict:** `masked` reports `bodyMax 1.000` and `backgroundMax 1.000`, both interface pixels. They do not enter `difference`.

---

## 7. Protected-state audit

| Audit | Result |
|---|---|
| Compile errors | **Clean** — `hasCompilationErrors: false`. (One first-compile error, `CS0119` on a `Path` name collision with the harness's own `Path(Transform)` method, was corrected to `System.IO.Path` before the run.) |
| `Enemy_GrayboxBody.mat` / `Enemy_GrayboxAccent.mat` | **Byte-identical before and after the run** (§2) |
| `Level01_CursedForest.unity` | **Byte-identical before and after** — `761574D0…D466`, 276710 bytes, the same values carried since run 11. No `SaveScene` was made |
| `Level02_CorruptedRuins.unity` | **Byte-identical before and after** — `1CFCE4F9…264AA`, 271173 bytes |
| `BasicEnemy` collider | **Unchanged.** `m_Radius: 0.4`, `m_Height: 1.8`, `m_Direction: 1` (**Y-Axis**), `m_Center: {x: 0, y: 0.9, z: 0}`, `m_IsTrigger: 0`, `m_Enabled: 1` |
| Level 02 lighting / fog / exposure / `DayNightCycle` | **Untouched** — no code or scene edit; Level 02's scene file digest is unchanged |
| Play Mode | **Stopped**; editor left in Edit Mode |
| Runtime errors | None; warnings observed: none |

**Scope note on the hash baseline.** `Assets/Scenes/Level01_CursedForest.unity`, `Assets/Scenes/Level02_CorruptedRuins.unity` and both enemy materials are absent from the 33-file `Phase3Baseline.txt`, so the 33-file audit does not cover them. Their protection rests on the before/after SHA256 equality tabulated in §2, taken in the same session, plus the absence of any `SaveScene` call.

---

## 8. Screenshot inventory (15 artifacts)

| File | Time / lighting | What it proves |
|---|---|---|
| `Level01_Enemy_Chasing.png` | Day, 540.0 min, 100 HP | Harness Day baseline: the enemy detected and chasing through the arena |
| `Level01_Melee_Damage.png` | Day, 736.4 min, 80 HP | Melee contact: exactly 10 damage per hit, HUD `80 / 100` |
| `Level01_Player_Damaged_HUD.png` | Day, 736.4 min, 80 HP | The HUD health readout tracks player damage correctly |
| `Level01_CursedForest_Melee_ClearLOS.png` | Day, 764.4 min, 40 HP | Clear-LOS damage resumption after an obstructed interval |
| `Level01_PlayerDeath_HUD.png` | Day, 767.6 min, 0 HP | Player death: 3 hits at 10 damage and the death HUD |
| `Level01_Enemy_HitByWeapon.png` | Day, 790.9 min, 90 HP | First weapon hit through the real LMB path (75 → 50) |
| `Level01_Enemy_Dead.png` | Day, 802.7 min, 90 HP | The 75 → 50 → 25 → 0 sequence ending in exactly one death event |
| `Level01_Day_Enemy_Material.png` | Day, 624.45 min (10:24), 100 HP, probe 4.81 m | Material regression — Day: body renders normal dark-maroon, no emissive/neon regression |
| `Level01_Sunset_Enemy_Material.png` | Sunset, exactly 1050 min (17:30), 100 HP, probe 4.81 m | Material regression — Sunset: scene coherent, enemy readable, no emissive/neon regression |
| `Level02_Night_Enemy_Readable.png` | Night, 1260.0 min (21:00) | Frame-wide criteria 1 and 2 only (PASS, HUD-derived): mean 0.132 / max 0.933 vs ring 0.132 / 0.231 |
| **`Level02_Night_SilhouetteSample.png`** | **Night, 1260.0 min, enemy at 2.9 m** | **The corrected criterion-3 measurement: body silhouette 0.147 vs isolated background 0.171 → −0.024** |
| **`Level02_Night_SilhouetteSample_EmissionOff.png`** | **Night, 1260.0 min, same mask** | **The validity control: body 0.066, background 0.171 — proves the mask is on the enemy and the band is enemy-independent** |
| `Level02_Night_Melee_Damage.png` | Night, 1260.0 min, 80 HP | Night melee: 10 damage/hit, 1.0006 s cooldown, stand-off 1.185 m |
| `Level02_CorruptedRuins_Melee_ClearLOS.png` | Night, 1260.0 min, 40 HP | Night LOS: blocked for 1.8 s with no attack, then exactly 10 damage on resume |
| `Level02_Enemy_HitByWeapon.png` | Night, 1260.0 min, 30 HP | Night weapon sequence 75 → 50 → 25 → 0 with exactly one death event |

The two silhouette frames are new in run 13. All other artifacts were regenerated by the run.

---

## 9. Remaining decision

**The remaining Phase 4 blocker is only:**

> **Night readability criterion 3** — `bodyMean − backgroundMean >= +0.020`, measured correctly in run 13 at **−0.024** (shortfall 0.044).

The correction process is now finished and its outcome is unambiguous:

- The measurement no longer depends on a projected rectangle: the body mean is taken over pixels the enemy's own body mesh covers, the accent pieces are reported separately, and the background comes from a band that begins outside the silhouette.
- The measurement is **validated by its own control**: switching the enemy's emission off darkens exactly the pixels the mask calls the body (+0.081) and leaves the background band bit-for-bit as it was (0.000).
- Under that valid instrument the enemy body is **darker** than the surroundings it is seen against at 21:00, because Level 02's night floor at the enemy's own feet (0.251) is brighter than the enemy's emissive body (0.147).

**No material was changed in response, and no emission was increased.** No fix is proposed or applied in this report: no gameplay code, no material, no lighting, no fog, no exposure, no `DayNightCycle`, no harness assertion, no threshold, no NavMesh, and no Phase 1–3 system.

Phase 4 is **not** marked complete, its acceptance condition remains unmet, and **Phase 5 must not start**.
