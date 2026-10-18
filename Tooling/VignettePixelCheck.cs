using System;
using System.IO;
using System.Text;
using UnityEngine;

// Quantitative proof that the vignette darkens/reddens only the screen edges:
// compares the same screen regions across the captured frames.
public static class VignettePixelCheck
{
    const string Dir = ".Aura/Automation/DamageVignette";

    public static string Execute()
    {
        var sb = new StringBuilder();
        string[] frames = { "DamageVignette_Healed", "DamageVignette_Small", "DamageVignette_Moderate", "DamageVignette_Heavy", "DamageVignette_Critical_Hit", "DamageVignette_LowHealth" };
        sb.AppendLine("REGION MEAN COLOUR (0-255) — PNG is sRGB; Texture2D.GetPixel returns sRGB-encoded values");
        sb.AppendLine("frame                          centre(crosshair)   left edge    right edge   top-left corner   weapon area   full frame");

        foreach (string f in frames)
        {
            string path = Path.GetFullPath(Dir + "/" + f + ".png");
            if (!File.Exists(path)) { sb.AppendLine(f + ": MISSING"); continue; }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            tex.LoadImage(File.ReadAllBytes(path));
            int w = tex.width, h = tex.height;

            sb.AppendLine(string.Format("{0,-30} {1}  {2}  {3}  {4}  {5}  {6}", f.PadRight(30),
                Mean(tex, w, h, w / 2 - 60, h / 2 - 60, 120, 120),
                Mean(tex, w, h, 0, h / 2 - 120, 70, 240),
                Mean(tex, w, h, w - 70, h / 2 - 120, 70, 240),
                Mean(tex, w, h, 0, 0, 110, 110),
                Mean(tex, w, h, 850, 470, 260, 240),
                Mean(tex, w, h, 0, 0, w, h)));
            UnityEngine.Object.DestroyImmediate(tex);
        }

        File.WriteAllText(Path.GetFullPath(Dir + "/PixelCheck.txt"), sb.ToString());
        return sb.ToString();
    }

    // x,y in top-left origin pixel space.
    static string Mean(Texture2D tex, int w, int h, int x, int y, int bw, int bh)
    {
        double r = 0, g = 0, b = 0; int n = 0;
        for (int py = y; py < y + bh && py < h; py += 3)
        {
            int ty = h - 1 - py;
            for (int px = x; px < x + bw && px < w; px += 3)
            {
                Color c = tex.GetPixel(px, ty);
                r += c.r; g += c.g; b += c.b; n++;
            }
        }
        if (n == 0) return "   n/a    ";
        return string.Format("({0,3:F0},{1,3:F0},{2,3:F0})", r / n * 255, g / n * 255, b / n * 255);
    }
}
