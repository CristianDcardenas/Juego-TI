using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Run 4: focused Level02 measurement. Samples every frame so the peak is captured regardless of
// frame rate, and logs health alongside alpha so any enemy attack is visible in the data.
public static class DamageVignetteRun4
{
    const string Dir = ".Aura/Automation/DamageVignette";
    static int _f;
    static Component _vig, _hp;
    static readonly List<string> _rows = new List<string>();
    static readonly StringBuilder _log = new StringBuilder();
    static float _peak;
    static int _peakFrame;

    public static string Execute()
    {
        if (!Application.isPlaying) return "NOT IN PLAY MODE";
        _f = 0; _rows.Clear(); _log.Length = 0; _peak = 0f; _peakFrame = 0;
        Directory.CreateDirectory(Dir);
        UnityEditor.EditorApplication.update -= Tick;
        UnityEditor.EditorApplication.update += Tick;
        return "scheduled";
    }

    static void Tick()
    {
        _f++;
        try { Step(); }
        catch (Exception e)
        {
            Log("EXCEPTION @" + _f + ": " + e.Message);
            Write(); UnityEditor.EditorApplication.update -= Tick;
        }
    }

    static void Step()
    {
        if (_f == 3) SceneManager.LoadScene("Level02_CorruptedRuins", LoadSceneMode.Single);
        if (_f < 40) return;
        if (_f % 20 == 0) Bind();
        if (_hp == null || _vig == null) return;

        if (_f == 60)
        {
            Log("Level02 loaded: scene=" + SceneManager.GetActiveScene().name + " hp=" + HP() + " max=" + PH().MaxHealth);
            Log("vignette canvas order=" + CanvasOrder() + " | components on player=" + CountVig());
            Damage(25f);
            Log("applied 25 damage -> hp=" + HP());
        }

        if (_f > 60)
        {
            float a = A();
            if (a > _peak) { _peak = a; _peakFrame = _f; }
            _rows.Add(string.Format("{0},{1:F3},{2:F4},{3:F1}", _f, Time.unscaledTime, a, HP()));
        }

        if (_f == 70) Cap("DamageVignette_Level02_Hit");
        if (_f == 200)
        {
            Log("peak alpha in Level02 = " + _peak.ToString("F3") + " at frame " + _peakFrame +
                " (25 damage expects 0.573); alpha now=" + A().ToString("F3") + " hp=" + HP());
            Log("frames sampled=" + _rows.Count);
        }
        if (_f == 240) { Write(); UnityEditor.EditorApplication.update -= Tick; return; }
    }

    static void Bind()
    {
        Component v = null, h = null;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "DamageVignette") v = mb;
            else if (n == "PlayerHealth") h = mb;
        }
        if (v != null) _vig = v;
        if (h != null) _hp = h;
    }

    static int CountVig()
    {
        int n = 0;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "DamageVignette") n++;
        return n;
    }

    static int CanvasOrder()
    {
        foreach (var c in _vig.GetComponentsInChildren<Canvas>(true))
            if (c.name == "DamageVignetteCanvas") return c.sortingOrder;
        return -999;
    }

    static object Prop(object o, string n) { var p = o.GetType().GetProperty(n); return p == null ? null : p.GetValue(o); }
    static float A() { object v = Prop(_vig, "VignetteAlpha"); return v == null ? -1f : Convert.ToSingle(v); }
    static JuegoTI.Player.PlayerHealth PH() { return _hp as JuegoTI.Player.PlayerHealth; }
    static float HP() { return PH() != null ? PH().CurrentHealth : -1f; }
    static void Damage(float a) { if (PH() != null) PH().TakeDamage(a); }
    static void Log(string s) { _log.AppendLine(s); }
    static void Cap(string n) { ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir + "/" + n + ".png")); }

    static void Write()
    {
        File.WriteAllText(Path.GetFullPath(Dir + "/Level02Report.txt"), _log.ToString());
        var sb = new StringBuilder("frame,time,alpha,health\n");
        foreach (var r in _rows) sb.AppendLine(r);
        File.WriteAllText(Path.GetFullPath(Dir + "/Level02Samples.csv"), sb.ToString());
    }
}
