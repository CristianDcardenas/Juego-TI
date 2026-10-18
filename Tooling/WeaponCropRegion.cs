using System.IO;
using System.Text;
using UnityEngine;

// Crops a region out of a capture so a small feature (muzzle flash) can be inspected.
public static class WeaponCropRegion
{
    const string Dir = ".Aura/Automation/WeaponVisual";

    public static string Execute()
    {
        var sb = new StringBuilder();
        Crop("PlayMode_MuzzleFlash.png", "PlayMode_MuzzleFlash_Crop.png", 690, 340, 1010, 610, 4, sb);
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

        int cw = x1 - x0, ch = yTopBottom - yTop0;
        var outTex = new Texture2D(cw * scale, ch * scale, TextureFormat.RGB24, false);

        for (int y = 0; y < ch; y++)
        {
            int sy = h - 1 - (yTop0 + y);
            for (int x = 0; x < cw; x++)
            {
                var c = tex.GetPixel(x0 + x, sy);
                for (int oy = 0; oy < scale; oy++)
                    for (int ox = 0; ox < scale; ox++)
                        outTex.SetPixel(x * scale + ox, (ch - 1 - y) * scale + oy, c);
            }
        }
        outTex.Apply();
        File.WriteAllBytes(Path.GetFullPath(Dir + "/" + dst), outTex.EncodeToPNG());
        sb.AppendLine(src + " -> " + dst + " (" + outTex.width + "x" + outTex.height + ")");
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(outTex);
    }
}
