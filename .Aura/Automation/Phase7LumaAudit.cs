using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 audit: does each P7 material's EFFECTIVE mean albedo land equal-to-slightly-darker than
// the flat Graybox colour it replaces?
//
// URP evaluates albedo as:  sample(_BaseMap) * _BaseColor
// and _BaseMap is imported sRGB, so the GPU linearises every texel before the multiply. The
// generator computes its calibration mean as the arithmetic mean of the stored bytes, which is the
// sRGB-domain mean, NOT the linear-domain mean the shader sees. This audit measures both so the
// discrepancy is visible rather than assumed.
public static class Phase7LumaAudit
{
    static readonly Dictionary<string, string> Counterpart = new Dictionary<string, string>
    {
        { "P7_ForestGround",    "Graybox_ForestGround"     },
        { "P7_ForestPath",      "Graybox_ForestPath"       },
        { "P7_Bark",            "Graybox_Bark"             },
        { "P7_Foliage",         "Graybox_Foliage"          },
        { "P7_Rock",            "Graybox_Rock"             },
        { "P7_RuinsStone",      "Graybox_RuinsStone"       },
        { "P7_RuinsDark",       "Graybox_RuinsDarkStone"   },
        { "P7_RuinsGround",     "Graybox_RuinsGround"      },
        { "P7_CorruptionCyan",  "Graybox_CorruptionCyan"   },
        { "P7_CorruptionViolet","Graybox_CorruptionViolet" },
        { "P7_Weapon",          "Graybox_FpsWeapon"        },
        { "P7_WeaponAccent",    "Graybox_FpsAccent"        },
        { "P7_WeaponRune",      "Graybox_FpsAccent"        },
        { "P7_MuzzleFlash",     "Graybox_FpsFeedback"      },
    };

    static float S2L(float c) { return c <= .04045f ? c / 12.92f : Mathf.Pow((c + .055f) / 1.055f, 2.4f); }
    static float L2S(float c) { return c <= .0031308f ? c * 12.92f : 1.055f * Mathf.Pow(c, 1f / 2.4f) - .055f; }
    static float Lum(Color c) { return .2126f * c.r + .7152f * c.g + .0722f * c.b; }
    static string F4(float v) { return v.ToString("F4", CultureInfo.InvariantCulture); }
    static string C3(Color c) { return "(" + F4(c.r) + "," + F4(c.g) + "," + F4(c.b) + ")"; }

    // Returns { meanSrgb, meanLinear } of a grey albedo map, decoded from the PNG bytes on disk so
    // the texture's isReadable flag is irrelevant.
    static float[] TexStats(string assetPath, Dictionary<string, float[]> cache)
    {
        if (string.IsNullOrEmpty(assetPath)) return null;
        float[] r;
        if (cache.TryGetValue(assetPath, out r)) return r;

        string full = (Application.dataPath + assetPath.Substring("Assets".Length))
                        .Replace('/', Path.DirectorySeparatorChar);
        if (!File.Exists(full)) { cache[assetPath] = null; return null; }

        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(t, File.ReadAllBytes(full))) { UnityEngine.Object.DestroyImmediate(t); return null; }
        var px = t.GetPixels32();
        double ss = 0.0, sl = 0.0;
        for (int i = 0; i < px.Length; i++)
        {
            float v = px[i].r / 255f;      // map is neutral grey: r == g == b
            ss += v;
            sl += S2L(v);
        }
        UnityEngine.Object.DestroyImmediate(t);
        r = new float[] { (float)(ss / px.Length), (float)(sl / px.Length) };
        cache[assetPath] = r;
        return r;
    }

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("PHASE 7 LUMA AUDIT - effective mean albedo vs the Graybox colour replaced");
        sb.AppendLine("effective = meanLinear(_BaseMap) * _BaseColor   [what URP actually shades with]");
        sb.AppendLine();

        var paths = new List<string>();
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Game/Materials/Phase7" }))
            paths.Add(AssetDatabase.GUIDToAssetPath(g));
        paths.Sort(StringComparer.Ordinal);

        var texCache = new Dictionary<string, float[]>();
        int brighter = 0, onTarget = 0;

        sb.AppendLine("== MAPPED MATERIALS ==");
        sb.AppendLine(Pad("material", 22) + Pad("map", 4) + Pad("meanS", 8) + Pad("meanL", 8) + Pad("base", 20)
                    + Pad("effLinear", 20) + Pad("effLum", 8) + Pad("graybox", 22) + Pad("gbLum", 8) + Pad("ratio", 7));
        sb.AppendLine(new string('-', 130));

        foreach (var p in paths)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null) continue;
            string name = Path.GetFileNameWithoutExtension(p);
            Color bc = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.magenta;

            var albTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            string albPath = albTex != null ? AssetDatabase.GetAssetPath(albTex) : null;
            float[] st = TexStats(albPath, texCache);
            float meanL = st != null ? st[1] : 1f;
            float meanS = st != null ? st[0] : 1f;

            Color eff = new Color(bc.r * meanL, bc.g * meanL, bc.b * meanL);
            float effLum = Lum(eff);

            string cp;
            if (!Counterpart.TryGetValue(name, out cp)) { sb.AppendLine(Pad(name, 22) + "  (no Graybox counterpart - new-only material, base " + C3(bc) + ")"); continue; }

            var gmat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/" + cp + ".mat");
            if (gmat == null) { sb.AppendLine(Pad(name, 22) + "  MISSING counterpart " + cp); continue; }
            Color gc = gmat.GetColor("_BaseColor");
            float gLum = Lum(gc);
            float ratio = gLum > 1e-6f ? effLum / gLum : 0f;
            if (ratio > 1.0001f) brighter++;
            else if (ratio >= 0.85f) onTarget++;

            sb.AppendLine(Pad(name, 22) + Pad(st != null ? "yes" : "no", 4) + Pad(st != null ? F4(meanS) : "-", 8)
                        + Pad(st != null ? F4(meanL) : "-", 8) + Pad(C3(bc), 20) + Pad(C3(eff), 20)
                        + Pad(F4(effLum), 8) + Pad(cp + " " + C3(gc), 34) + Pad(F4(gLum), 8)
                        + Pad(F4(ratio), 7) + (ratio > 1.0001f ? "  << BRIGHTER" : ""));
        }

        sb.AppendLine();
        sb.AppendLine("== UNMAPPED / EMISSIVE / FLAT P7 MATERIALS ==");
        foreach (var p in paths)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null) continue;
            string name = Path.GetFileNameWithoutExtension(p);
            if (Counterpart.ContainsKey(name)) continue;

            var albTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            string albPath = albTex != null ? AssetDatabase.GetAssetPath(albTex) : null;
            float[] st = TexStats(albPath, texCache);
            float meanL = st != null ? st[1] : 1f;
            Color bc = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.magenta;
            Color eff = new Color(bc.r * meanL, bc.g * meanL, bc.b * meanL);
            bool emis = mat.IsKeywordEnabled("_EMISSION");
            Color ec = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
            sb.AppendLine(Pad(name, 22) + "  base " + Pad(C3(bc), 20) + " effLum " + Pad(F4(Lum(eff)), 8)
                        + (emis ? "  EMIS " + C3(ec) + " emisMax " + F4(Mathf.Max(ec.r, Mathf.Max(ec.g, ec.b))) : "  no emission"));
        }

        sb.AppendLine();
        sb.AppendLine("== ALBEDO IMPORT SETTINGS ==");
        foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Game/Textures/Phase7" }))
        {
            string ap = AssetDatabase.GUIDToAssetPath(g);
            var ti = AssetImporter.GetAtPath(ap) as TextureImporter;
            if (ti == null) continue;
            sb.AppendLine("  " + Pad(Path.GetFileNameWithoutExtension(ap), 28) + " type=" + Pad(ti.textureType.ToString(), 12)
                        + " srgb=" + Pad(ti.sRGBTexture.ToString(), 6) + " maxSize=" + ti.maxTextureSize
                        + " mips=" + ti.mipmapEnabled + " wrap=" + ti.wrapMode);
        }

        sb.AppendLine();
        sb.AppendLine("SUMMARY: " + brighter + " material(s) BRIGHTER than the Graybox colour they replace; "
                    + onTarget + " within 0.85-1.00x; total P7 materials = " + paths.Count);
        if (brighter > 0)
            sb.AppendLine("WARNING: a brighter replacement on the Level02 floor or in the night-silhouette band erodes the Phase 4 gate margin (+0.00036).");

        string report = sb.ToString();
        Debug.Log("[Phase7Luma]\n" + report);

        string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".Aura", "Automation", "Phase7LumaAudit.txt"));
        try { Directory.CreateDirectory(Path.GetDirectoryName(outPath)); File.WriteAllText(outPath, report); }
        catch (Exception e) { Debug.LogWarning("Could not write audit file: " + e.Message); }

        return report;
    }

    static string Pad(string s, int w)
    {
        if (s == null) s = "";
        return s.Length >= w ? s + " " : s + new string(' ', w - s.Length);
    }
}
