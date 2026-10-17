using System;
using JuegoTI.Game;
using UnityEngine;

namespace JuegoTI.World
{
    /// <summary>
    /// Authored day/night key table. Keys are LOCAL minutes of a single repeating 24-hour day
    /// (0 = 00:00, 540 = 09:00, 1260 = 21:00) held in strictly increasing order; the last key wraps
    /// back into the first one on the following day. The persistent absolute clock is never wrapped.
    /// </summary>
    [CreateAssetMenu(menuName = "Juego TI/Day Night Settings")]
    public sealed class DayNightSettings : ScriptableObject
    {
        [Serializable]
        public struct VisualState
        {
            public string Name;
            /// <summary>Local minute of day this key is authored at (0..1439); the evaluated value carries the local minute.</summary>
            public double Minutes;
            public Vector3 SunEuler;
            public float SunIntensity;
            public Color SunColor;
            public Color AmbientSky;
            public Color AmbientEquator;
            public Color AmbientGround;
            public Color SkyZenith;
            public Color SkyHorizon;
            public float SkyExposure;
            public Color FogColor;
            public float FogDensity;
        }

        public static double MinutesPerDay => GameSession.MinutesPerDay;

        // Ten evenly staged keys covering a complete 24-hour day. The five approved Phase 2/2.1 keys
        // (Day 540, Afternoon 900, Sunset 1050, Twilight 1140, Night 1260) are preserved verbatim; the
        // five added keys (DeepNight, PreDawn, Dawn, Morning, LateNight) close the loop through midnight
        // and back into Day. Sun yaw advances monotonically across the whole cycle, so it comes back to
        // Day's -35 by rotating a full turn (-395) instead of snapping backwards.
        [SerializeField] private VisualState[] states =
        {
            Key("DeepNight", 0, new Vector3(-48, -175, 0), .055f, new Color(.30f,.42f,.85f),
                new Color(.42f,.48f,.66f), new Color(.34f,.39f,.55f), new Color(.24f,.29f,.42f),
                new Color(.010f,.018f,.055f), new Color(.07f,.10f,.20f), .80f, new Color(.075f,.10f,.18f), .020f),
            Key("PreDawn", 300, new Vector3(-30, -297, 0), .09f, new Color(.40f,.48f,.88f),
                new Color(.46f,.50f,.68f), new Color(.38f,.41f,.57f), new Color(.25f,.28f,.40f),
                new Color(.020f,.032f,.080f), new Color(.17f,.16f,.28f), .82f, new Color(.11f,.12f,.21f), .018f),
            Key("Dawn", 360, new Vector3(-6, -321, 0), .45f, new Color(1f,.60f,.42f),
                new Color(.62f,.56f,.62f), new Color(.58f,.48f,.50f), new Color(.30f,.27f,.28f),
                new Color(.10f,.13f,.30f), new Color(.95f,.52f,.36f), .92f, new Color(.42f,.30f,.32f), .015f),
            Key("Morning", 420, new Vector3(16, -346, 0), 1f, new Color(1f,.86f,.68f),
                new Color(.50f,.58f,.68f), new Color(.46f,.50f,.44f), new Color(.24f,.26f,.22f),
                new Color(.14f,.34f,.60f), new Color(.78f,.76f,.72f), 1.05f, new Color(.55f,.62f,.66f), .010f),
            Key("Day", 540, new Vector3(48, -35, 0), 1.45f, new Color(1f,.96f,.85f),
                new Color(.48f,.60f,.72f), new Color(.44f,.50f,.43f), new Color(.22f,.25f,.20f),
                new Color(.16f,.41f,.68f), new Color(.65f,.78f,.81f), 1.1f, new Color(.58f,.71f,.73f), .008f),
            Key("Afternoon", 900, new Vector3(30, -75, 0), 1.15f, new Color(1f,.79f,.54f),
                new Color(.53f,.53f,.58f), new Color(.49f,.43f,.34f), new Color(.25f,.22f,.19f),
                new Color(.21f,.35f,.56f), new Color(.88f,.65f,.40f), 1f, new Color(.65f,.55f,.42f), .010f),
            Key("Sunset", 1050, new Vector3(6, -95, 0), .72f, new Color(1f,.40f,.17f),
                new Color(.60f,.48f,.56f), new Color(.55f,.40f,.40f), new Color(.32f,.26f,.30f),
                new Color(.17f,.16f,.34f), new Color(.98f,.34f,.16f), .95f, new Color(.49f,.27f,.30f), .013f),
            Key("Twilight", 1140, new Vector3(-8, -110, 0), .15f, new Color(.48f,.53f,1f),
                new Color(.57f,.58f,.71f), new Color(.49f,.46f,.58f), new Color(.35f,.32f,.42f),
                new Color(.065f,.075f,.20f), new Color(.39f,.24f,.45f), .85f, new Color(.22f,.20f,.33f), .017f),
            Key("Night", 1260, new Vector3(-25, -130, 0), .10f, new Color(.36f,.52f,.95f),
                new Color(.52f,.60f,.76f), new Color(.42f,.49f,.64f), new Color(.30f,.36f,.48f),
                new Color(.018f,.030f,.085f), new Color(.11f,.15f,.27f), .85f, new Color(.10f,.13f,.22f), .019f),
            Key("LateNight", 1380, new Vector3(-38, -152, 0), .08f, new Color(.33f,.47f,.90f),
                new Color(.47f,.54f,.71f), new Color(.38f,.44f,.60f), new Color(.27f,.32f,.45f),
                new Color(.014f,.024f,.070f), new Color(.09f,.125f,.235f), .82f, new Color(.088f,.115f,.20f), .0195f)
        };

        public bool IsValid
        {
            get
            {
                if (states == null || states.Length < 2) return false;
                for (int i = 0; i < states.Length; i++)
                {
                    if (double.IsNaN(states[i].Minutes) || double.IsInfinity(states[i].Minutes) ||
                        states[i].Minutes < 0 || states[i].Minutes >= GameSession.MinutesPerDay ||
                        (i > 0 && states[i].Minutes <= states[i - 1].Minutes)) return false;
                }
                return true;
            }
        }

        /// <summary>
        /// Evaluates the repeating cycle for an absolute session time. The absolute clock is reduced with a
        /// safe positive modulo, so the same 24-hour sequence repeats forever and the last key wraps straight
        /// back into the first one: 23:59 -> 00:00 is interpolated, never snapped.
        /// </summary>
        public VisualState Evaluate(double absoluteMinutes)
        {
            if (!IsValid) throw new InvalidOperationException(
                "Day/night keys must be finite, inside one day (0..1439) and strictly increasing.");

            int count = states.Length;
            double local = GameSession.LocalTimeOfDay(absoluteMinutes);

            // Segment [a, b]: b wraps to the first key of the following day after the last key.
            int a = count - 1;
            for (int i = 0; i < count; i++)
            {
                if (local >= states[i].Minutes) a = i;
                else break;
            }

            double aMin = states[a].Minutes;
            if (local < aMin) local += GameSession.MinutesPerDay;
            int b = (a + 1) % count;
            double bMin = states[b].Minutes;
            if (bMin <= aMin) bMin += GameSession.MinutesPerDay;

            VisualState from = states[a];
            VisualState to = states[b];
            float t = Mathf.SmoothStep(0f, 1f, (float)Mathf.Clamp01((float)((local - aMin) / (bMin - aMin))));

            // Sun yaw rides a full monotonic turn across the cycle; shortest-arc interpolation keeps the
            // evening keys byte-identical (their deltas are < 180) and lets the morning keys return to Day.
            Vector3 euler = Vector3.Lerp(from.SunEuler, to.SunEuler, t);
            euler.y = Mathf.LerpAngle(from.SunEuler.y, to.SunEuler.y, t);

            return new VisualState
            {
                Name = from.Name,
                Minutes = local,
                SunEuler = euler,
                SunIntensity = Mathf.Lerp(from.SunIntensity, to.SunIntensity, t),
                SunColor = Color.Lerp(from.SunColor, to.SunColor, t),
                AmbientSky = Color.Lerp(from.AmbientSky, to.AmbientSky, t),
                AmbientEquator = Color.Lerp(from.AmbientEquator, to.AmbientEquator, t),
                AmbientGround = Color.Lerp(from.AmbientGround, to.AmbientGround, t),
                SkyZenith = Color.Lerp(from.SkyZenith, to.SkyZenith, t),
                SkyHorizon = Color.Lerp(from.SkyHorizon, to.SkyHorizon, t),
                SkyExposure = Mathf.Lerp(from.SkyExposure, to.SkyExposure, t),
                FogColor = Color.Lerp(from.FogColor, to.FogColor, t),
                FogDensity = Mathf.Lerp(from.FogDensity, to.FogDensity, t)
            };
        }

        private static VisualState Key(string name, double minutes, Vector3 rotation, float intensity,
            Color sun, Color sky, Color equator, Color ground, Color zenith, Color horizon, float exposure, Color fog, float density)
        {
            return new VisualState { Name = name, Minutes = minutes, SunEuler = rotation, SunIntensity = intensity,
                SunColor = sun, AmbientSky = sky, AmbientEquator = equator, AmbientGround = ground,
                SkyZenith = zenith, SkyHorizon = horizon, SkyExposure = exposure, FogColor = fog, FogDensity = density };
        }
    }
}
