# Phase 7 — Enemy readability integration correction (Level02 night)

## Scope actually changed

One property on one asset:

    Assets/Game/Materials/Enemy_GrayboxBody.mat -> _EmissionColor

Verified unchanged: `_BaseColor` (0.200 / 0.110 / 0.110), shader
`Universal Render Pipeline/Lit`, `_EMISSION` keyword still enabled,
`Enemy_GrayboxAccent` (`_BaseColor` 0.450/0.120/0.060, `_EmissionColor` 1.600/0.320/0.140),
EnemyController / EnemyHealth / EnemyConfig, Level02 lighting / fog / exposure,
DayNightCycle, NavMesh, WaveManager, and all gameplay logic.
The night-readability threshold (>= +0.020) and the silhouette/background
measurement method were not altered.

## Why this correction exists

The Phase 7 Level02 art/environment raised the measured immediate background
luminance at 21:00 to 0.185–0.198, which consumes the entire Phase 4 gate margin.
That margin was recorded as +0.00036 in `.Aura/Automation/Phase7LumaAudit.txt` (line 49:
`erodes the Phase 4 gate margin (+0.00036)`).

Therefore the body-emission adjustment is a **Phase 7 visual integration
correction, not a gameplay rebalance**. No gameplay, navigation or difficulty
value was touched.

## Controlled emission ladder

Baseline (Phase 4): `_EmissionColor` = RGBA(0.02035, 0.02960, 0.05180).
Every step below is an exact multiple of that baseline, applied and then
measured by the authoritative gate (`Phase4NightL02Run`, clock 1260 = 21:00,
Level02_CorruptedRuins, 1920x1080) *before* the next step was considered.

| Step | `_EmissionColor` | bodyMean | backgroundMean | body - background | Verdict at 21:00 |
|------|------------------|----------|----------------|-------------------|------------------|
| x1.00 | 0.02035 / 0.02960 / 0.05180 | — | — | +0.00036 (Phase 4 record) | razor-thin pass |
| x1.25 | 0.02544 / 0.03700 / 0.06475 | 0.199 | 0.188 | **+0.011** | FAIL — still short of +0.020 |
| x1.40 | 0.02849 / 0.04144 / 0.07252 | 0.222 / 0.210 | 0.185 / 0.193 | +0.037 / **+0.017** | unstable — passed once, FAILED on re-run |
| x1.55 | 0.03154 / 0.04588 / 0.08029 | 0.218 | 0.195 | +0.023 | pass, but only 0.003 headroom — not retained |
| **x1.70 (RETAINED)** | **0.034595 / 0.050320 / 0.088060** | 0.227 / 0.228 | 0.198 / 0.197 | **+0.029 / +0.031** | **PASS, stable** |

Acceptance requirement held exactly as specified, not weakened or reinterpreted:

    bodyMean - backgroundMean >= +0.020

With two independent runs at +0.029 and +0.031, x1.70 lands above the +0.025
target and is the first value that did not sit on a razor-thin margin.

Measurement note: the isolated background band ranged 0.185–0.198 across runs
because the enemy spawn position changes which pixels fall inside the sampling
band, so a single run's margin is not trustworthy. x1.40 is the demonstration
of exactly that trap (+0.037, then +0.017) and is therefore not retained.

Visual verdict at 21:00 for the retained value: dark grey matte body, red eyes
and horns read as hostile, no glowing-body effect, no neon, no bloom halo
dominating the silhouette.

## Visual regression set (captured at the final material value x1.70)

Contact sheet: `.Aura/Automation/EnemyLook/ContactSheet_LightingStates.png`
Frames, same creature, same 3.2 m standoff, only the lighting state changes:

| # | State | Frame | Verdict |
|---|-------|-------|---------|
| E01 | Level01 Day (09:48) | E01_Level01_Day.png | dark, readable, no glow |
| E02 | Level01 Sunset 17:30 | E02_Level01_Sunset1730.png | dark silhouette against red sky, readable |
| E03 | Level02 Sunset 18:20 | E03_Level02_Sunset1800.png | readable against magenta twilight |
| E04 | Level02 Twilight 19:00 | E04_Level02_Twilight1900.png | readable, still dark |
| E05 | Level02 Night 21:00 | E05_Level02_Night2100.png | readable, no halo |
| E06 | Level02 Night 21:00 (opposite side) | E06_Level02_Night2100_North.png | clean unobstructed silhouette |

All six: enemy remains dark, hostile, appropriate for dark fantasy; no obvious
glowing body; no neon; no bloom halo dominating the silhouette.

## Level02 final art set

All 13 canonical captures re-taken after the material change, against the final
scene state, overwriting the 3 stale files that predated it:

    .Aura/Automation/Level02ArtShots/L02_01 .. L02_13

Two fidelity notes so the report does not overstate them:

* The canonical art rig (`Level02ArtShots.Prep`) destroys `EnemyController`
  instances so the environment compositions stay deterministic across runs.
  The tuned enemy material is therefore evidenced by the six lighting-state
  captures above, not by the 13 environment plates.
* `S11` is nominally "1800" but a fresh Level02 session cold-starts at 1080 and
  the clock is forward-only, so the earliest reachable value is 1080 plus
  drift; S11 recorded **18:22** (still Sunset). S12 and S13 hit exactly 19:00
  and 21:00.

## Luminance bookkeeping — the two palette claims are not contradictory

They measure two different quantities. Both are correct as stated, and the
Phase 7 report must keep them separate.

**(1) "~25% brighter" = authored `_BaseColor`, sRGB channels, texture-agnostic:**

| Surface | Graybox `_BaseColor` | P7 `_BaseColor` | Change |
|---------|----------------------|-----------------|--------|
| Ground | 0.2600 / 0.2600 / 0.3100 | 0.3226 / 0.3226 / 0.3866 | +24.1 % |
| Stone | 0.4900 / 0.4600 / 0.5300 | 0.6100 / 0.5704 / 0.6536 | +24.5 % |
| Dark stone | 0.3200 / 0.3000 / 0.3800 | 0.3617 / 0.3416 / 0.4333 | +13.0 % |

**(2) "slightly darker" = calibrated effective albedo**, as defined at the top of
`Phase7LumaAudit.txt`: `effective = meanLinear(_BaseMap) * _BaseColor`
— i.e. what URP actually shades with:

| Surface | Graybox effLum | P7 effLum | Ratio |
|---------|----------------|-----------|-------|
| Ground | 0.2636 | 0.2455 | 0.9312 (−6.9 %) |
| Stone | 0.4714 | 0.4429 | 0.9395 (−6.1 %) |
| Dark stone | 0.3100 | 0.2807 | 0.9053 (−9.5 %) |

The reconciliation: the P7 materials carry an albedo map whose mean linear value
is 0.75–0.80, which multiplies the authored base colour down. So the authored
colour is ~+24 % while the shaded effective albedo is ~6–9 % **darker**.

Consequence for the report: the 21:00 background rise must **not** be attributed
to a brighter ruins albedo. Per the audit the ruins effective albedo went slightly
down; the background increase comes from the environment as a whole — geometry,
atmosphere, emissive dressing and composition — which is why the correction was
made on the enemy side instead of by darkening the floor.

## Final state

* Compile: clean (`No compile errors`).
* Runtime errors: 0 in every gate run.
* Navigation: no NavMesh asset, agent or bake setting modified.
* Gameplay: no WaveManager, weapon, health or movement value modified.
* Shipped value: `Enemy_GrayboxBody.mat _EmissionColor` = (0.034595, 0.050320, 0.088060).
