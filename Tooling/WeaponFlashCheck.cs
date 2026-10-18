using System.IO;
using System.Text;
using UnityEngine;

// Checks whether the muzzle-flash candidates actually contain a visible flash, and reports
// the flash object's real world size so an oversized blob cannot slip through unnoticed.
public static class WeaponFlashCheck
{
    const string Dir = ".Aura/Automation/WeaponVisual";

    public static string Execute()
    {
        var sb = new StringBuilder();

        foreach (var f in new[] { "PlayMode_Gameplay.png", "PlayMode_MuzzleFlash_74.png", "PlayMode_MuzzleFlash_80.png", "PlayMode_MuzzleFlash_86.png" })
        {
            var p = Path.GetFullPath(Dir + "/" + f);
            if (!File.Exists(p)) { sb.AppendLine(f + " missing"); continue; }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(p));

            // Weapon region only (lower right), luminance mean + peak.
            int x0 = Mathf.RoundToInt(tex.width * 0.52f), y0 = Mathf.RoundToInt(tex.height * 0.50f);
            int x1 = tex.width, y1 = tex.height;
            double sum = 0; int n = 0; float peak = 0f;
            for (int y = y0; y < y1; y += 2)
                for (int x = x0; x < x1; x += 2)
                {
                    var c = tex.GetPixel(x, y);
                    float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    sum += lum; n++;
                    if (lum > peak) peak = lum;
                }
            sb.AppendLine(string.Format("{0}: weapon-region mean={1:F3} peak={2:F3}", f, sum / Mathf.Max(1, n), peak));
            Object.DestroyImmediate(tex);
        }

        if (Application.isPlaying)
        {
            var root = GameObject.Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
            if (root != null)
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == "MuzzleFlash")
                    {
                        var r = t.GetComponent<Renderer>();
                        sb.AppendLine("MuzzleFlash localScale=" + t.localScale.ToString("F3") +
                                      " lossyScale=" + t.lossyScale.ToString("F3") +
                                      " worldBounds=" + (r != null ? r.bounds.size.ToString("F3") : "-") +
                                      " active=" + t.gameObject.activeSelf);
                    }
        }
        return sb.ToString();
    }
}
