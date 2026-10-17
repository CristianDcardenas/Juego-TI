# Phase 7 — Level01 enemy visual correction pass (Visual03 meshes)

Date: 2026-10-17
Scene: `Assets/Scenes/Level01_CursedForest.unity`
Editor: Unity 6000.6.3f1, URP, linear colour space
Status: **plates captured, awaiting visual approval** — gameplay regression still not run.

## What ran

| Step | Script | Mode | Result |
|---|---|---|---|
| F01–F05 turnaround | `.Aura/Automation/EnemyVisTurnaround2.cs` | Play Mode | complete, 5/5 captured |
| F06–F08 in-level | `.Aura/Automation/EnemyVisPlates2.cs` | Play Mode | complete, 3/3 captured |
| Night readability gate | `.Aura/Automation/NightGateLevel01.cs` | Play Mode | **PASS** |

Both plate scripts are the proven Phase 7 capture harnesses re-pointed at a fresh output folder
(`Phase7Level01EnemyShots2`) so the previous model's plates stay intact for comparison. They render
through a dedicated camera into a linear `ARGBHalf` RenderTexture, read back with `ReadPixels`, and
encode to sRGB explicitly — no `ScreenCapture`, no URP post-processing, HUD excluded.
`CapturePlates02.cs` (edit-mode variant) was superseded and never run.

Console during all three runs: **0 errors, 0 exceptions.** The only warnings are
`[Enemy] No PlayerHealth in the active scene ... stays idle`, emitted at the moment each script
re-activates the wave enemies it parked (`SetActive(false)` → `SetActive(true)`). Automation
artefact, not a change to gameplay code.

## Plate measurements

Turnaround — studio, 1080×1440, fov 40, 3.60 m, elevation 6°, 8 renderers / 2808 verts / 936 tris,
bounds `size (1.02, 2.15, 0.58)`:

| Plate | Subject content | Body luma |
|---|---|---|
| F01_Front | 20.8 % | 0.2924 |
| F02_FrontThreeQuarter | 21.7 % | 0.2900 |
| F03_Side | 12.7 % | 0.2858 |
| F04_BackThreeQuarter | 20.5 % | 0.3296 |
| F05_Back | 19.0 % | 0.3448 |

In-level — 1600×900, fov 42, 3.40 m, plate camera at eye height 1.50 m, wave parked:

| Plate | State / clock | Mean luma | Contrast |
|---|---|---|---|
| F06_Level01_Day_FPS | Day 09:00 | 0.3049 | 0.1404 |
| F07_Level01_Sunset_FPS | Sunset 17:30 | 0.1691 | 0.0687 |
| F08_Level01_Night_FPS | Night 21:00 | 0.1517 | 0.0577 |

No frame is near-uniform (all ≫ the 4 % / 0.02 failure thresholds), so nothing is a blank render.

## Night readability gate (re-measured, not weakened)

Gate constants unchanged: body-mean − background-mean ≥ 0.020, margin 8 px, band 20 px,
1920×1080, mask rasterised from the enemy's own triangles, emission-off control frame.

**PASS — body mean 0.213 − background mean 0.161 = 0.052** (required ≥ 0.020).

Supporting numbers: 12553 body px / 174 accent px / 740 other; body max 0.426, min 0.112;
emission-off control body mean 0.033 (down 0.180), background unchanged — so the mask is provably
measuring the enemy's own emission and not the background.

Compared with the previous record (`0.243 − 0.155 = 0.088`, old meshes + blue emission), headroom
fell from 4.4× to 2.6× the requirement. The warm rebalance cost luminance; the gate still passes.

## Visual assessment of the captured plates

Reads correctly:

- Silhouette is distinct at FPS distance: antler branches, long clawed forearms, brow ridge,
  splayed toes.
- Night: the body is now warm brown instead of the previous flat cool grey — the emission-hue fix
  works, and the creature separates from the dark blue arena.
- Eyes plus chest fissure give one immediate focal read at 3.4 m; nothing else in the frame competes.

Defects still visible in the plates (enemy only):

1. **Forearm corruption crack reads detached** — in F02, F03 and clearly in F04 the magenta bar sits
   outside the forearm's silhouette near the wrist instead of lying in the surface.
2. **Shoulder crack reads as a floating sliver** — F01 and F02 show it on the top edge of the left
   shoulder, partly past the body outline.
3. **Cardboard thinness** — depth 0.58 m against 2.15 m height. From the side (F03) and rear
   three-quarter (F04) the chest, back and shoulder plates read as flat boards edge-on; the rear
   (F05) is one blank slab with the waist moss reading as a green wedge.
4. **Right-shoulder growth reads as a horn/shield, not a branch** — F01, F02, F04, F05. It is the
   widest silhouette break and the least organic element.
5. **Surface is uniform per face** — no bark striation or tonal breakup, so at Sunset the whole
   creature goes flat olive-khaki (F07) and at Night flat orange (F08). The read is carried entirely
   by silhouette plus the two emissive accents.
6. **Accent saturation is "neon pink", not corrupted violet** — accent mean 0.369 of 0.402 max; the
   eyes are the single brightest element in every frame.

## Environment observation (not the enemy)

All three in-level plates show one long, thin, flat green-grey plank crossing the frame diagonally
from lower-left and passing across the creature's horns. It is real rendered level geometry, not
development visualisation: it appears in an offscreen RenderTexture render (editor gizmos cannot),
it depth-occludes the enemy, and it is not parented to the enemy. The specific object was not
isolated — the `P7_Foliage` / `P7_Distant` A/B was not executed in this pass.

## Untouched (verified by construction of the scripts)

`BasicEnemy_Level01` root `Transform` / `NavMeshAgent` / `CapsuleCollider` (r 0.40, h 1.80,
c 0.00/0.90/0.00), `EnemyController`, `EnemyHealth`, `EnemyConfig_BasicEnemy`, `WaveManager`,
`BasicEnemy.prefab`, `Enemy_GrayboxBody.mat`, and all scene / prefab / material assets. Both plate
scripts only instantiate a stand-in, park wave enemies, move lights and a render camera, and restore
and destroy everything on finish. No scene was saved.

## Still outstanding

- Gameplay regression (wave counts 3/4/5, chase, melee 10 dmg @ 1 s, weapon 75→50→25→0, one death,
  ≤5 alive, no new colliders, no exceptions) — not run, per the earlier explicit pause.
- Identification of the green plank in the in-level plates.
- Level02 enemy, weapon redesign, combat VFX — out of scope.
