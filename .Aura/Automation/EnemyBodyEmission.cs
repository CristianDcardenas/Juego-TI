using System.Globalization;
using UnityEditor;
using UnityEngine;

// Phase 7 visual-integration correction: controlled, stepwise tuning of the enemy body readability
// beacon. Touches exactly one property on exactly one asset:
//
//     Assets/Game/Materials/Enemy_GrayboxBody.mat -> _EmissionColor
//
// Everything else is preserved: _BaseColor, shader, the _EMISSION keyword, and
// Enemy_GrayboxAccent. No gameplay, navigation, lighting, fog or threshold is altered.
//
// Baseline (Phase 4 value): RGBA(0.02035, 0.02960, 0.05180)
// Each step is a multiple of that baseline, applied and then measured by the authoritative
// Phase4NightTargetTools gate before the next step is considered.
public static class EnemyBodyEmission
{
    const string Path = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
    const string AccentPath = "Assets/Game/Materials/Enemy_GrayboxAccent.mat";

    // Phase 4 baseline this ladder multiplies from - never re-derived from the live asset, so
    // repeated application of the same step is idempotent instead of compounding.
    const float B0R = 0.02035f;
    const float B0G = 0.02960f;
    const float B0B = 0.05180f;

    public static string Baseline() { return "baseline " + Fmt(V(B0R, B0G, B0B)); }

    public static string Step100() { return Apply(1.00f); }
    public static string Step125() { return Apply(1.25f); }
    public static string Step140() { return Apply(1.40f); }
    public static string Step155() { return Apply(1.55f); }
    public static string Step170() { return Apply(1.70f); }
    public static string Step185() { return Apply(1.85f); }
    public static string Step200() { return Apply(2.00f); }

    static string Apply(float scale)
    {
        if (EditorApplication.isPlaying) return "ABORT: exit Play Mode first.";

        var mat = AssetDatabase.LoadAssetAtPath<Material>(Path);
        if (mat == null) return "ABORT: material not found at " + Path;
        if (!mat.HasProperty("_EmissionColor")) return "ABORT: _EmissionColor missing";

        Color before = mat.GetColor("_EmissionColor");
        Color target = V(B0R * scale, B0G * scale, B0B * scale);

        bool hadEmission = mat.IsKeywordEnabled("_EMISSION");
        mat.SetColor("_EmissionColor", target);
        if (!hadEmission) mat.EnableKeyword("_EMISSION");

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // re-read from disk so the reported value is the persisted one, not the in-memory one
        var check = AssetDatabase.LoadAssetAtPath<Material>(Path);
        Color persisted = check.GetColor("_EmissionColor");
        Color baseColor = check.GetColor("_BaseColor");
        var accent = AssetDatabase.LoadAssetAtPath<Material>(AccentPath);

        var s = "scale x" + scale.ToString("F2", CultureInfo.InvariantCulture) + "\n";
        s += "  emission before   : " + Fmt(before) + "\n";
        s += "  emission persisted: " + Fmt(persisted) + "\n";
        s += "  _BaseColor        : " + Fmt(baseColor) + "  (must stay 0.200/0.110/0.110)\n";
        s += "  shader            : " + check.shader.name + "\n";
        s += "  _EMISSION enabled : " + check.IsKeywordEnabled("_EMISSION") + "\n";
        s += "  accent emission   : " + (accent != null ? Fmt(accent.GetColor("_EmissionColor")) : "<missing>")
             + "  (must stay 1.600/0.320/0.140)\n";
        return s;
    }

    static Color V(float r, float g, float b) { return new Color(r, g, b, 1f); }

    static string Fmt(Color c)
    {
        return "RGBA(" + c.r.ToString("F5", CultureInfo.InvariantCulture)
             + ", " + c.g.ToString("F5", CultureInfo.InvariantCulture)
             + ", " + c.b.ToString("F5", CultureInfo.InvariantCulture) + ", 1)";
    }
}
