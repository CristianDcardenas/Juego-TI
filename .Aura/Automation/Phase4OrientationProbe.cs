using System;
using System.IO;
using System.Text;
using UnityEngine;

// Read-only probe. It answers one question the mask-based night measurement depends on:
// when a PNG saved by ScreenCapture.CaptureScreenshot is loaded back with ImageConversion.LoadImage, does texture row 0
// hold the BOTTOM of the picture (Unity's documented Texture2D origin) or the TOP of it?
//
// It is answered from the picture's own content, not from an assumption: this project's HUD places its white text
// panels at the TOP of the screen (GameHud builds HealthPanel at anchor (0,1) and ClockPanel at anchor (1,1)), and
// nothing else in the frame is white. So the rows of the white pixels in the left and right screen margins tell us
// directly which end of the texture the top of the picture is stored at.
public static class Phase4OrientationProbe
{
    public static string Execute()
    {
        string path = ".Aura/Automation/Phase4Screenshots/Level02_Night_Enemy_Readable.png";
        var sb = new StringBuilder();
        sb.AppendLine("probe=phase4-frame-orientation");
        sb.AppendLine("file=" + path + " exists=" + File.Exists(path));
        if (!File.Exists(path)) return sb.ToString();
        sb.AppendLine("fileBytes=" + new FileInfo(path).Length);

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path)))
        {
            sb.AppendLine("FATAL: ImageConversion.LoadImage failed.");
            UnityEngine.Object.DestroyImmediate(tex);
            return sb.ToString();
        }
        int w = tex.width, h = tex.height;
        Color32[] px = tex.GetPixels32();
        sb.AppendLine("textureWidth=" + w + " textureHeight=" + h + " pixels=" + px.Length);

        // Reference resolution of the HUD is 1280x720 with ScaleWithScreenSize + match .5, so at 1920x1080 the panels
        // sit within roughly the outer 400 px of each horizontal side. The centred time hint is excluded by the x test.
        int margin = Mathf.RoundToInt(400f * w / 1920f);
        int[] bandCount = new int[10];
        long leftSum = 0, rightSum = 0, centreSum = 0;
        int leftCount = 0, rightCount = 0, centreCount = 0;
        int leftMin = h, leftMax = -1, rightMin = h, rightMax = -1;
        float bodySum = 0f; int bodyCount = 0, bodyMinRow = h, bodyMaxRow = -1, bodyMinCol = w, bodyMaxCol = -1;
        int wallCount = 0;

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color32 c = px[y * w + x];
                float luma = (.2126f * c.r + .7152f * c.g + .0722f * c.b) / 255f;
                int centre = w / 2;
                if (luma > .6f)
                {
                    bandCount[Mathf.Min(9, y * 10 / h)]++;
                    if (x < margin) { leftSum += y; leftCount++; if (y < leftMin) leftMin = y; if (y > leftMax) leftMax = y; }
                    else if (x >= w - margin) { rightSum += y; rightCount++; if (y < rightMin) rightMin = y; if (y > rightMax) rightMax = y; }
                    else if (Mathf.Abs(x - centre) < 60) { centreSum += y; centreCount++; }
                }
                if (luma > .10f && luma < .17f)
                {
                    bodySum += luma; bodyCount++;
                    if (y < bodyMinRow) bodyMinRow = y; if (y > bodyMaxRow) bodyMaxRow = y;
                    if (x < bodyMinCol) bodyMinCol = x; if (x > bodyMaxCol) bodyMaxCol = x;
                }
                if (luma > .35f && luma < .45f) wallCount++;
            }

        sb.AppendLine("whiteLumaBandsBottomToTop[row0..row1079 split in 10]: " + string.Join(",", bandCount));
        sb.AppendLine("leftMarginHudRows x<" + margin + " count=" + leftCount +
                      (leftCount > 0 ? " meanRow=" + (leftSum / (double)leftCount).ToString("F1") + " minRow=" + leftMin + " maxRow=" + leftMax : ""));
        sb.AppendLine("rightMarginHudRows x>=" + (w - margin) + " count=" + rightCount +
                      (rightCount > 0 ? " meanRow=" + (rightSum / (double)rightCount).ToString("F1") + " minRow=" + rightMin + " maxRow=" + rightMax : ""));
        sb.AppendLine("centreColumnWhiteRows |x-c|<60 count=" + centreCount +
                      (centreCount > 0 ? " meanRow=" + (centreSum / (double)centreCount).ToString("F1") : ""));
        sb.AppendLine("emissiveBand(.10-.17) count=" + bodyCount +
                      (bodyCount > 0 ? " mean=" + (bodySum / bodyCount).ToString("F4") + " rows=" + bodyMinRow + ".." + bodyMaxRow + " cols=" + bodyMinCol + ".." + bodyMaxCol : ""));
        sb.AppendLine("wallBand(.35-.45) count=" + wallCount);
        sb.AppendLine("VERTICAL_CENTRE_ROW_of_texture=" + ((h - 1) / 2));

        UnityEngine.Object.DestroyImmediate(tex);
        return sb.ToString();
    }
}
