using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Measures what each weapon part actually renders as, in ONE coordinated pass:
// restarts the level (so the player is alive), projects each part to a screen pixel,
// grabs the frame, then pass 2 reads those exact pixels back off it.
public static class WeaponSample
{
    const string Dir = ".Aura/Automation/WeaponVisual";
    const string PointsPath = Dir + "/SamplePoints.txt";
    const string FramePath = Dir + "/PlayMode_Sample.png";

    static int _frame;
    static readonly List<string> _points = new List<string>();

    public static string Execute()
    {
        _frame = 0;
        _points.Clear();
        Directory.CreateDirectory(Dir);
        if (!Application.isPlaying) return "NOT IN PLAY MODE";

        UnityEditor.EditorApplication.update -= Tick;
        UnityEditor.EditorApplication.update += Tick;
        return "scheduled";
    }

    static void Tick()
    {
        _frame++;

        if (_frame == 3) SceneManager.LoadScene(SceneManager.GetActiveScene().name, LoadSceneMode.Single);

        if (_frame == 60)
        {
            var cam = Camera.main;
            var root = GameObject.Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
            if (cam == null || root == null) return;

            _points.Add("# camera " + cam.transform.position.ToString("F3") + " " + Screen.width + "x" + Screen.height);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "MuzzleFlash") continue;
                var b = r.bounds;
                var p = b.center - (b.center - cam.transform.position).normalized * (b.extents.magnitude * 0.55f);
                var vp = cam.WorldToViewportPoint(p);
                if (vp.z <= 0f) continue;
                _points.Add(r.name + " " + Mathf.RoundToInt(vp.x * Screen.width) + " " + Mathf.RoundToInt((1f - vp.y) * Screen.height));
            }
            File.WriteAllLines(Path.GetFullPath(PointsPath), _points.ToArray());
        }

        if (_frame == 62) ScreenCapture.CaptureScreenshot(Path.GetFullPath(FramePath));

        if (_frame == 80) UnityEditor.EditorApplication.update -= Tick;
    }

    public static string Sample()
    {
        var sb = new StringBuilder();
        var frameFull = Path.GetFullPath(FramePath);
        var ptsFull = Path.GetFullPath(PointsPath);
        if (!File.Exists(frameFull)) return "missing " + frameFull;
        if (!File.Exists(ptsFull)) return "missing " + ptsFull;

        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(frameFull));
        sb.AppendLine("frame " + tex.width + "x" + tex.height);

        float min = 9f, max = -9f;
        foreach (var line in File.ReadAllLines(ptsFull))
        {
            if (line.StartsWith("#")) { sb.AppendLine(line); continue; }
            var s = line.Split(' ');
            int px = int.Parse(s[1]), pyTop = int.Parse(s[2]);
            if (px < 0 || px >= tex.width || pyTop < 0 || pyTop >= tex.height) { sb.AppendLine(s[0] + " off-frame"); continue; }
            var c = tex.GetPixel(px, tex.height - 1 - pyTop);
            float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            if (lum < min) min = lum;
            if (lum > max) max = lum;
            sb.AppendLine(string.Format("{0,-16} px({1},{2}) rgb=({3:F2},{4:F2},{5:F2}) lum={6:F3}", s[0], px, pyTop, c.r, c.g, c.b, lum));
        }
        sb.AppendLine(string.Format("on-weapon tonal spread: {0:F3} .. {1:F3} (x{2:F1})", min, max, max / Mathf.Max(0.001f, min)));
        Object.DestroyImmediate(tex);
        return sb.ToString();
    }
}
