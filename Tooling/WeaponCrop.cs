using System.IO;
using System.Text;
using UnityEngine;

// Crops and upscales the weapon region out of an existing capture so geometry and
// material separation can be judged at a readable scale, and reports tone statistics.
public static class WeaponCrop
{
    const string Dir = ".Aura/Automation/WeaponVisual";

    public static string Execute()
    {
        var sb = new StringBuilder();
        Crop("PlayMode_Gameplay.png", "PlayMode_Gameplay_Crop.png", 760, 430, 1240, 768, 3, sb);
        Crop("PlayMode_MuzzleFlash.png", "PlayMode_MuzzleFlash_Crop.png", 760, 430, 1240, 768, 3, sb);
        return sb.ToString();
    }

    static void Crop(string src, string dst, int x0, int yTop0, int x1, int yTopBottom, int scale, StringBuilder sb)
    {
        var srcPath = Path.GetFullPath(Dir + "/" + src);
        if (!File.Exists(srcPath)) { sb.AppendLine("missing " + srcPath); return; }

        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(srcPath));
        int w = tex.width, h = tex.height;

        x0 = Mathf.Clamp(x0, 0, w - 1); x1 = Mathf.Clamp(x1, 0, w - 1);
        yTop0 = Mathf.Clamp(yTop0, 0, h - 1); yTopBottom = Mathf.Clamp(yTopBottom, 0, h - 1);

        int cw = x1 - x0;
        int ch = yTopBottom - yTop0;
        var outTex = new Texture2D(cw * scale, ch * scale, TextureFormat.RGB24, false);

        float lumMin = 9f, lumMax = -9f, lumSum = 0f; int count = 0;

        for (int y = 0; y < ch; y++)
        {
            // PNG row 0 is the top of the image; Texture2D row 0 is the bottom.
            int sy = h - 1 - (yTop0 + y);
            for (int x = 0; x < cw; x++)
            {
                var c = tex.GetPixel(x0 + x, sy);
                float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                if (lum < lumMin) lumMin = lum;
                if (lum > lumMax) lumMax = lum;
                lumSum += lum; count++;
                for (int oy = 0; oy < scale; oy++)
                    for (int ox = 0; ox < scale; ox++)
                        outTex.SetPixel(x * scale + ox, (ch - 1 - y) * scale + oy, c);
            }
        }
        outTex.Apply();

        var dstPath = Path.GetFullPath(Dir + "/" + dst);
        File.WriteAllBytes(dstPath, outTex.EncodeToPNG());
        sb.AppendLine(string.Format("{0} -> {1} ({2}x{3})  srcLum min={4:F3} max={5:F3} mean={6:F3}",
            src, dst, outTex.width, outTex.height, lumMin, lumMax, lumSum / Mathf.Max(1, count)));

        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(outTex);
    }
}
