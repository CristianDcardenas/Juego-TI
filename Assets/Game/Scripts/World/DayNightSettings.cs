using System;
using UnityEngine;

namespace JuegoTI.World
{
    [CreateAssetMenu(menuName = "Juego TI/Day Night Settings")]
    public sealed class DayNightSettings : ScriptableObject
    {
        [Serializable]
        public struct VisualState
        {
            public string Name;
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

        [SerializeField] private VisualState[] states =
        {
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
                new Color(.018f,.030f,.085f), new Color(.11f,.15f,.27f), .85f, new Color(.10f,.13f,.22f), .019f)
        };

        public bool IsValid
        {
            get
            {
                if (states == null || states.Length < 2) return false;
                for (int i = 0; i < states.Length; i++)
                {
                    if (double.IsNaN(states[i].Minutes) || double.IsInfinity(states[i].Minutes) ||
                        states[i].Minutes < 0 || (i > 0 && states[i].Minutes <= states[i - 1].Minutes)) return false;
                }
                return true;
            }
        }

        // The absolute session time never wraps. Visuals hold at the last authored key.
        public VisualState Evaluate(double absoluteMinutes)
        {
            if (!IsValid) throw new InvalidOperationException("Day/night keys must be finite and strictly increasing.");
            if (absoluteMinutes <= states[0].Minutes) return states[0];
            for (int i = 1; i < states.Length; i++)
            {
                if (absoluteMinutes > states[i].Minutes) continue;
                VisualState a = states[i - 1];
                VisualState b = states[i];
                float t = Mathf.SmoothStep(0, 1, (float)((absoluteMinutes - a.Minutes) / (b.Minutes - a.Minutes)));
                return new VisualState
                {
                    Name = absoluteMinutes >= b.Minutes ? b.Name : a.Name,
                    Minutes = absoluteMinutes,
                    SunEuler = Vector3.Lerp(a.SunEuler, b.SunEuler, t),
                    SunIntensity = Mathf.Lerp(a.SunIntensity, b.SunIntensity, t),
                    SunColor = Color.Lerp(a.SunColor, b.SunColor, t),
                    AmbientSky = Color.Lerp(a.AmbientSky, b.AmbientSky, t),
                    AmbientEquator = Color.Lerp(a.AmbientEquator, b.AmbientEquator, t),
                    AmbientGround = Color.Lerp(a.AmbientGround, b.AmbientGround, t),
                    SkyZenith = Color.Lerp(a.SkyZenith, b.SkyZenith, t),
                    SkyHorizon = Color.Lerp(a.SkyHorizon, b.SkyHorizon, t),
                    SkyExposure = Mathf.Lerp(a.SkyExposure, b.SkyExposure, t),
                    FogColor = Color.Lerp(a.FogColor, b.FogColor, t),
                    FogDensity = Mathf.Lerp(a.FogDensity, b.FogDensity, t)
                };
            }
            return states[states.Length - 1];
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
