# Phase 7 — Audio Prototype: MainSoundtrack + Gun_shot

Scope: the only two audio assets in the project were integrated as a soundtrack bed and a weapon
report. No enemy, portal, UI or ambience audio was authored or tuned. Gameplay is untouched.

Evidence: `.Aura/Automation/Phase7AudioPrototypeValidation.txt` (Play Mode run, Unity 6000.6.3f1,
`RESULT: completed all steps` / `ALL CHECKS PASSED`).

---

## 1. The clips

| Role | Exact path | Length | Channels | Rate |
|---|---|---|---|---|
| Music bed | `Assets/Game/Audio/Music/MainSoundtrack/MainSoundtrack.mp3` | 412.81 s | 2 | 44100 Hz |
| Weapon | `Assets/Game/Audio/Weapons/EnergyRifle/Gun_shot.mp3` | 8.52 s | 2 | 48000 Hz |

Neither `.mp3` file was modified or rewritten, and no new audio file was added to disk.

## 2. Compile / runtime result

- Compile: clean (`check_compile_errors` → "No compile errors").
- Runtime: the whole Play Mode run passed — 9 steps, Level01 → Level02 → death/retry, 0 failures.

## 3. Import settings (applied and read back)

| Setting | `Gun_shot.mp3` | `MainSoundtrack.mp3` |
|---|---|---|
| Load Type | `DecompressOnLoad` | `Streaming` |
| Compression | `ADPCM` | `Vorbis`, quality 0.7 |
| Preload Audio Data | on | off |
| Load In Background | off | on |
| Force To Mono | off | off |

`Gun_shot` must stay `DecompressOnLoad`: the single-report extraction calls `AudioClip.GetData`,
which does not work on a `Streaming` clip. Readback confirmed:
`GUN load=DecompressOnLoad fmt=ADPCM preload=True bg=False || MUSIC load=Streaming fmt=Vorbis q=0,7 preload=False bg=True`.

## 4. Judgement call — `Gun_shot.mp3` is a burst recording

**This is the one decision worth your review.** `Gun_shot.mp3` is not one gunshot: it is 8.52 s of
eight separate reports with digital silence (−120 dBFS) between them, at roughly
**0.137, 1.37, 2.20, 3.40, 4.30, 5.50, 6.40 and 7.70 s**. Playing it whole, once per round, would
have dumped an eight-shot burst over a 0.25 s fire cadence.

So `SingleShotClip` cuts **one** report out of it, in memory, and every shot reuses that slice:
onset at > 0.01 amplitude, end at the first ≥ 40 ms run below 0.003 (a 5 ms fade is applied), hard
cap 2 s. Measured result: **0.92 s** slice named `Gun_shot_SingleReport`, stereo, source untouched.

**To revert to the whole clip it is a one-line change:** delete the `SingleShotClip.Resolve` branch in
`WeaponAudio.PlayShot()` and let it fall through to `director.PlayCue(GameAudioLibrary.WeaponShot, ...)`,
which already plays the full authored clip.

## 5. Scripts added

| Script | Path | Role |
|---|---|---|
| `MusicAudio` | `Assets/Game/Scripts/Audio/MusicAudio.cs` | Persistent, single-owner looping soundtrack bed |
| `SingleShotClip` | `Assets/Game/Scripts/Audio/SingleShotClip.cs` | Cuts one report out of the burst, in memory |

## 6. Scripts modified

| Script | Change |
|---|---|
| `GameAudioDirector.cs` | Added `PlayCue(AudioCue, AudioGroup, Vector3, float, AudioClip clipOverride)`. When an override is supplied `ResolveClips` is skipped. The existing `PlayCue` overload delegates to it, so every pre-existing caller is unchanged. |
| `WeaponAudio.cs` | `HandleShotFired` → `PlayShot()` now prefers the single-report slice, falling back to the plain cue path when the cue has no authored clip. Added `SingleShotLength` / `SingleShotSourceName` diagnostics. |

Untouched: `HitscanWeapon`, `PlayerHealth`, `FpsInput`, `DayNightCycle`, `GameSession`,
`SceneTransitionService`, `WaveManager`, enemies, portals, UI.

## 7. Assets modified

| Asset | Change |
|---|---|
| `Assets/Game/Config/GameAudioLibrary.asset` | `weapon.shot` → `clips = [Gun_shot]`, `volume = 0.80`, `spatialBlend = 0`, `loop = false`. Patched through `SerializedObject`, not by editing YAML. **No music cue was added** — the cue count stays at 13, so the Phase-6 harness's `CueCount == 13` check remains valid, and `MusicAudio` owns its clip directly. |
| `Assets/Game/Prefabs/Player/Player.prefab` | New child `AudioRig/Music` carrying `MusicAudio` with `soundtrack = MainSoundtrack.mp3`, `volume = 0.35`. |

Both levels instantiate this one prefab (guid `58ef0a7950ba4984b86e454900fa6b5a`), so **no scene file
was edited** for audio.

## 8. AudioSources created / reused

| Source | Owner | Created how |
|---|---|---|
| `MusicSource` | persistent root created by `MusicAudio.Start()` | **New**, 1 total. Built in code with `loop = true`, `playOnAwake = false`, `spatialBlend = 0`, `dopplerLevel = 0`, `spatialize = false`, `pitch = 1`, `priority = 0`, `bypassEffects/ListenerEffects/ReverbZones = true`. |
| 12-voice pool | `GameAudioDirector` on `LevelRoot/Player/AudioRig` (per scene) | **Reused**, pre-existing. The shot borrows one pooled voice per round; nothing was added. |

Across Level01 → Level02 → death/retry the music stays on **one** `AudioSource` (instance id
`1099511699870` in the passing run), and exactly one `AudioListener`, one `GameAudioDirector` and one
`MusicAudio` exist at every checkpoint.

## 9. Volume values

| Signal | Value | Composition |
|---|---|---|
| Music bed | **0.35** | Authored directly; deliberately bypasses the library's group/master trim |
| Weapon report | **0.544** | cue `0.80` × `weaponGain 0.80` × `masterGain 0.85` |

The gun therefore sits **+3.8 dB** above the bed. Master/group gains are unchanged.

## 10. Music persistence behaviour

`MusicAudio` sits on `AudioRig/Music`, so each level spawns a copy. The first one to run claims
`Instance`, reparents itself to the scene root, calls `DontDestroyOnLoad`, then builds `MusicSource`
and plays. Every later copy sees an existing `Instance`, increments `RejectedCount` and destroys
**only its own small `Music` child** — before touching an `AudioSource`. The `AudioRig` and its
director/weapon/feedback/ambience/portal audio are never destroyed, and the bed continues from its
current playback position instead of restarting.

Statics reset via `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`, so a fresh editor session
starts clean. `MusicAudio` reads no clock, writes no `Time.timeScale`, and adds no second persistent
root beside `GameSession`.

## 11. Weapon playback behaviour

`HitscanWeapon.ShotFired` → `WeaponAudio.HandleShotFired` → `PlayShot()` → resolves the `weapon.shot`
cue, gets the cached single-report slice, and calls
`director.PlayCue(cue, AudioGroup.Weapons, muzzlePosition, 1f, singleReport)`.

Audio is strictly feedback: it never calls `TryFire`, never reloads, never reads or writes ammunition
and never gates the cadence. One round fired = exactly one playback, always.

## 12. Level01 result — PASS

- One audio listener on `MainCamera`; one director; one music owner (accepted 1 / rejected 0).
- Bed playing `MainSoundtrack`, looping, 2D, pitch 1, no doppler, `volume` 0.350, clip length 412.81 s.
- `weapon.shot`: authored `Gun_shot`, volume 0.80, 2D, non-looping.
- Bed advanced 10.77 → 12.78 s over 2 s on the same source id (no restart).
- One round → exactly one `weapon.shot` playback, `Gun_shot_SingleReport`, 0.92 s slice, stereo,
  effective 0.544 vs bed 0.350; magazine 30 → 29; damage 25; interval 0.25; `timeScale` 1.
- Rapid fire: 5 rounds → 5 playbacks, gaps 0.258–0.285 s (never below the 0.25 s interval), up to 7
  voices overlapping.
- Acceleration (T path): clock 608.31 → 676.89 min in 2.02 s (**8× the 8.57 min unaccelerated rate**),
  while the soundtrack advanced 2.01 s for 2.02 s of real time, pitch unchanged, `Time.timeScale` 1, and
  a shot during acceleration still played exactly one report.
- Damage 25 / interval 0.25 / `timeScale` 1 unchanged throughout.

## 13. Level01 → Level02 result (portal) — PASS

- One listener, one director, one `MusicAudio`; accepted 1 / rejected **1** (Level02's copy rejected
  itself instead of starting a second bed).
- Same `AudioSource` (`1099511699870` → `1099511699870`); position 16.36 → 17.83 s, i.e. it continued
  rather than restarting; volume still 0.350; still 2D at pitch 1.
- Weapon reset with the level (30 / 90); `Gun_shot` still exactly one playback per round, same
  single-report slice; damage 25 / interval 0.25; `timeScale` 1.

## 14. Retry result (death → reload) — PASS

- One listener, one `MusicAudio`; accepted 1 / rejected **2**.
- Same `AudioSource`, position 17.86 → 19.37 s (continued, not restarted).
- Weapon reset 30 / 90; weapon audio still exactly one playback per round; damage 25 / interval 0.25;
  `timeScale` 1.
- `GameSession` still owns the clock and the level (`Level02_CorruptedRuins`, 1983.47 min) — the clock
  never went backwards across portal + retry.

## 15. Notes for future work

- `Assets/Game/Editor/AudioValidationTools.cs` (Phase 6) still contains assertions that this design
  deliberately supersedes for `weapon.shot`: `LastClipChannels == 1`, `LastVoiceWasSpatial && blend > .5`,
  the mono-effect channel count, `clips[0].frequency == 44100`, "every effect cue is spatially blended",
  and `variants > RequiredCueIds.Length`. It was left untouched to avoid scope creep; its Phase-6
  checks (damage 25, interval 0.25, ammo 30/90, single listener) remain valid and passing.
- If a second music cue is ever needed, `MusicAudio.Configure(AudioClip, float)` is the authoring entry
  point; no library cue is required.

---

# Follow-up — obsolete Level01 forest bed removed

Play Mode evidence: `.Aura/Automation/Phase7OldForestAudioValidate.txt` (`RESULT: completed all steps` /
`ALL CHECKS PASSED`).

## 16. The source that produced the old forest sound

| | |
|---|---|
| Object | `LevelRoot/Player/AudioRig/AmbienceDay` |
| Created by | `AmbienceAudio` (component on the shared `Player.prefab` `AudioRig`), via `GameAudioDirector.CreateDedicatedVoice("AmbienceDay", …)` |
| AudioClip | `synth.ambienceday.v0` — procedural, generated by the `ambience.day` cue's synth fallback |
| Loop | **true** |
| Volume | **0.210** (cue volume × `ambienceGain` 0.45) |
| Spatial blend | 0 (2D — mixed straight over the music) |
| Starts automatically | **yes** — `AmbienceAudio.Start()` → `ResolveAndBuild()` → `daySource.Play()`; `playOnAwake` itself is false |
| Persists across scenes | **no** — scene-local, destroyed with the level |

It was one half of a two-bed day/night system. The other half, `LevelRoot/Player/AudioRig/AmbienceNight`
(`synth.ambiencenight.v0`, loop, 2D), was also playing, but at volume **0.000** at the time of day in
question (night factor 0.00), so it was inaudible and is not what you were hearing.

So Level01 was playing **two** continuous beds at once: `AmbienceDay` at 0.210 and `MusicSource` at 0.350.

**Ruled out** (inspected and left untouched):

- `PortalAudio` — plays one cue on portal unlock only, no continuous source.
- The 12 pooled `GameAudioDirector` voices — silent until a cue plays; no clip on a fresh boot.
- `MusicSource` — this is the wanted `MainSoundtrack` bed.
- The scene itself contains **no** serialized `AudioSource` outside the voice pool, so there was no legacy
  scene-level ambience object to find: the forest bed only ever existed at runtime.

## 17. The change

Exactly one serialized property was changed, on the **Level01 scene instance only**:

```
Assets/Scenes/Level01_CursedForest.unity  →  LevelRoot/Player/AudioRig
  AmbienceAudio.enabled : true  →  false      (a prefab override on the instance)
```

The scene was saved. Because the component now starts disabled, `Start()` never runs, so neither ambience
voice is ever created — the bed is absent, not merely muted.

Deliberately **not** changed: the `Player.prefab` (its `AmbienceAudio` is still `enabled`), the Level02
scene instance, `AmbienceAudio.cs`, `GameAudioDirector.cs`, `GameAudioLibrary.asset`, both `.mp3` files,
and every gameplay script. Nothing was deleted, so this is reversible by re-ticking the component.

`AudioSystemSetup` (the editor installer) operates on the **prefab**, so re-running it will not undo the
Level01 scene override.

## 18. Level01 audio sources — before / after

Runtime enumeration, `Level01_CursedForest`:

| Source | Before | After |
|---|---|---|
| `MusicSource` — `MainSoundtrack`, loop, 0.350, 2D, `DontDestroyOnLoad` | playing | **playing (unchanged)** |
| `LevelRoot/Player/AudioRig/AmbienceDay` — `synth.ambienceday.v0`, loop, 0.210, 2D | **playing** | **gone (0 sources exist)** |
| `LevelRoot/Player/AudioRig/AmbienceNight` — `synth.ambiencenight.v0`, loop, 0.000, 2D | playing (silent) | **gone** |
| 12 pooled voice sources — 2D/3D, silent until a cue plays | idle | idle (unchanged) |
| 12 empty legacy `Voice00…11` sources (`<none>`, 0.000) | idle, silent | idle, silent (unchanged) |
| Continuous audible beds | **2** | **1** (`MusicSource`) |
| `AmbienceAudio` component | `enabled = true`, `Ready = true`, both beds playing | `enabled = false`, `Ready = false`, no beds |
| `AudioListener` / `GameAudioDirector` / `MusicAudio` owners | 1 / 1 / 1 | **1 / 1 / 1** |

After the change the game's own report reads: `ambience sources = 0`, and the only continuous bed sounding
is `MusicSource clip=MainSoundtrack vol=0.350 blend=0.00` — total 25 `AudioSource` components, **1 playing**.

## 19. Validation result — PASS

**Level01 (fresh boot)** — no ambience `AudioSource` exists; the `AmbienceAudio` component is disabled;
`MainSoundtrack` playing, looping, 2D, pitch 1, volume 0.350; exactly one continuous bed sounding and it is
`MainSoundtrack`; `AudioListener` 1, `GameAudioDirector` 1, `MusicAudio` owner 1; bed advanced 5.93 → 7.96 s
on the same source; one round → exactly one `Gun_shot_SingleReport` (0.92 s, 2D); damage 25, interval 0.25,
`timeScale` 1.

**Level01 retry** — the old forest sound **did not come back** (0 ambience sources after the reload, the
reloaded `AmbienceAudio` is still disabled); the music source was **not** replaced (same id) and resumed
8.02 → 9.51 s instead of restarting; `rejected` 0 → 1, `accepted` still 1; weapon reset 30/90 and the
single-report shot still works.

**Level01 → Level02 (portal)** — one listener / director / music owner; `rejected` 1 → 2; the same
`AudioSource` continued 9.54 → 11.07 s; Level02's own `AmbienceAudio` is **still enabled and still builds
its beds**, i.e. Level02 audio was left exactly as it was; weapon reset 30/90, `Gun_shot_SingleReport`
still one playback per round.

**Level02 retry** — same source continued 11.09 → 12.59 s, `rejected` 2 → 3, `accepted` still 1; weapon
reset and weapon audio still works; damage 25 / interval 0.25 / `timeScale` 1; `GameSession` still owns the
clock and the level.

Compile: clean before and after (`check_compile_errors` → "No compile errors"). No runtime errors or warnings
were logged during the run.

## 20. Two observations (left alone on purpose)

- Each runtime `Voice00…11` name exists **twice**: `GameAudioDirector.EnsurePool()` creates its own 12
  `VoiceNN` objects under `AudioRig` without removing the 12 serialized ones from the prefab. The serialized
  copies have no clip, volume 0 and `spatialBlend = 1`, and are never touched by the pool, so they are silent
  dead weight — not a source of sound or duplication. Left untouched because it is outside this task.
- The Phase-6 editor harness `AudioValidationTools` still exercises the ambience system in Level01 (it finds
  `AmbienceAudio` and expects its beds to be running). It will now report those ambience checks as failed in
  Level01, since the component is intentionally disabled there. The ambience code, cue and Level02 usage all
  remain intact if you later want ambience back in Level01.

---

# PLAYER HURT REPLACEMENT

A real imported hurt sample replaced the procedural player-damage sound. Stacking was explicitly avoided: no
component, no cue and no `AudioSource` was added. The existing authoritative damage hook now resolves to the
new clip.

## 21. The new clip

| | |
|---|---|
| File name | `Hurt.mp3` |
| Exact asset path | `Assets/Game/Audio/Player/Hurt/Hurt.mp3` |
| GUID | `5378bfed140661a4e863e0828d05170e` |
| Duration | 0.888 s (21312 samples) |
| Channels | 2 (stereo) |
| Sample rate | 24000 Hz |
| Import | `DecompressOnLoad`, `Vorbis` quality 1, Load In Background off, Force To Mono off |
| Measured level | peak 0.5911 FS (−4.6 dBFS), RMS 0.0626 |

Not renamed, not duplicated, not re-encoded; the `.mp3` on disk is exactly as imported.

## 22. What the player-damage audio was before this pass

| Question | Answer |
|---|---|
| **A. Did damage have sound?** | Yes. |
| **B. What produced it?** | One component: `PlayerFeedbackAudio` on `LevelRoot/Player/AudioRig`. It subscribes to `PlayerHealth.HealthChanged` / `Died` and calls `GameAudioDirector.PlayCue("player.hurt", AudioGroup.PlayerFeedback, …)`. |
| **C. Which clip / cue?** | Cue `player.hurt` in `Assets/Game/Config/GameAudioLibrary.asset`. It had **no authored clip at all** (`clips: []`). |
| **D. Real or procedural?** | Procedural. `synth = AudioSynth.PlayerHurt`, `synthVariants = 2` → `ProceduralAudioFactory.PlayerHurt()` built two **mono 44.1 kHz, 0.32 s** fallbacks at runtime (`ProceduralAudioFactory.cs:85`). |
| **E. Exact trigger point** | `EnemyController.Strike()` → `PlayerHealth.TakeDamage(10)` → health changes → `HealthChanged(90, 100)` → `PlayerFeedbackAudio.HandleHealthChanged`: plays only if `current < previous`, `lost ≥ 0.5` and `current > 0`. |
| **F. Could it double up?** | No. `PlayerFeedbackAudio` is the only subscriber that plays audio, and `PlayerHealth.TakeDamage` has exactly one call site in the whole codebase (`EnemyController.cs:404`). |

Pre-change cue values: `clips []`, `synth PlayerHurt`, `synthVariants 2`, `volume 0.80`, `pitch 0.95–1.05`,
`near/far 2/12`, `rolloff Linear`, **`spatialBlend 0.25`**, `loop off`.

That combination is also why it sounded like an old sound sitting *in the world* rather than feedback: the
fallback was a synthesised mono blip blended 25 % into 3D, and the per-hit taper played a standard 10-damage
hit at `0.80 × 0.7225 × 0.73 = 0.42` effective — very quiet under the 0.35 soundtrack.

**Duplicate-path audit (explicit).** Subscribers to `PlayerHealth`: `PlayerFeedbackAudio` (audio),
`DamageVignette` (UI only), `GameHud` (UI only), `FpsInput` (`Died` only). `EnemyAudio` subscribes to
`EnemyHealth`/`EnemyController` only — its `enemy.hurt` cue is the enemy's own body, never the player's.
No component other than `PlayerFeedbackAudio` touches `GameAudioDirector` on a player damage event.

## 23. The replacement (exact changes)

**`Assets/Game/Config/GameAudioLibrary.asset` — cue `player.hurt`, patched through `SerializedObject`:**

| Property | Before | After |
|---|---|---|
| `clips` | empty | **`[Hurt]`** |
| `synth` | `AudioSynth.PlayerHurt` | **`None`** (fallback unreachable for this cue only) |
| `synthVariants` | 2 | 1 |
| `volume` | 0.80 | **1.00** (cue ceiling) |
| `spatialBlend` | 0.25 | **0** (fully 2D / player-local) |
| `minDistance` / `maxDistance` | 2 / 12 | 1 / 12 (irrelevant at blend 0) |
| `loop` | false | false (unchanged) |
| `pitchRange` | 0.95–1.05 | 0.95–1.05 (unchanged: keeps the existing per-hit variation) |

`CueCount` stays **13**, so the Phase-6 count check remains valid. No cue was added or removed.

**`Assets/Game/Scripts/Audio/PlayerFeedbackAudio.cs` — one constant:**

```
LastVolumeScale = Mathf.Lerp(.55f, 1f, Mathf.Clamp01(lost / 25f));   // was
LastVolumeScale = Mathf.Lerp(.55f, 1f, Mathf.Clamp01(lost / 10f));   // now
```

With the cue at its ceiling and `GainFor(PlayerFeedback) = 0.85 × 0.85 = 0.7225`, the old knee (25) played a
standard 10-damage hit at 73 % of the cue. The knee now sits on one standard enemy hit, so every real hit
plays the authored sample at full cue volume and only lighter chip damage is trimmed. This tunes hurt
*loudness only*; it touches no gameplay value and no other cue (`player.death` always uses `1f`).

Nothing else changed: no new script, no new component, no second event subscription, no new cue, no new
`AudioSource`, no scene edit, no `.mp3` rewrite.

## 24. Resulting trigger chain

```
EnemyController.Strike()
  → PlayerHealth.TakeDamage(config.Damage = 10)          // the only call site
  → health 100 → 90, IsDead false                       // accepted damage
  → HealthChanged(90, 100)
  → PlayerFeedbackAudio.HandleHealthChanged             // lost 10 ≥ 0.5, current > 0
  → GameAudioDirector.PlayCue("player.hurt", PlayerFeedback, owner position, 1.0)
  → AudioCue.ResolveClips → the authored clip  [synth == None, factory never consulted]
  → one pooled voice: clip Hurt, spatialBlend 0, loop false, volume 0.7225, doppler 0
  → exactly one playback
```

Lethal hit `10 → 0`: `HealthChanged` still fires with `current == 0`, but the hurt cue returns at that point
so the death cue owns the moment; `Died` → `player.death` plays once (pre-existing cue, untouched — no death
sound was authored in this pass). §9 permits the hurt to be skipped there, and this keeps the death moment
from doubling.

Rejected damage never reaches the cue: `PlayerHealth.TakeDamage` returns immediately on `IsDead`, so no
event, no cue, no voice.

## 25. Volume and placement

| | |
|---|---|
| Cue volume | 1.00 (authored ceiling) |
| Group gain `PlayerFeedback` | 0.85 |
| Master gain | 0.85 |
| Per-hit scale (10 damage) | 1.00 |
| **Effective volume** | **0.7225** |
| Spatial Blend | **0** — flat 2D, perceived by the player, not positioned at the enemy |
| Loop | false |
| Playbacks per accepted hit | exactly 1 |
| Peak output | `0.7225 × 0.5911 ≈ 0.427` FS — clean headroom, no clipping |
| Level vs soundtrack | **+6.3 dB** above `MainSoundtrack` (0.350) |

The clip itself is quiet (peak −4.6 dBFS), which is why 0.7225 is used rather than something lower in the
requested band. The cue is already at its 1.0 ceiling, so if you ever want it louder the one knob left is the
library's `playerGain` (which also lifts `player.death`).

## 26. Play Mode validation (Unity 6000.6.3f1)

Method note: to make the count deterministic the enemies' AI update was disabled **at runtime** and one real
`EnemyController.Strike()` — the AI's own melee attack method, which applies `config.Damage` — was invoked per
measured step; the enemy's `EnemyAudio` was disabled for the measurement so its `enemy.attack` cue could not
overwrite the director's `Last*` diagnostics. Nothing was written to an asset; stopping Play Mode reverts it.

**Before the first instrumented hit** — playing sources: `MusicSource` only (`MainSoundtrack`, 0.350, loop,
blend 0). No player-hurt source exists (the cue is a one-shot: nothing sounds until a hit is accepted).
`PlayerFeedbackAudio` enabled, `health` bound, hurt counter 0 for the session.

| Step | HP | `player.hurt` playbacks | Voice |
|---|---|---|---|
| One enemy melee hit | **100 → 90** | **+1 (exactly)** | `Voice07` clip=`Hurt` vol=0.7225 blend=0 loop=False |
| Second melee hit | **90 → 80** | **+1 (exactly)** | `Voice08` clip=`Hurt` vol=0.7225 blend=0 loop=False |
| One melee hit (repeat) | 80 → 70 | +1 | same shape |
| One melee hit (repeat) | 70 → 60 | +1 | same shape |
| One melee hit (repeat) | 60 → 50 | +1 | `Voice06` clip=`Hurt` vol=0.7225 blend=0 |
| `Heal(100)` (not damage) | 50 → 100 | **+0** | — |

Director diagnostics on the `100 → 90` hit: `lastCue = player.hurt`, `lastClip = Hurt`, `clipChannels = 2`,
`clipLength = 0.888`, `blend = 0`, `volume = 0.7225`, `group = PlayerFeedback`,
`playedBy = PlayerFeedbackAudio`. Eight accepted damage events across the run → eight playbacks.

**Old sound / synth fallback: 0 playbacks.** The cue resolves to exactly one clip, `Hurt`
(`synth = None`, `clipCount = 1`), and no `synth.playerhurt*` voice was playing or ever created during the run.

**No attack → no hurt.** The cue only has one publisher (`TakeDamage`) and one subscriber
(`PlayerFeedbackAudio`); entering range, wind-up, animation, a swing at a corpse or a collision cannot cue it.
`Heal` produced +0.

**Lethal hit / post-death.** The hit that took the player `10 → 0` produced +0 hurt and +1 `player.death`
(the pre-existing death cue). On the corpse, `2 × PlayerHealth.TakeDamage(10)` plus `2 × EnemyController.Strike()`
produced `hurt Δ0`, `death Δ0`, HP stayed 0, `PlayerFeedbackAudio.HurtSoundCount` unchanged. **No hurt audio
for rejected damage.**

**Retry.** `PlayerHealth.RetryCurrentLevel()` reloaded `Level01_CursedForest`; the fresh `PlayerFeedbackAudio`
was enabled with `health` bound and its counters at 0, and the very next enemy hits each produced exactly one
`Hurt` playback — no stale `AudioSource` state, no duplicate subscription, no old synth sample back.

**Existing audio preserved.** `MainSoundtrack` kept playing across the retry on the same persistent source
(132.93 → 147.99 s), 2D, loop, 0.350; `weapon.shot` still resolves to `Gun_shot` at volume 0.80, blend 0;
`enabledAmbienceComponents = 0` and `playingAmbienceVoices = 0` in Level01 (the Phase-7 removal held);
`AudioListener` 1 (active), `GameAudioDirector` 1, `MusicAudio` owner 1, `PlayerFeedbackAudio` 1; library
`CueCount = 13`.

**Gameplay unchanged.** `EnemyConfig_BasicEnemy` damage **10**, cooldown **1 s**, melee range **1.6 m**
(release 2.0); player max health **100**; `Time.timeScale` **1**. `PlayerHealth`, `EnemyController`,
`EnemyConfig`, NavMesh, `WaveManager`, `HitscanWeapon`, movement, `DayNightCycle`, `GameSession`, portal and
retry code were not opened for edit — the only files touched in this pass are the two listed in §23.

**Compile:** clean before and after (`check_compile_errors` → "No compile errors"). No runtime errors or
warnings during the run.

## 27. What was removed / replaced

- **Removed from the player-hurt path:** the procedural fallback `AudioSynth.PlayerHurt`
  (`ProceduralAudioFactory.PlayerHurt`, two mono 44.1 kHz 0.32 s variants). It is now unreachable for this
  cue because the cue's synthesiser is `None` — `ResolveClips` returns the authored clip and never consults
  the factory. The factory itself is untouched and still serves `ambience.day/night`, `player.death`,
  `enemy.*`, `weapon.*`, `pickup.ammo` and `portal.unlock` exactly as before.
- **Removed:** the 0.25 spatial blend that made the player's own feedback partly positional.
- **Replaced:** the clip payload of cue `player.hurt` — from “nothing authored, synthesise it” to the
  imported `Hurt.mp3`.

**Rollback** (one place, no code): on `GameAudioLibrary.asset` set `player.hurt` synthesiser back to
`PlayerHurt`, clear its clip list, set volume 0.80 and blend 0.25, then restore the `lost / 10f` knee to
`lost / 25f`. That is precisely the state this pass replaced.

## 28. Two caveats

- `AudioSystemSetup` (editor installer) still authors `player.hurt` as
  `synth = AudioSynth.PlayerHurt, volume 0.80, blend 0.25, no clip` (`AudioSystemSetup.cs:117`), because
  `AudioCue.Configure` has no clip parameter. **Re-running that installer would revert this replacement.**
  Left untouched to keep this pass to the audio replacement — same standing caveat as `weapon.shot`.
- The Phase-6 harness `AudioValidationTools` checks `flatEffects == 0` (“every effect cue is spatially
  blended”, line 281), so `player.hurt` at blend 0 now trips that one check, alongside the `weapon.shot`
  assertions already superseded in Phase 7. Its actual player-damage assertions
  (“taking damage plays `player.hurt`”, “one hurt cue per hit”, lines 627–631) still pass — the cue id did not
  change.

---

# LEVEL02 LEGACY AMBIENCE REMOVAL

Level02's procedural forest bed is gone. Both playable levels now have exactly one continuous background
source: `MainSoundtrack.mp3`. No ambience was added, no cue was deleted, and the synthesiser architecture is
intact.

## 29. The exact source of the unwanted sound

One component, one chain:

```
LevelRoot/Player/AudioRig                       <- Player.prefab instance (AmbienceAudio enabled by default)
  AmbienceAudio.Start()                         <- runs automatically on scene load
    -> ResolveAndBuild()
      -> GameAudioDirector.CreateDedicatedVoice("AmbienceDay",   transform, true)
      -> GameAudioDirector.CreateDedicatedVoice("AmbienceNight", transform, true)
      -> cue ambience.day   -> no authored clip -> ProceduralAudioFactory -> synth.ambienceday.v0
      -> cue ambience.night -> no authored clip -> ProceduralAudioFactory -> synth.ambiencenight.v0
      -> daySource.Play()   and   nightSource.Play()      <- BOTH started looping, in Start()
```

| | |
|---|---|
| Hierarchy path | `LevelRoot/Player/AudioRig` (component `AmbienceAudio`), runtime children `AudioRig/AmbienceDay`, `AudioRig/AmbienceNight` |
| Cues | `ambience.day`, `ambience.night` (`GameAudioLibrary.asset`) |
| Clips | **synthesised, not imported**: `synth.ambienceday.v0`, `synth.ambiencenight.v0` (`ProceduralAudioFactory`, stereo 44.1 kHz, seam-crossfaded loops) |
| Loop | `true` on both dedicated voices |
| Volume | crossfade `NightFactor` x cue volume `0.55` x `GainFor(Ambience)` (`0.45 x 0.85 = 0.3825`) = **0.210** for the day bed at Level02's 09:00 handoff |
| Spatial Blend | `0` (2D) |
| Starts automatically | **yes** - `AmbienceAudio.Start()` calls `Play()` on both |
| Persistence | scene-local (destroyed on unload), rebuilt on every Level02 load/retry |
| Audible | **yes** - the day bed, i.e. the forest wind / leaves / whistle heard in Level02 |

Both beds always run; only one is audible at a time because the other is faded to 0. That is why the sound
was one continuous forest-style bed and not two.

## 30. Full Level02 audit - every continuous-sound candidate

| Hierarchy path | Component | Clip / cue | Imported or synth | Loop | Vol | Blend | Auto-start | Persistence | Audible before |
|---|---|---|---|---|---|---|---|---|---|
| `LevelRoot/Player/AudioRig` | `AmbienceAudio` | `ambience.day` / `ambience.night` | **synth** | yes (both) | 0.210 / 0.000 | 0 | **yes** (`Start`) | scene-local | **YES - the unwanted bed** |
| `LevelRoot/Player/AudioRig/AmbienceDay` (runtime) | `AudioSource` | `synth.ambienceday.v0` | synth | yes | 0.210 | 0 | created + played by `AmbienceAudio` | scene-local | yes |
| `LevelRoot/Player/AudioRig/AmbienceNight` (runtime) | `AudioSource` | `synth.ambiencenight.v0` | synth | yes | 0.000 | 0 | created + played by `AmbienceAudio` | scene-local | no (faded to 0) |
| `AudioRig/Music/MusicSource` (runtime) | `MusicAudio` | `MainSoundtrack.mp3` | **imported** | yes | 0.350 | 0 | yes (`MusicAudio.Awake`) | **`DontDestroyOnLoad`** | yes - the intended bed |
| `LevelRoot/Player/AudioRig` | `GameAudioDirector` | 12 pooled voices, cue-driven | mixed | no | 0 | 1 | no, only on `PlayCue` | scene-local | no |
| `LevelRoot/Player/AudioRig/Voice00...Voice11` | `AudioSource` x12 (serialized) | `null` | - | no | 0.000 | 1 | no (`playOnAwake` false) | scene-local | **no - silent dead weight** |
| `LevelRoot/Player/AudioRig` | `WeaponAudio` | `weapon.shot` etc. | imported | no | cue-driven | 0 | no | scene-local | no |
| `LevelRoot/Player/AudioRig` | `PlayerFeedbackAudio` | `player.hurt`, `player.death` | imported / synth | no | cue-driven | 0 | no | scene-local | no |
| `LevelRoot/Player/AudioRig` | `PortalAudio` | `portal.unlock` | synth | no | cue-driven | 1 | no | scene-local | no |
| scene roots (portal, environment, lights) | - | - | - | - | - | - | - | - | **no `AudioSource` anywhere in the scene** |

Ruled out deliberately rather than muted:

- **No scene-local `AudioSource` exists in `Level02_CorruptedRuins.unity`** other than the 12 empty pool
  voices (`clip = null`, volume 0, `playOnAwake` false). There was no leftover environment object.
- A codebase-wide search for automatic playback (`".Play()"`, `playOnAwake = true`, `PlayScheduled`,
  `PlayDelayed`) returns exactly three call sites: `AmbienceAudio:146/157` (the two beds),
  `MusicAudio:122` (the soundtrack) and `GameAudioDirector:191` (inside `PlayCue`, so cue-driven).
  The ambience beds were therefore the only self-starting environmental audio in Level02.
- `PortalAudio`, `WeaponAudio`, `PlayerFeedbackAudio`, `EnemyAudio` are strictly event-driven and were left
  untouched.

## 31. The change

Exactly one serialized property, on the **Level02 scene instance only**:

```
Assets/Scenes/Level02_CorruptedRuins.unity  ->  LevelRoot/Player/AudioRig
  AmbienceAudio.m_Enabled : (prefab default 1)  ->  0      (prefab-instance override)
```

The scene was saved; the override is in the file (`propertyPath: m_Enabled` / `value: 0`). Because the
component now starts disabled, `Start()` never runs, so neither bed voice is ever created: the ambience is
**absent**, not muted.

Deliberately **not** changed: `Assets/Game/Prefabs/Player/Player.prefab` (`AmbienceAudio` still enabled there,
verified), `AmbienceAudio.cs`, `GameAudioLibrary.asset` (the `ambience.day` / `ambience.night` cues still
exist for any future level that wants weather), `ProceduralAudioFactory`, the `MusicAudio` child, the director's
pool, both `.mp3` files, and every gameplay script. Nothing was deleted, so this is reversible by re-ticking
the component on the Level02 instance.

## 32. Level02 continuous audio - before / after

| Source | Before | After |
|---|---|---|
| `MusicSource` - `MainSoundtrack`, loop, 0.350, 2D, `DontDestroyOnLoad` | playing | **playing (unchanged, same persistent source)** |
| `AudioRig/AmbienceDay` - `synth.ambienceday.v0`, loop, 0.210, 2D | **playing** | **gone (0 sources exist)** |
| `AudioRig/AmbienceNight` - `synth.ambiencenight.v0`, loop, 0.000, 2D | playing (silent) | **gone** |
| 12 serialized `Voice00...Voice11` - `clip = null`, 0.000 | idle | idle (unchanged) |
| 12 pooled voices created by `EnsurePool()` | idle | idle (unchanged) |
| Continuous audible beds | **2** | **1** (`MusicSource`) |
| `AmbienceAudio` component | `enabled = true`, `Ready = true`, both beds built and playing | `enabled = false`, `Ready = false`, no beds built |

Runtime inventory standing still in Level02 with no shots, damage or portal events: the complete `isPlaying`
set is

```
MusicSource  clip=MainSoundtrack  vol=0.350  blend=0  loop=True
```

Nothing else. That is the required end state.

## 33. Play Mode validation - PASS

**Level01 (boot):** `MusicSource` -> `MainSoundtrack`, playing, loop, 2D, 0.350, owner scene
`DontDestroyOnLoad`; `enabledAmbienceComponents = 0`, `AmbienceDaySources = 0`,
`AmbienceNightSources = 0`; the only playing `AudioSource` is `MusicSource`; 1 active `AudioListener`,
1 enabled `GameAudioDirector`.

**Portal transition Level01 -> Level02**
(`SceneTransitionService.GetOrCreate().BeginTransition("Assets/Scenes/Level02_CorruptedRuins.unity", 540, ...)`):
`started = true`, `completed = 1`, `rejected = 0`, handoff 540.0 min. After arrival:

- **Same** `MusicSource`: time **57.941 -> 78.400 s** (it kept counting, it did **not** restart), clip
  `MainSoundtrack`, loop true, 2D, 0.350, owner scene `DontDestroyOnLoad`.
- `MusicAudio` components in the whole run: **1** - the Level02 prefab instance's copy destroyed itself
  (`MusicAudio.RejectedCount` incremented), so there is no duplicate soundtrack.
- `AmbienceAudio` components **1, enabled 0**; `AmbienceDaySources = 0`, `AmbienceNightSources = 0`.
- Only playing source: `MusicSource`. 1 active listener, 1 enabled director.
- No forest whistle, no leaf layer, no procedural day/night bed, no second continuous environmental bed.

**Level02 retry** (`PlayerHealth.RetryCurrentLevel()` after death, the normal existing flow):

- The unwanted ambience did **not** come back: `AmbienceAudio` `enabled = 0`, `AmbienceDaySources = 0`,
  `AmbienceNightSources = 0` after the reload - no new `AmbienceDay`, no new `AmbienceNight`.
- Music continued on the same persistent source, **113.472 -> 127.381 s**, not restarted, still exactly one
  `MusicSource`; the reloaded rig's duplicate `MusicAudio` destroyed itself again.
- Only playing source after retry: `MusicSource`. 1 active listener, 1 enabled director.

**Gun_shot regression (in Level02):** raising the weapon's own shot-audio handler produced `weapon.shot +1`,
`ShotSoundCount +1`, one voice playing `Gun_shot_SingleReport` (the 0.920 s slice of `Gun_shot`), volume
**0.5440**, blend **0**, loop false - unchanged from Phase 7.

**Hurt regression (in Level02, after retry):** `PlayerHealth.TakeDamage(10)` -> HP **70 -> 60**,
`player.hurt +1`, `PlayerFeedbackAudio.HurtSoundCount +1`, one voice `clip = Hurt`, volume **0.7225**,
blend **0**, loop false - the Phase-7 replacement still intact. Enemy hits that landed during the run also
produced exactly one playback each.

**Counts (Level02, across the run):** `AudioListener` **1** active (the second listener sits on
`Phase2Preview_ONLY_NoPlayerController/PreviewCamera`, which is inactive), `GameAudioDirector` **1**,
`MusicAudio` owner **1**, `PlayerFeedbackAudio` **1**, library `CueCount` **13**.

**Compile / runtime:** `check_compile_errors` -> "No compile errors", before and after. No errors in the
console during the run. The only log output was the pre-existing
`[Enemy] No PlayerHealth in the active scene after 25 lookups...` warning emitted by enemies during the
scene unload/retry window, which is unrelated to audio and unchanged by this pass.

## 34. Final intended state - verified on both scenes

| Scene | `AmbienceAudio` instance override | Continuous bed |
|---|---|---|
| `Assets/Scenes/Level01_CursedForest.unity` | `m_Enabled = 0` (in the scene file) | `MainSoundtrack` only |
| `Assets/Scenes/Level02_CorruptedRuins.unity` | `m_Enabled = 0` (in the scene file) | `MainSoundtrack` only |
| `Assets/Game/Prefabs/Player/Player.prefab` | **enabled = true** - deliberately untouched, so the component still exists for any future level | - |

Both overrides were read back from the saved scene files, not from an unsaved editor state.

## 35. Portal transition audio - implementation

The portal used to have exactly one sound: `portal.unlock`. Nothing in the project played anything when a
player was actually accepted through the portal, so there was nothing to replace and nothing to stack. The
unlock fanfare was kept as its own event and one new cue was added for the entry itself.

| Asset | Change |
|---|---|
| `Assets/Game/Audio/Portal/Teleport/Teleport.mp3` | Used as authored, not duplicated and not re-encoded. |
| `Assets/Game/Scripts/Audio/GameAudioLibrary.cs` | Added `public const string PortalTeleport = "portal.teleport";` |
| `Assets/Game/Config/GameAudioLibrary.asset` | 13 -> **14 cues**; `portal.teleport` -> `Teleport`, volume 1, blend 0, loop false, synth `None`, near/far 1/12, Linear. |
| `Assets/Game/Scripts/Audio/PortalAudio.cs` | Plays the unlock cue **or** the teleport cue, chosen from the portal's own latch. |
| `Assets/Game/Scripts/Audio/MusicAudio.cs` | Soundtrack level became `userVolume x transitionGain`, plus the fade engine. |
| `Assets/Game/Scripts/Audio/LevelExitMusicAudio.cs` | **New.** Level01-only trigger for the exit fade. |
| `Assets/Game/Scripts/Audio/GameAudioDirector.cs` | Added `RecordExternalPlayback(...)` so the persistent voice still counts in telemetry. |
| `Assets/Game/Editor/AudioValidationTools.cs` | `RequiredCueIds` extended, so the cue-count assertion now expects 14. |
| `Assets/Scenes/Level01_CursedForest.unity` | `LevelRoot/WaveManager` carries `LevelExitMusicAudio` (`waves` -> itself, `fadeSeconds` 2.5). |

`Assets/Game/Scripts/Portal/LevelPortal.cs` was **not touched**. `HasConsumedEntry`, `Unlock()` and
`AcceptedEntryCount` are read-only inputs to the audio layer, so the waves gate stays the single authority
on whether anyone can walk through.

### 35.1 The clip

`Teleport.mp3` is **2.2465 s**, 2 channels, 44100 Hz, 99072 samples, peak 0.9584, RMS 0.1136, first audible
frame 6572; import `DecompressOnLoad`, Vorbis quality 1, `loadInBackground` false, `forceToMono` false. It is
the only clip under `Assets/Game/Audio/Portal/`. Effective level: `cue.Volume 1.0 x GainFor(Master) 0.85` =
**0.8500**, the same master trim every other cue gets and nothing more - the entry is the loudest moment of
the transition by design, so it is deliberately not pushed down by the interaction-group trim.

### 35.2 Telling the two portal sounds apart

`PortalAudio.HandleStateChanged` reads `portal.HasConsumedEntry` **first**:

- `true` -> latch `teleportAnnounced`, `TeleportSoundCount++`, play the teleport cue, and only then tell the
  soundtrack the next load is the portal's destination.
- `false` -> the existing `portal.unlock` fanfare, exactly as before.

A locked portal, a proximity, an enemy overlap and a duplicate callback therefore cannot produce a teleport
sound, and an accepted entry can never be heard as a second fanfare.

### 35.3 Why the teleport does not use the director's pool

The cue has to outlive Level01. Every one-shot the director owns lives on the player's scene-local
`AudioRig` and dies with the scene, so the entry plays from one voice parented to the persistent soundtrack
owner instead - the same `DontDestroyOnLoad` object that already exists, so no second persistent root and no
second `AudioListener`.

| Property | Value |
|---|---|
| GameObject | `PortalTeleportVoice` |
| Parent | `Music` (the `MusicAudio` owner, scene `DontDestroyOnLoad`) |
| Clip | `Teleport` (2,2465 s) |
| Volume | 0,8500 |
| Spatial blend | 0 (2D) |
| Loop / pitch | false / 1 |
| Priority / doppler / spatialize | 0 / 0 / false |
| Bypass effects / listener effects / reverb zones | true / true / true |
| Mute / playOnAwake | false / false |

Priority 0 matters: it is the voice Unity is least likely to drop while the destination scene streams in.

### 35.4 The soundtrack during the transition

The soundtrack's own level is a multiplier, never a write of the user's setting:

```
source.volume = Clamp01(userVolume * transitionGain)      // userVolume (0.35) is never touched by a fade
levelExitFadeSeconds 2.5 | portalRestoreFadeSeconds 2.5 | portalRestoreGraceSeconds 0.5
Update: dt = Min(unscaledDeltaTime, .1f); t = Clamp01(fadeElapsed / fadeDuration); gain = SmoothStep(from, to, t)
```

`HandleSceneLoaded` treats a load as a portal arrival only when `portalTransitionPending` is set: it snaps the
gain to 0 for the black frame, then fades back over 2,5 s after a 0,5 s grace (`PortalRestoreCount++`). Any
other load (retry, non-portal reload, cold start) goes through `RestoreNormalGain()` instead
(`SceneResetCount++`), which is what keeps a retry from being mistaken for a transition.

`LevelExitMusicAudio` is authored in **Level01 only**, because `WaveManager.OnAllWavesCompleted` also fires in
Level02 and the second level must not fade itself out. It has its own `FadeStarted` guard, so a late or
repeated completion callback cannot restart the fade.

## 36. Portal transition audio - measurement

### 36.1 Level01 exit fade (all waves cleared)

`[Audio] Level exit: all 3 waves cleared in Level01_CursedForest; the soundtrack fades 1,000 -> 0 over 2,5s
(user volume 0,350 untouched, position 275,477s preserved).`

| elapsed s | gain |
|---|---|
| 0,03 | 0,9994 |
| 0,69 | 0,8130 |
| 1,39 | 0,4224 |
| 2,01 | 0,1091 |
| 2,49 | 0,0002 |

Reaches 0 by ~2,65 s, `fading = false`, `effective = 0,35 x gain` the whole way, `LevelExitFadeCount 1`,
`IsPlaying True` - the same source never stopped.

### 36.2 The teleport voice across the scene boundary

A per-frame recorder sampled the voice and the soundtrack gain across a real portal entry
(`.Aura/Automation/teleport_trace.txt`, 337 frames):

| t (ms) | scene | music gain | voice |
|---|---|---|---|
| 38 | Level01 | 1,000 | playing, t = 0,021, vol 0,8500, `DontDestroyOnLoad` |
| 275 | Level01 | 1,000 | playing, t = 0,256 |
| **448** | **Level02** | **0,000** | **playing, t = 0,427** |
| 885 | Level02 | 0,001 | playing, t = 0,853 |
| 2 275 | Level02 | 0,604 | finished, t = 2,247 |
| 3 324 | Level02 | 1,000 | idle, t = 0,000 |
| 5 007 | Level02 | 1,000 | idle |

Three things this pins down:

- **The playback clock is monotonic through the load** (0,256 in Level01 -> 0,427 in Level02). A restart or a
  cut would have shown the clock jump back toward 0.
- **The clip runs to its natural end inside the destination level** (t = 2,247 against a 2,2465 s clip), never
  truncated by the unload.
- **The soundtrack is at 0 while the teleport plays** and returns afterwards (0,000 -> 1,000 between 448 ms and
  3 324 ms, i.e. the 0,5 s grace plus the 2,5 s fade), so the entry sits alone in the black frame and the music
  comes back underneath the new level rather than fighting it.

### 36.3 Measured in the destination level

The persistent voice was then read back **inside Level02**, not from the Level01 instance:

- `PortalTeleportVoice`, scene `DontDestroyOnLoad`, active in hierarchy, parent `Music` (also
  `DontDestroyOnLoad`).
- `clip` `Teleport` (2,2465 s), volume 0,8500, blend 0, loop false, priority 0, doppler 0, spatialize false,
  bypass effects / listener effects / reverb zones true / true / true, mute false.
- `MusicAudio`: gain 1,000, `userVolume` 0,3500, effective 0,3500, `PortalRestoreCount 1`,
  `SceneResetCount 0`, `PortalTransitionPending false`, `IsPlaying true`, exactly **one** `MusicAudio` in
  `DontDestroyOnLoad`.
- Level02's own `PortalAudio` is a fresh instance: `TeleportSoundCount 0` and no local voice - confirming the
  sound is owned by the persistent voice and not by whichever level happens to be loaded.

The editor was also left clean: `Level01_CursedForest` is the open scene with `isDirty False`, and
`LevelExitMusicAudio.cs` (guid `ce3a80422b6b2974aa70927cdd6f3ec7`) appears **once** in the Level01 scene file
and **zero times** in Level02's.

### 36.4 Duplicate / rapid trigger

Five synchronous `ResolveEntry(playerCollider)` calls plus one `OnTriggerStay` in a single frame, all against an
unlocked portal with a living player:

| counter | before | after |
|---|---|---|
| `AcceptedEntryCount` | 0 | **1** |
| `PortalAudio.TeleportSoundCount` | 0 | **1** |
| `PortalAudio.UnlockSoundCount` | 1 | 1 (no second fanfare) |
| `TransitionRefusalCount` | 0 | 0 |
| `HasConsumedEntry` | false | true |
| `EntryTrigger.enabled` | true | false |

One acceptance, one teleport playback, one scene load. `OnTriggerEnter` and `OnTriggerStay` both funnel into
the same `consumedEntry` latch, and the trigger is disabled on acceptance, so the duplicate has no path left.
The console agrees: every acceptance in the log produced exactly one `[Audio] Teleport entry cue ...` line and
no second line for the same entry.

The same test run also produced two useful negatives:

- **Dead player.** With the portal unlocked and the trigger enabled, five `ResolveEntry` calls against a dead
  player gave `AcceptedEntryCount 0`, `TransitionRefusalCount 0`, `TeleportSoundCount 0` - refused before any
  transition or sound was attempted.
- **Locked portal / proximity.** Already covered: entry while locked gave `accepted 0`, `triggerEnabled false`,
  `teleportSounds 0`, `playCount(portal.teleport) 0`; standing next to the portal gave no playback at all.

### 36.5 Retry and cold start

- **Non-portal reload of Level01** with the gain forced to 0: `gain 1`, effective 0,35, `userVolume 0,35`,
  `SceneResetCount 1`, same owner, soundtrack position continuing - a reload is a reset, not a portal arrival.
- **Retry from a dead + muted state** (`PlayerHealth.RetryCurrentLevel`): gain 0 -> 1, effective 0,3500,
  `resets 1`, `accepted 1`, `rejected 1`, position 160,51 preserved.
- **Direct Level02 cold start:** gain 1,000, effective 0,3500, playing, `restores 0`, `resets 0` - a level opened
  directly is neither a portal arrival nor a reset.

### 36.6 Regressions

Unchanged from Phase 7, re-measured after this pass:

- Weapon: `weapon.shot` fires once, clip `Gun_shot_SingleReport`, volume **0,5440**, blend 0, length 0,920.
- Hurt: `player.hurt` fires once, clip `Hurt`, volume **0,7225**, blend 0, HP 100 -> 80 for `TakeDamage(10)`.

### 36.7 Boundaries this pass did not cross

- The user's music volume (0,35) is never written by a fade - only multiplied against.
- One `MusicAudio` owner, one `MusicSource`, one `AudioListener`; the entry voice adds none of them.
- `portal.teleport` is played only from the persistent 2D voice and only when `HasConsumedEntry` is true; it is
  never played from the director's pooled voices, which die with Level01.
- `LevelExitMusicAudio` stays in Level01 only.
- `LevelPortal`, the wave counts (5/6/7 plus the boss), damage values (25 / 0,5440 / enemy 10 / HP 100),
  `Time.timeScale`, the portal lock condition and trigger geometry, the transition fade timings and the NavMesh
  were not modified.

### 36.8 Known limitations

- `AudioSystemSetup.cs` still holds a hard-coded 13-cue array. Re-running it would delete `portal.teleport` and
  would also revert `weapon.shot` and `player.hurt`. The asset must be edited in place, not re-generated.
- The Phase 6 assertions in `AudioValidationTools.cs` still fail on their superseded expectations
  (`weapon.shot` mono/channels/frequency/spatial, `flatEffects == 0`, Level01 ambience). Only the cue-count
  assertion was kept honest (now 14); the rest describe a design that Phase 7 replaced.
- The brief listed 3/4/5 enemies per wave; the live project uses 5/6/7 plus a boss on wave 3 with a 6,0 s
  inter-wave delay. Nothing was changed, and the fade keys off `OnAllWavesCompleted`, so it is count-agnostic.
