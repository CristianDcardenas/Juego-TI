# Phase 2.1 — Level02 Twilight / Night Readability Correction

## Result

Completed a Level02-only visual correction and reviewed new captures against the approved Phase 2 captures at exactly 19:00 (1140 absolute minutes, Twilight) and 21:00 (1260, Night), using the same preview camera and unchanged geometry.

The scene remains dark and corrupted, with a purple Twilight sky and deep-blue Night sky. Floor and paving are now more distinguishable from low cover; front/top faces of cover, pillars, broken walls and the distant lintel remain visible. Three temporary neutral dark 1.8 m capsules also had distinct silhouettes at representative arena positions at both timestamps. This supports future silhouette readability in the tested view, not a guarantee for every future enemy material, pose or viewpoint.

No Phase 3 work was started.

## Exact persisted project changes

1. Created `Assets/Game/Config/DayNightSettings_Level02.asset` (plus Unity-generated meta) by copying the shared DayNightSettings asset, then changing only lighting/ambient/fog values in its Twilight and Night keys.
2. Modified `Assets/Scenes/Level02_CorruptedRuins.unity`: changed the existing `LevelRoot/Lighting/Sun` DayNightCycle `settings` reference to this Level02-only profile. No hierarchy, geometry, camera, collider, local-light or material edits were performed.

No C# file under Assets was created or modified. The runtime architecture is unchanged. The new profile is consumed by the existing presenter without a new component or subsystem.

## Exact visual values

RGB values below are profile values before the unchanged Level02 atmosphere multipliers. Alpha remains 1.

| Property | Twilight 19:00: previous -> corrected | Night 21:00: previous -> corrected |
|---|---|---|
| SunEuler | (-8, -110, 0) -> (16, -110, 0) | (-25, -130, 0) -> (24, -130, 0) |
| SunIntensity | 0.15 -> 0.48 | 0.10 -> 0.40 |
| SunColor | (0.48, 0.53, 1.00) -> (0.62, 0.64, 0.90) | (0.36, 0.52, 0.95) -> (0.55, 0.68, 0.92) |
| AmbientSky | (0.57, 0.58, 0.71) -> (0.70, 0.72, 0.86) | (0.52, 0.60, 0.76) -> (0.64, 0.73, 0.89) |
| AmbientEquator | (0.49, 0.46, 0.58) -> (0.60, 0.61, 0.75) | (0.42, 0.49, 0.64) -> (0.55, 0.63, 0.78) |
| AmbientGround | (0.35, 0.32, 0.42) -> (0.42, 0.44, 0.57) | (0.30, 0.36, 0.48) -> (0.38, 0.46, 0.59) |
| FogColor | (0.22, 0.20, 0.33) -> (0.24, 0.23, 0.36) | (0.10, 0.13, 0.22) -> (0.14, 0.18, 0.28) |
| FogDensity | 0.017 -> 0.012 | 0.019 -> 0.013 |

The existing single directional now supplies cool downward moon-like light at those keys rather than pointing upward from below the horizon. It was not supplemented by another directional light.

Effective runtime directional intensity after the unchanged 0.86 sunlight multiplier:
- Twilight: 0.129 -> **0.4128**.
- Night: 0.086 -> **0.3440**.

Effective fog density after the unchanged 1.45 fog multiplier:
- Twilight: 0.02465 -> **0.01740**.
- Night: 0.02755 -> **0.01885**.

**Exposure remains 0.85 at both timestamps.** Sky zenith/horizon colors, key names and all five key timestamps remain unchanged. Day, Afternoon and Sunset keys are identical to the shared profile. Existing interpolation naturally blends toward the corrected Twilight/Night keys; no interpolation logic or timing was changed.

The original two local fill lights and emissive corruption materials were left unchanged; the ambient/directional/fog correction was sufficient for the tested view.

## Before / after comparison

- Previous Twilight/Night captures had low contrast between ground, cover and wall surfaces. The corrected captures show brighter cool-lit paving/cover tops, clearer cover side faces and more legible pillar/wall planes, without lifting the sky exposure.
- The central floor remains darker than paving and cover, giving navigable-ground separation rather than an evenly bright scene.
- The sky remains purple at Twilight and deep blue at Night. Neither capture reads as daylight. Warm Sunset key values are unchanged.
- Three runtime-only dark neutral capsules (1.8 m high, no colliders, scripts or AI) were visible against the floor/architecture at both timestamps. They were removed before the final runtime check and were never saved into the scene.

## New screenshots

All are 1017 x 572 pixels under `.Aura/Automation/Phase21Screenshots/`:

| File | Exact time | Absolute minutes | Purpose |
|---|---|---:|---|
| Level02_Twilight_1900.png | 19:00 Twilight | 1140 | Clean corrected arena |
| Level02_Night_2100.png | 21:00 Night | 1260 | Clean corrected arena |
| Level02_Twilight_1900_SilhouetteProbes.png | 19:00 Twilight | 1140 | Temporary silhouette visibility check |
| Level02_Night_2100_SilhouetteProbes.png | 21:00 Night | 1260 | Temporary silhouette visibility check |

The clean corrected images were visually compared with the original files in `.Aura/Automation/Phase2Screenshots/`. Original images were not overwritten and their byte hashes were verified unchanged.

## Validation / safeguards

PASS:
- Compile check: **No compile errors**.
- Runtime capture observer: **no new runtime errors, exceptions or asserts logged**.
- Exactly 1140/1260 absolute minutes and the expected state names for all four captures.
- Same preview-camera transform, FOV and clipping values.
- Unchanged Level02 authored geometry/transforms/mesh references after reopening the saved scene.
- Runtime camera/transforms unchanged, excluding the intentionally animated directional rotation and Unity's automatic static-batching mesh substitutions.
- One shadowed directional plus exactly two unshadowed local lights.
- No SSAO renderer feature, no realtime GI; baked GI also remains disabled.
- Time.timeScale remained 1 during capture; the existing clock-suspension hook was used to freeze screenshots, never a backward time reset.
- New profile names/timestamps/sky colors/exposure unchanged and original first three keys identical.
- Clock inspector values retained: 1.5 game-minutes/real-second, 1260 progression ceiling, 8x T multiplier, 1080 Editor cold-start value.

Byte-identical protected files include Level01 scene/meta, GameSession, LevelController, LevelConfig, DayNightCycle, DayNightSettings source, shared DayNightSettings asset, input action asset/meta, quality/editor/build settings, graybox pipeline/renderer/profile, all existing materials/meshes, sky shader/material and the two original comparison screenshots.

The only new runtime-session warning was the already-approved direct-Level02 Editor fallback at 18:00. Pre-existing Phase 1 compiler warnings remain; no runtime-script changes were made to silence them.

The capture harness initially compared Unity's runtime Combined Mesh references to authoring mesh references. Its verification was corrected to check runtime transforms/camera and strict original mesh references in the final Edit Mode audit. This was a validation-only mismatch, not a scene geometry modification or gameplay error.

## Additional evidence files

Created outside Assets for this correction:
- `.Aura/Automation/Phase21Readability.cs`: one-off native Editor setup/capture/audit helper; no runtime gameplay component.
- `.Aura/Automation/Phase21Baseline.txt`: protected-file hashes.
- `.Aura/Automation/Phase21Geometry.txt`: original Level02 geometry/camera signature.
- `.Aura/Automation/Phase21Before_Level02_CorruptedRuins.unity`: pre-correction scene backup.
- `.Aura/Automation/Phase21CaptureLog.txt`: exact timestamps and effective visual values.
- `.Aura/Automation/Phase21RuntimeValidation.txt`: final runtime capture/budget/cleanup PASS.
- This report and the four new screenshots above.

## Stop state

Stopped in Edit Mode with Level02 active, compilation clean, temporary silhouette probes removed, and no gameplay architecture edits. **Phase 3 has NOT started.**
