using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Read-only: compares the live in-memory RenderSettings of the active scene against the
// RenderSettings block serialized in the scene file on disk, so we can tell whether the
// pending scene-level edit is authored work or play-mode lighting residue.
public static class Phase4RenderSettingsProbe
{
    public static string Execute()
    {
        Scene scene = SceneManager.GetActiveScene();
        var sb = new StringBuilder();
        sb.AppendLine("scene=" + scene.path + " isDirty=" + scene.isDirty);

        var live = new Dictionary<string, string>
        {
            { "m_AmbientMode", ((int)RenderSettings.ambientMode).ToString(CultureInfo.InvariantCulture) },
            { "m_AmbientSkyColor", Color(RenderSettings.ambientSkyColor) },
            { "m_AmbientEquatorColor", Color(RenderSettings.ambientEquatorColor) },
            { "m_AmbientGroundColor", Color(RenderSettings.ambientGroundColor) },
            { "m_AmbientLight", Color(RenderSettings.ambientLight) },
            { "m_AmbientIntensity", Num(RenderSettings.ambientIntensity) },
            { "m_Fog", RenderSettings.fog ? "1" : "0" },
            { "m_FogMode", ((int)RenderSettings.fogMode).ToString(CultureInfo.InvariantCulture) },
            { "m_FogColor", Color(RenderSettings.fogColor) },
            { "m_FogDensity", Num(RenderSettings.fogDensity) },
            { "m_ReflectionIntensity", Num(RenderSettings.reflectionIntensity) },
            { "m_SkyboxMaterial", AssetPath(RenderSettings.skybox) }
        };

        sb.AppendLine("--- live RenderSettings ---");
        foreach (var kv in live) sb.AppendLine("  " + kv.Key + " = " + kv.Value);
        sb.AppendLine("  skyboxAssetPath='" + AssetDatabase.GetAssetPath(RenderSettings.skybox) +
                      "' name='" + (RenderSettings.skybox == null ? "<null>" : RenderSettings.skybox.name) + "'");
        sb.AppendLine("  sun=" + (RenderSettings.sun == null ? "<null>" : RenderSettings.sun.name));

        // Unity writes the skybox as a fileID/guid reference, so resolve it to an asset path.
        string text = File.ReadAllText(scene.path);
        string diskSkyboxGuid = null;
        var block = new Dictionary<string, string>();
        bool inside = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("RenderSettings:")) { inside = true; continue; }
            if (!inside) continue;
            if (!line.StartsWith("  ")) { inside = false; continue; }
            Match m = Regex.Match(line.Trim(), @"^(\S+):\s*(.*)$");
            if (!m.Success) continue;
            string key = m.Groups[1].Value;
            string value = m.Groups[2].Value.Trim();
            if (key == "m_Sun") { block["m_Sun"] = value; continue; }
            if (key == "m_SkyboxMaterial") { diskSkyboxGuid = Guid(value); block["m_SkyboxMaterial"] = "guid:" + diskSkyboxGuid; continue; }
            block[key] = value;
        }
        if (diskSkyboxGuid != null)
        {
            string p = AssetDatabase.GUIDToAssetPath(diskSkyboxGuid);
            block["m_SkyboxMaterial"] = p == "" ? "guid:" + diskSkyboxGuid : p;
        }
        if (block.TryGetValue("m_Sun", out string sunRef))
        {
            string guid = Guid(sunRef);
            string p = guid == null ? "" : AssetDatabase.GUIDToAssetPath(guid);
            sb.AppendLine("  disk sun resolves to: " + (p == "" ? sunRef : p + " (" + Path.GetFileNameWithoutExtension(p) + ")"));
        }

        sb.AppendLine("--- disk RenderSettings (scene file on disk) ---");
        var interesting = new[] { "m_AmbientMode", "m_AmbientSkyColor", "m_AmbientEquatorColor", "m_AmbientGroundColor",
                                  "m_AmbientIntensity", "m_Fog", "m_FogMode", "m_FogColor", "m_FogDensity",
                                  "m_ReflectionIntensity", "m_SkyboxMaterial" };
        var differing = new List<string>();
        foreach (string key in interesting)
        {
            string disk = block.TryGetValue(key, out string v) ? v : "<absent>";
            string liveValue = live.TryGetValue(key, out string lv) ? lv : "<absent>";
            bool same = Equivalent(key, disk, liveValue);
            if (!same) differing.Add(key);
            sb.AppendLine("  " + key + " disk=" + disk + " live=" + liveValue + (same ? "  [same]" : "  [DIFFERENT]"));
        }

        sb.AppendLine(differing.Count == 0
            ? "RESULT: live RenderSettings match disk -> pending scene-level edit is NOT in RenderSettings."
            : "RESULT: differing scene-level fields = " + string.Join(", ", differing));
        return sb.ToString();
    }

    private static bool Equivalent(string key, string disk, string live)
    {
        if (disk == live) return true;
        if (key == "m_SkyboxMaterial") return disk == live;
        if (disk.StartsWith("{") && live.StartsWith("{"))
        {
            string[] a = disk.Trim('{', '}').Split(',');
            string[] b = live.Trim('{', '}').Split(',');
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                float fa, fb;
                string va = a[i].Substring(a[i].IndexOf(':') + 1).Trim();
                string vb = b[i].Substring(b[i].IndexOf(':') + 1).Trim();
                if (!float.TryParse(va, NumberStyles.Float, CultureInfo.InvariantCulture, out fa) ||
                    !float.TryParse(vb, NumberStyles.Float, CultureInfo.InvariantCulture, out fb)) return va == vb;
                if (Mathf.Abs(fa - fb) > 1e-3f) return false;
            }
            return true;
        }
        float x, y;
        if (float.TryParse(disk, NumberStyles.Float, CultureInfo.InvariantCulture, out x) &&
            float.TryParse(live, NumberStyles.Float, CultureInfo.InvariantCulture, out y))
            return Mathf.Abs(x - y) <= 1e-3f;
        return false;
    }

    private static string Guid(string reference)
    {
        Match m = Regex.Match(reference, @"guid:\s*([0-9a-f]+)");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string Color(Color c) =>
        "{r: " + Num(c.r) + ", g: " + Num(c.g) + ", b: " + Num(c.b) + ", a: " + Num(c.a) + "}";
    private static string Num(float f) => f.ToString("0.######", CultureInfo.InvariantCulture);
    private static string AssetPath(UnityEngine.Object o) => o == null ? "<null>" : AssetDatabase.GetAssetPath(o);
}
