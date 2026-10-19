# Arcane Floor Overlay — Final Report

Animated rune/energy floor overlay for Level01_CursedForest and Level02_CorruptedRuins.
Pure additive/multiply overlay: no colliders, no gameplay, lighting, fog or post-processing changes.

---

## 1. Assets added

### Shaders (HLSL, URP, `Assets/Game/VFX/`)

| Shader | Pass/Blend | Function |
|---|---|---|
| `ArcaneRune.shader` | premultiplied additive, `ZWrite Off`, `Cull Off` | ring clusters, radial ticks, glyph band, sequential activation, outward wave |
| `GroundEnergyFlow.shader` | premultiplied additive | `_Mode 0` flowing strip lanes, `_Mode 1` expanding ring |
| `GroundEngraving.shader` | `Blend DstColor Zero`, Queue `Transparent-20` | multiply overlay: paving joints, cracks, grime |
| `ArcaneMote.shader` | additive point sprite | honours particle vertex colour |

All use `CBUFFER_START(UnityPerMaterial)` + `Core.hlsl` and are driven from `_Time` in the fragment stage (no per-frame material writes).

### Materials — 22 total (11 per level), verified on disk

`Assets/Game/Materials/Arcane/Level01/` and `/Level02/`:
`RuneGreat`, `RuneSigil`, `RuneRingOuter`, `RuneRingInner`, `RuneHover`, `FlowLane`, `FlowCrack`, `PulseRingA`, `PulseRingB`, `Engraving`, `Mote`.

Level01 palette is violet/cyan (rune `0.66,0.34,1`); Level02 is cyan-shifted (`0.32,0.80,1`) to match `P7_PortalRune`.

### Geometry and texture

- `Assets/Game/Models/ArcaneFloor/ArcaneQuad.asset` — 4 verts, planar UVs.
- `Assets/Game/Models/ArcaneFloor/ArcaneDisc.asset` — 98 verts / 96 segments, planar UVs.
- `Assets/Game/Textures/Arcane/ArcaneMote.png` — 64×64 procedural radial falloff (Clamp, Bilinear, mips, `alphaIsTransparency`).

### Code

- `Assets/Game/Scripts/World/ArcaneFloorAnimator.cs` — hover bob + yaw, caches `basePositions`/`baseEuler` so authored tilt survives.
- `Assets/Game/Editor/ArcaneFloorSetupTools.cs` — idempotent installer (re-runnable, destroys a prior `ArcaneFloor` group first).
- `Assets/Game/Editor/ArcaneFloorSetupRun.cs` — `execute_script` entry point.

### Scene content — `LevelRoot/Environment/ArcaneFloor`

Level01: 29 children, 9 animated hover elements. Level02: 26 children, 6 hover elements.
Engraving quad 40×40 at y `0.123`; rune discs `0.127`–`0.1278`; flow lanes `0.1265`; pulse rings `0.1245`/`0.125`; hover runes `0.2`–`0.575`; L01 hover stones at y `0.95`.
All planes sit above the highest measured ground surface (L01 carpet top `0.1179`, L02 steps `0.09`), so nothing is buried.

---

## 2. Defects found and fixed during authoring

1. **Inverted `Stripe()` helper.** Returned 1 across the whole period instead of only near integers, flooding the entire 19 m central sigil (luma 0.238 → 0.304 from that layer alone). Corrected to `smoothstep(0.5 - halfWidth, 0.5, d)`; band sharpness then widened (e.g. `_RingSharp` 0.022 → 0.045) so ~7 cm bands do not alias.
2. **Over-bright lines.** After the coverage fix the additive layers clipped to white; `_Intensity` cut ~2.5× and `_Opacity` to 0.45–0.8, since premultiplied blending also let high alpha flatten the ground beneath the lines.

---

## 3. Visual verification (performed this pass)

All frames rendered off-screen at 1280×720 from the player camera `(0, 1.70, -13)`, fov 76, and inspected directly. Captures: `%LOCALAPPDATA%\AuraForUnity\CapturedImages\`.

| Frame | Result |
|---|---|
| `ArcaneFloor_AllOn / AllOff` (L01, day, edit mode) | Rings, radial ticks, glyph band, flow lanes and both pulse rings **clearly legible**; ground beneath still reads as forest floor. Not washed out. |
| `ArcaneFloor_EngravingOnly` (L01) | Multiply layer shows paving joints, crack lines and grime patches — present but quiet by design. |
| `Level02_AllOn / AllOff` | Overlay **strong** against the dark ruins paving; cyan sigil is the floor's focal point, base luma `0.039` (dark scene). |
| `Level02_EngravingOnly` | Joints/grime visible on the paving. |
| `Level01_Play_Night / _AllOff` (Play Mode, clock forced to 21:00 local) | Runes, flow lanes, sigils and hover quads all read at night. Sampled-strip luma **0.181 vs 0.147 (+0.034, +23%)**. No runtime errors or exceptions. |

**On the earlier "+0.009, too subtle" reading:** the probe's sample rectangle was tuned for a 640×360 buffer and, at 1280×720, covers only a small grass/dirt strip dominated by trees and rocks (all-on 0.198 vs off 0.199). Average luma over such a strip is not a valid proxy for a sparse line overlay — the paired frames above are the evidence, and they show the effect at full strength.

The night check jumped the authoritative clock with `GameSession.AdvanceToNextOccurrenceOfTimeOfDay(1260)` followed by `DayNightCycle.RefreshPresentation()`, so 21:00 was observed without waiting out the accelerated cycle. The clock change lived only inside that Play session.

---

## 4. Optimisation

- 29 renderers (L01) / 26 (L02), all **unlit**, shadows off, light-probe off, motion vectors off, no colliders.
- 22 shared materials, 2 shared meshes, no per-frame material property writes and no material instancing — motion is entirely in the shader.
- Only per-frame CPU cost is `ArcaneFloorAnimator` writing transforms for the 9 (L01) / 6 (L02) hover elements.
- Draw order is fixed by queue: engraving in `Transparent-20` first, then additive layers — otherwise engravings would be darkened after being lit.
- Only the 40×40 engraving quad and the 34 m pulse quad have meaningful screen area; the rune discs are masked to thin bands in the fragment shader.

---

## 5. Limitations

- Engraving is deliberately subtle (`_Strength .8`, `_CrackStrength .75`, `_Grime .16`); it darkens the frame only slightly. Raise those three values if a more pronounced carved look is wanted.
- Level02's central sigil is intentionally the brightest element and its core is near-white; that is the designed focal point, not clipping of the ring structure.
- Verification is single-instant captures at 1280×720. No frame-time profiling was run; the effect is shader-bound and additive, so cost scales with overdraw on the two large quads.
- `P7_ForestGround`, `P7_RuinsGround` and `P7_CorruptionViolet` were left byte-identical; no global material, light, fog or volume was modified.
- Three temporary editor probes remain on disk and can be removed on request: `ArcaneFloorProbe.cs`, `ArcaneFloorProbe02.cs`, `ArcaneFloorLumaProbe.cs` (the last is now also the frame-capture harness).
- `Probe.txt` was regenerated during this pass by a read-only geometry audit re-run.

---

## 6. Checks performed

| Check | Result |
|---|---|
| `check_compile_errors` | No compile errors |
| EditMode render pass, Level01 (all-on / all-off / per-layer / engraving-only) | PASS |
| EditMode render pass, Level02 (all-on / all-off / engraving-only) | PASS |
| PlayMode pass, Level01 at 21:00 local | PASS, no errors or exceptions |
| Scene state after runs | Level01 active, Play Mode stopped, overlay groups restored active |
| Gameplay systems (`EnemyController`, boss, waves, portal, HUD, `LevelPortal`) | untouched |
