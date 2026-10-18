# Immersive Spatial Audio — Handoff

Project: Juego TI · Unity 6000.6.3f1 (URP) · Scenes: `Level01_CursedForest`, `Level02_CorruptedRuins`
Result: **ALL CHECKS PASSED** — Level01 105 checks, Level02 105 checks, 0 failures, no warnings or exceptions from the audio code.

---

## 1. Files added

### Runtime — `Assets/Game/Scripts/Audio/` (namespace `JuegoTI.Audio`)

| File | Role |
|---|---|
| `AudioCue.cs` | One authored sound: clip variants, volume, pitch spread, min/max distance, rolloff, spatial blend, loop. |
| `GameAudioLibrary.cs` | ScriptableObject holding the 13 cues + one gain per mixing group and the master. All tuning lives here. |
| `ProceduralAudioFactory.cs` | Builds every fallback clip with `AudioClip.Create` and caches it. Effects mono 44.1 kHz, ambience stereo seam-crossfaded loops. |
| `GameAudioDirector.cs` | The only owner of playback: 12 pooled 3D voices, cue resolution, per-cue source configuration, cue counters. |
| `WeaponAudio.cs` | `ShotFired`, `ReloadStarted`, `ReloadCompleted` → shot / reload cues, positioned at the muzzle. |
| `EnemyAudio.cs` | `Attacked`, `HealthChanged`, `Died` → attack / hurt / death cues; footsteps driven by distance travelled. |
| `PlayerFeedbackAudio.cs` | `PlayerHealth.HealthChanged` (scaled by damage) and `Died` → hurt / death cues. |
| `PickupAudio.cs` | `AmmoPickup.Collected` → collection chime, played from the pool so it survives the pickup's self-destroy. |
| `AmbienceAudio.cs` | Two looping beds with a day/night crossfade read from `DayNightCycle.LocalTimeOfDay`. |
| `PortalAudio.cs` | `LevelPortal.StateChanged` → the unlock fanfare, once. |

### Editor — `Assets/Game/Editor/`

| File | Role |
|---|---|
| `AudioSystemSetup.cs` | `Tools/JuegoTI/Install Audio System` — creates the library asset and installs every component. Idempotent. |
| `AudioValidationTools.cs` | `Tools/JuegoTI/Validate Audio (Play Mode)` — 18-step acceptance harness, per-scene report + screenshots. |
| `AudioInstallRun.cs`, `AudioValidationRun.cs` | Automation entry shims (call the installer / arm the harness). |

### Assets
* `Assets/Game/Config/GameAudioLibrary.asset` — 13 cues, 13 playable.

### Prefabs edited (no scene file was touched)
* `Assets/Game/Prefabs/Player/Player.prefab` — new child `AudioRig` (director + 4 consumers). Weapon and muzzle wired to the existing `HitscanWeapon` and `CameraRoot/MainCamera/WeaponRoot/RiflePlaceholder/MuzzleFlash`.
* `Assets/Game/Prefabs/Enemies/BasicEnemy.prefab`, `BasicEnemy_Level01.prefab` — `EnemyAudio`.
* `Assets/Game/Prefabs/Pickups/AmmoPickup.prefab` — `PickupAudio`.

---

## 2. Cues implemented — 13 of 13

Every cue has an authored-clip slot *and* a synthesised fallback. The factory is only consulted while the slot is empty, so dropping a real `.wav` into `GameAudioLibrary.asset` replaces a placeholder with no code change and no rewiring.

| Cue id | Trigger (existing event) | Variants |
|---|---|---|
| `weapon.shot` | `HitscanWeapon.ShotFired` | 3 |
| `weapon.reload.start` | `HitscanWeapon.ReloadStarted` | 2 |
| `weapon.reload.complete` | `HitscanWeapon.ReloadCompleted` | 2 |
| `enemy.attack` | `EnemyController.Attacked` | 3 |
| `enemy.footstep` | own movement, every 2.4 m walked | 3 |
| `enemy.hurt` | `EnemyHealth.HealthChanged` (decrease, above 0) | 2 |
| `enemy.death` | `EnemyHealth.Died` | 2 |
| `player.hurt` | `PlayerHealth.HealthChanged` (decrease) | 2 |
| `player.death` | `PlayerHealth.Died` | 1 |
| `pickup.ammo` | `AmmoPickup.Collected` (accepted collection only) | 2 |
| `portal.unlock` | `LevelPortal.StateChanged` → unlocked | 1 |
| `ambience.day` | continuous, weighted by the clock | 1 (6 s stereo loop) |
| `ambience.night` | continuous, weighted by the clock | 1 (6 s stereo loop) |

Nothing missing. 25 generated clips cover the 13 cues.

---

## 3. Spatial configuration

All effects are **mono** — Unity only computes panning and distance attenuation for mono clips, which was verified for every one of them (a stereo effect would have played flat and defeated the feature).

| Cue | spatialBlend | min → max distance | rolloff | volume |
|---|---|---|---|---|
| `weapon.shot` | 0.80 | 4 → 60 m | Logarithmic | 0.90 |
| `weapon.reload.start` | 0.55 | 3 → 25 m | Logarithmic | 0.60 |
| `weapon.reload.complete` | 0.55 | 3 → 25 m | Logarithmic | 0.62 |
| `enemy.attack` | 1.00 | 3 → 45 m | Logarithmic | 0.85 |
| `enemy.footstep` | 1.00 | 2 → 28 m | Logarithmic | 0.50 |
| `enemy.hurt` | 1.00 | 3 → 40 m | Logarithmic | 0.80 |
| `enemy.death` | 1.00 | 4 → 55 m | Logarithmic | 0.90 |
| `player.hurt` | 0.25 | 2 → 12 m | Linear | 0.80 |
| `player.death` | 0.30 | 2 → 15 m | Linear | 0.90 |
| `pickup.ammo` | 0.90 | 3 → 30 m | Logarithmic | 0.80 |
| `portal.unlock` | 1.00 | 6 → 70 m | Logarithmic | 0.85 |
| `ambience.day` / `.night` | 0.00 | 1 → 500 m | Linear | 0.55 |

* Own-weapon cues are placed **at the muzzle**, not on the listener, so the shot has a direction.
* `dopplerLevel = 0` on every voice: a world-anchored shot must not bend in pitch as the player moves.
* Footsteps are distance-driven (2.4 m stride, ≥ 0.4 m/s), so a blocked or standing enemy is silent and a chasing one steps faster.
* Ambience beds are the only looping sources and are always flat (2D) — they are the room, not an object.
* Crossfade: night 1.0 until 05:00, 1.0→0.0 over 05:00–07:30, day until 17:00, 0.0→1.0 over 17:00–20:00, night after 20:00. Unscaled-time smoothing, so the accelerated clock changes *which* bed is audible, never how fast the fade sounds.
* Exactly one `AudioListener`, unchanged, on `CameraRoot/MainCamera`.

---

## 4. Volume / mix balancing

Group gains live on `GameAudioLibrary.asset` and are applied per playback (`cue.Volume × groupGain × masterGain`), so there is no mixer dependency and no per-source tweaking:

| Group | Gain |
|---|---|
| Master | 0.85 |
| Weapons | 0.80 |
| Enemies | 0.75 |
| Player feedback | 0.85 |
| Interactions | 0.70 |
| Ambience | 0.45 |

To rebalance: open `Assets/Game/Config/GameAudioLibrary.asset`, change a group gain or a single cue's Volume / pitch range / distances. Nothing to recompile, no prefab edits. Measured results: shot 0.612, pickup 0.476, ambience bed 0.210 at full weight — combat sits clearly above the beds.
`player.hurt` additionally scales 0.55→1.0 with damage taken (measured 0.77 at 12 damage), so a heavy hit reads louder without ever exceeding its authored ceiling.

---

## 5. Evidence

| File | Contents |
|---|---|
| `.Aura/Automation/Audio/InstallReport.txt` | Library created (13 cues, 13 playable), all 4 prefabs wired, 1 AudioListener. |
| `.Aura/Automation/Audio/AudioRunReport_Level01_CursedForest.txt` | 105 checks — ALL CHECKS PASSED. |
| `.Aura/Automation/Audio/AudioRunReport_Level02_CorruptedRuins.txt` | 105 checks — ALL CHECKS PASSED. |
| `Audio_WeaponFeedback.png`, `Audio_Death.png`, `Audio_AfterRetry.png` | Play-Mode captures. |

What the harness proved (Level01 and Level02):

1. **Wiring** — one enabled `AudioListener` on `MainCamera`; one director on `AudioRig` with 12 voices; library with 13 playable cues; all five components present; muzzle resolved.
2. **Format** — all 13 ids resolve; every effect mono, every bed stereo and looping; 44.1 kHz; ordered pitch ranges; no flat effect and no wide bed.
3. **Weapon** — `TryFire` → `weapon.shot` at the muzzle, mono, spatial, doppler 0, 60 m range, audible volume; one shot cue per round; magazine 30→29 (gameplay untouched). `TryReload` → `weapon.reload.start`, then `weapon.reload.complete` when the weapon's own 1.15 s timer finishes (30/30).
4. **Enemies** — every spawned enemy carries `EnemyAudio`; a swing plays `enemy.attack` at that enemy; damage plays `enemy.hurt`; the killing blow plays `enemy.death` and does **not** also fire a hurt cue; 16–23 footsteps across 3 enemies with the accumulator always inside one stride.
5. **Pickup** — a real trigger collection plays `pickup.ammo`, exactly once, in the Interactions group.
6. **Portal** — `PortalAudio` bound itself with no scene reference; unlocking plays `portal.unlock` at the portal exactly once, and a repeat unlock request makes no second sound. Level02 has no portal, which the harness reports as not applicable.
7. **Ambience** — both beds running and looping; the target follows `LocalTimeOfDay`; the audible crossfade converges; the louder bed matches the clock; the curve checked at 00:00, 04:00, 06:15, 07:30, 17:00, 18:30, 20:00.
8. **Player** — damage plays `player.hurt` scaled by damage; death plays `player.death` under the HUD death overlay; ambience keeps running.
9. **Retry** — after `RetryCurrentLevel`: exactly one director, exactly one enabled listener, rig rebuilt, beds restarted, weapon 30/90, clean cue history, zero rejected playback.

---

## 6. Nothing gameplay-side changed

* No gameplay script edited: `HitscanWeapon`, `EnemyController`, `EnemyHealth`, `PlayerHealth`, `AmmoPickup`, `AmmoPickupSpawner`, `WaveManager`, `GameHud`, `LevelPortal`, `SceneTransitionService`, `DayNightCycle`, `GameSession` are byte-for-byte untouched.
* No scene file, lighting, fog or time-of-day value edited — all placement was done on prefabs, and the portal/day-night objects are found at runtime.
* Verified live after install: `damage 25`, `fireInterval .25`, `range 80`, magazine 30 / reserve 90 / max 120, player health 100/100, pickups still the only writer of reserve ammo, HUD still read-only.
* Audio is pure listen: nothing calls `TryFire`, `TryReload`, `TakeDamage`, `Unlock` or `RetryCurrentLevel`. The only reflection in the feature is in the *editor harness*, which raises `EnemyController.Attacked` to make an enemy swing on demand.

---

## 7. Notes for future work

* The synthesised clips are functional placeholders designed to be replaced. Drop `.wav` files into the matching cue's `clips` array in `GameAudioLibrary.asset`; the cue keeps its mix, pitch range and spatial settings.
* `ProceduralAudioFactory` caches clips statically for the editor session; a real clip swap needs no cache invalidation because authored clips bypass the factory entirely.
* If a third scene is ever authored, it inherits everything from the `Player` prefab and the library; nothing per-scene needs wiring.
