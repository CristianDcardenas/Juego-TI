using System;
using System.IO;
using System.Text;
using UnityEngine;

// Read-only probe of the run-12 night frame. It maps WHERE the night luminance actually lives, which is what tells
// us whether an emissive enemy can stand out from it at all, and what the local background around the enemy is.
public static class Phase4NightFrameProbe
{
    public static string Execute()
    {
        string path = ".Aura/Automation/Phase4Screenshots/Level02_Night_Enemy_Readable.png";
        var sb = new StringBuilder();
        if (!File.Exists(path)) { sb.AppendLine("FATAL: missing " + path); return sb.ToString(); }

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path))) { sb.AppendLine("FATAL: decode failed."); UnityEngine.Object.DestroyImmediate(tex); return sb.ToString(); }
        int w = tex.width, h = tex.height;
        Color32[] px = tex.GetPixels32();

        // The HUD crosshair is the only near-white thing at the centre of this frame; it is masked out here so the
        // grid describes the rendered scene and not the interface drawn over it.
        int cx = w / 2, cy = (h - 1) / 2;
        int cols = 16, rows = 9;
        sb.AppendLine("grid=mean(luma) per cell, " + cols + "x" + rows + ", printed TOP row first (texture row 0 = bottom)");
        for (int gy = rows - 1; gy >= 0; gy--)
        {
            var line = new StringBuilder("  r" + (gy + 1) + ": ");
            for (int gx = 0; gx < cols; gx++)
            {
                int x0 = gx * w / cols, x1 = (gx + 1) * w / cols;
                int y0 = gy * h / rows, y1 = (gy + 1) * h / rows;
                double sum = 0; int n = 0; float max = 0f;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        if (Mathf.Abs(x - cx) < 40 && Mathf.Abs(y - cy) < 40) continue;
                        Color32 c = px[y * w + x];
                        float l = (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f;
                        sum += l; n++; if (l > max) max = l;
                    }
                line.Append((n > 0 ? (sum / n).ToString("F3") : "---") + "/" + max.ToString("F2") + "  ");
            }
            sb.AppendLine(line.ToString());
        }

        // Horizontal profile at the vertical centre band, and vertical profile at the horizontal centre band, both
        // sampled away from the crosshair, so the shape of the environment around the enemy is visible.
        var hp = new StringBuilder("horizontalMeanAtCentreRows: ");
        for (int gx = 0; gx < cols; gx++)
        {
            int x0 = gx * w / cols, x1 = (gx + 1) * w / cols;
            double sum = 0; int n = 0;
            for (int y = cy - 120; y <= cy + 120; y++)
                for (int x = x0; x < x1; x++)
                {
                    if (Mathf.Abs(x - cx) < 40 && Mathf.Abs(y - cy) < 40) continue;
                    Color32 c = px[y * w + x];
                    sum += (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f; n++;
                }
            hp.Append((n > 0 ? (sum / n).ToString("F3") : "---") + " ");
        }
        sb.AppendLine(hp.ToString());

        var vp = new StringBuilder("verticalMeanAtCentreCols: ");
        for (int gy = 0; gy < rows; gy++)
        {
            int y0 = gy * h / rows, y1 = (gy + 1) * h / rows;
            double sum = 0; int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = cx - 250; x <= cx + 250; x++)
                {
                    if (Mathf.Abs(x - cx) < 40 && Mathf.Abs(y - cy) < 40) continue;
                    Color32 c = px[y * w + x];
                    sum += (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f; n++;
                }
            vp.Append("r" + (gy + 1) + "=" + (n > 0 ? (sum / n).ToString("F3") : "---") + " ");
        }
        sb.AppendLine(vp.ToString());

        // How much of the frame sits at the emissive body's own level: this is the "no contrast" share.
        int nearBody = 0, dark = 0, bright = 0;
        for (int i = 0; i < px.Length; i++)
        {
            Color32 c = px[i];
            float l = (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f;
            if (l >= .12f && l < .15f) nearBody++;
            else if (l < .12f) dark++;
            else bright++;
        }
        sb.AppendLine("shareLuma0.12-0.15=" + (100.0 * nearBody / px.Length).ToString("F1") + "%  below0.12=" +
                      (100.0 * dark / px.Length).ToString("F1") + "%  above0.15=" + (100.0 * bright / px.Length).ToString("F1") + "%");
        sb.AppendLine("emissiveBodyLevel_SRGB_of_0.011_0.016_0.028=" + Srgb(.2126f * .011f + .7152f * .016f + .0722f * .028f).ToString("F4"));

        UnityEngine.Object.DestroyImmediate(tex);
        return sb.ToString();
    }

    private static float Srgb(float linear)
    {
        return linear <= .0031308f ? 12.92f * linear : 1.055f * Mathf.Pow(linear, 1f / 2.4f) - .055f;
    }
}
