using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Controlled experiment: does the weapon's appearance actually follow its materials?
// Swaps two parts to pure red / near-black URP Lit materials AT RUNTIME (play mode only,
// nothing is saved), captures a frame, then restores the originals.
public static class WeaponColorTest
{
    const string Dir = ".Aura/Automation/WeaponVisual";

    static int _frame;
    static readonly List<string> _points = new List<string>();
    static Material _origFront, _origBarrel;

    public static string Execute()
    {
        if (!Application.isPlaying) return "NOT IN PLAY MODE";
        _frame = 0;
        _points.Clear();
        Directory.CreateDirectory(Dir);

        UnityEditor.EditorApplication.update -= Tick;
        UnityEditor.EditorApplication.update += Tick;
        return "scheduled";
    }

    static void Tick()
    {
        _frame++;

        if (_frame == 3)
        {
            Debug.Log("ColorTest reload started");
            SceneManager.LoadScene(SceneManager.GetActiveScene().name, LoadSceneMode.Single);
        }

        if (_frame == 45)
        {
            var root = GameObject.Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
            if (root == null) return;
            var fs = root.transform.Find("RiflePlaceholder/FrontSight");
            var br = root.transform.Find("RiflePlaceholder/Barrel");
            if (fs == null || br == null) return;

            var fsr = fs.GetComponent<Renderer>();
            var brr = br.GetComponent<Renderer>();
            _origFront = fsr.sharedMaterial;
            _origBarrel = brr.sharedMaterial;

            var red = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            red.SetColor("_BaseColor", new Color(0.9f, 0.05f, 0.05f));
            red.SetFloat("_Metallic", 0f);
            red.SetFloat("_Smoothness", 0.2f);

            var black = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            black.SetColor("_BaseColor", new Color(0.01f, 0.01f, 0.01f));
            black.SetFloat("_Metallic", 0f);
            black.SetFloat("_Smoothness", 0.2f);

            fsr.sharedMaterial = red;
            brr.sharedMaterial = black;

            var cam = Camera.main;
            foreach (var tr in new[] { fs, br })
            {
                var r = tr.GetComponent<Renderer>();
                var p = r.bounds.center - (r.bounds.center - cam.transform.position).normalized * (r.bounds.extents.magnitude * 0.55f);
                var vp = cam.WorldToViewportPoint(p);
                int px = Mathf.RoundToInt(vp.x * Screen.width);
                int py = Mathf.RoundToInt((1f - vp.y) * Screen.height);
                _points.Add(tr.name + " " + px + " " + py);
            }
            File.WriteAllLines(Path.GetFullPath(Dir + "/ColorTestPoints.txt"), _points.ToArray());
        }

        if (_frame == 55) ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir + "/PlayMode_ColorTest.png"));

        if (_frame == 70)
        {
            var root = GameObject.Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
            if (root != null)
            {
                var fsr = root.transform.Find("RiflePlaceholder/FrontSight");
                var brr = root.transform.Find("RiflePlaceholder/Barrel");
                if (fsr != null && _origFront != null) fsr.GetComponent<Renderer>().sharedMaterial = _origFront;
                if (brr != null && _origBarrel != null) brr.GetComponent<Renderer>().sharedMaterial = _origBarrel;
            }
            UnityEditor.EditorApplication.update -= Tick;
            File.AppendAllText(Path.GetFullPath(Dir + "/PlayModeReport.txt"), "color test finished\n");
        }
    }

    public static string Sample()
    {
        var sb = new StringBuilder();
        var frameFull = Path.GetFullPath(Dir + "/PlayMode_ColorTest.png");
        var ptsFull = Path.GetFullPath(Dir + "/ColorTestPoints.txt");
        if (!File.Exists(frameFull)) return "missing " + frameFull;
        if (!File.Exists(ptsFull)) return "missing " + ptsFull;

        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(frameFull));
        sb.AppendLine("frame " + tex.width + "x" + tex.height);

        foreach (var line in File.ReadAllLines(ptsFull))
        {
            var s = line.Split(' ');
            int px = int.Parse(s[1]), pyTop = int.Parse(s[2]);
            if (px < 0 || px >= tex.width || pyTop < 0 || pyTop >= tex.height) { sb.AppendLine(s[0] + " off-frame " + px + "," + pyTop); continue; }
            var c = tex.GetPixel(px, tex.height - 1 - pyTop);
            float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            sb.AppendLine(string.Format("{0} px({1},{2}) rgb=({3:F2},{4:F2},{5:F2}) lum={6:F3}", s[0], px, pyTop, c.r, c.g, c.b, lum));
        }
        Object.DestroyImmediate(tex);
        return sb.ToString();
    }
}
