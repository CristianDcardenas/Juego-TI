using System.IO;
using UnityEngine;

// Composites the per-lighting-state enemy validation captures into one contact sheet so the whole
// range can be judged side by side: same creature, same standoff, only the time of day changing.
public static class LookContactSheet
{
    const string Dir = ".Aura/Automation/EnemyLook/";

    // Row-major: top row is daylight, bottom row is night.
    static readonly string[] Files =
    {
        "E01_Level01_Day.png",          "E02_Level01_Sunset1730.png",
        "E03_Level02_Sunset1800.png",   "E04_Level02_Twilight1900.png",
        "E05_Level02_Night2100.png",    "E06_Level02_Night2100_North.png",
    };

    const int Cols = 2, CellW = 780, CellH = 440;

    public static string Build()
    {
        int rows = Mathf.CeilToInt(Files.Length / (float)Cols);
        int w = Cols * CellW, h = rows * CellH;
        var sheet = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var fill = new Color32[w * h];
        for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(12, 12, 12, 255);
        sheet.SetPixels32(fill);

        for (int i = 0; i < Files.Length; i++)
        {
            string p = Path.Combine(Dir, Files[i]);
            if (!File.Exists(p)) return "missing: " + p;

            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!src.LoadImage(File.ReadAllBytes(p))) return "decode failed: " + p;

            int cx = (i % Cols) * CellW;
            int cy = h - (i / Cols + 1) * CellH;   // top-down into a bottom-up texture

            int sw = src.width, sh = src.height;
            for (int y = 0; y < CellH; y++)
            {
                int y0 = (int)((float)y / CellH * sh);
                int y1 = Mathf.Max(y0 + 1, (int)((float)(y + 1) / CellH * sh));
                for (int x = 0; x < CellW; x++)
                {
                    int x0 = (int)((float)x / CellW * sw);
                    int x1 = Mathf.Max(x0 + 1, (int)((float)(x + 1) / CellW * sw));

                    float r = 0f, g = 0f, b = 0f; int n = 0;
                    for (int yy = y0; yy < y1; yy++)
                        for (int xx = x0; xx < x1; xx++)
                        {
                            Color c = src.GetPixel(xx, yy);
                            r += c.r; g += c.g; b += c.b; n++;
                        }
                    sheet.SetPixel(cx + x, cy + y, new Color(r / n, g / n, b / n, 1f));
                }
            }
            Object.DestroyImmediate(src);
        }

        sheet.Apply();
        string outPath = Path.Combine(Dir, "ContactSheet_LightingStates.png");
        File.WriteAllBytes(outPath, sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet);
        return "wrote " + outPath + "  (" + w + "x" + h + ")";
    }
}
