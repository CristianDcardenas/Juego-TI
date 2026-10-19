using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Play-Mode validation for the damage vignette (run 2). Drives PlayerHealth through its real API —
// the same entry point EnemyController uses — and records the vignette response every frame.
public static class DamageVignetteRun2
{
    const string Dir = ".Aura/Automation/DamageVignette";
    const string ReportPath = Dir + "/VignetteReport.txt";
    const string CsvPath = Dir + "/VignetteSamples.csv";

    static int _f;
    static Component _vig, _hp;
    static readonly List<float[]> _data = new List<float[]>();      // frame, time, alpha, health
    static readonly List<string> _labels = new List<string>();
    static readonly StringBuilder _log = new StringBuilder();
    static string _label = "baseline";

    public static string Execute()
    {
        if (!Application.isPlaying) return "NOT IN PLAY MODE";
        _f = 0; _data.Clear(); _labels.Clear(); _log.Length = 0;
        Directory.CreateDirectory(Dir);
        UnityEditor.EditorApplication.update -= Tick;
        UnityEditor.EditorApplication.update += Tick;
        return "scheduled";
    }

    static void Tick()
    {
        _f++;
        try { Step(); if (_f % 10 == 0) Flush(); }
        catch (Exception e) { Log("EXCEPTION @" + _f + ": " + e.Message); Done(); UnityEditor.EditorApplication.update -= Tick; }
    }

    static void Step()
    {
        if (_f == 3) SceneManager.LoadScene(SceneManager.GetActiveScene().name, LoadSceneMode.Single);
        if (_f < 30) return;
        if (_f == 60 || _f == 620 || _f % 120 == 0) Bind();
        if (_vig == null || _hp == null) return;

        int hp = (int)HP();

        if (_f == 32) { Cap("DamageVignette_Baseline"); Log("baseline alpha=" + A().ToString("F3")); }

        if (_f == 64) Hit("small(8)", 8f, hp);
        if (_f == 70) Cap("DamageVignette_Small");

        if (_f == 126) Act("heal", () => HealTo(100f), hp);
        if (_f == 132) Hit("moderate(25)", 25f, hp);
        if (_f == 138) Cap("DamageVignette_Moderate");

        if (_f == 200) Act("heal", () => HealTo(100f), hp);
        if (_f == 206) Hit("heavy(45)", 45f, hp);
        if (_f == 212) Cap("DamageVignette_Heavy");

        if (_f == 290) Act("heal", () => HealTo(100f), hp);
        if (_f == 296) Hit("repeat(15+15)", 15f, hp);
        if (_f == 301) { Damage(15f); Log("second hit, hp=" + HP()); }
        if (_f == 307) Cap("DamageVignette_Repeat");

        if (_f == 360) Act("heal", () => HealTo(100f), hp);
        if (_f == 366) Hit("critical(75->25hp)", 75f, hp);
        if (_f == 372) Cap("DamageVignette_Critical_Hit");
        if (_f == 430)
        {
            Cap("DamageVignette_LowHealth");
            Log("low-health steady state: alpha=" + A().ToString("F3") + " warning=" + Low() + " hp=" + HP());
        }

        if (_f == 446) Act("heal(100)", () => HealTo(100f), hp);
        if (_f == 480)
        {
            Cap("DamageVignette_Healed");
            Log("after heal: alpha=" + A().ToString("F3") + " warning=" + Low() + " hp=" + HP());
        }

        if (_f == 490) Hit("death(100)", 100f, hp);
        if (_f == 496) Cap("DamageVignette_Death");
        if (_f == 520)
        {
            Log("death+0.5s: alpha=" + A().ToString("F3") + " warning=" + Low() + " dead=" + Dead());
            Log("death overlay visible=" + DeathOverlay());
        }

        if (_f == 530) { Log("--- retry ---"); Act("retry", () => Retry(), hp); }

        if (_f == 620) Log("after retry: scene=" + SceneManager.GetActiveScene().name + " hp=" + HP() + " alpha=" + A().ToString("F3") + " dead=" + Dead());
        if (_f == 624) Hit("post-retry hit(20)", 20f, hp);
        if (_f == 630) Cap("DamageVignette_AfterRetry");
        if (_f == 640)
        {
            Log("post-retry peak alpha=" + A().ToString("F3") + " (20 damage expects ~0.51)");
            Log("DamageVignette components in scene=" + CountVig());
            Log("vignette canvas sorting order=" + CanvasOrder() + " (HUD canvas is 20)");
        }
        if (_f == 660) { Done(); UnityEditor.EditorApplication.update -= Tick; return; }

        Record();
    }

    static void Hit(string label, float amount, int hp)
    {
        _label = label;
        Damage(amount);
        Log("hit " + label + " -> hp=" + HP() + " alpha=" + A().ToString("F3"));
    }

    static void Act(string label, Action a, int hp)
    {
        _label = label;
        a();
        Log(label + " -> hp=" + HP());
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
        if (v != null) Log("bound DamageVignette on " + v.gameObject.name);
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
        var c = _vig.GetComponentInChildren<Canvas>(true);
        return c != null ? c.sortingOrder : -1;
    }

    static object P(Component c, string name)
    {
        var p = c.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(c);
    }

    static float A() { if (_vig == null) return -1f; object v = P(_vig, "VignetteAlpha"); return v == null ? -1f : Convert.ToSingle(v); }
    static bool Low() { if (_vig == null) return false; object v = P(_vig, "LowHealthWarningActive"); return v != null && (bool)v; }

    static JuegoTI.Player.PlayerHealth PH() { return _hp as JuegoTI.Player.PlayerHealth; }
    static float HP() { return PH() != null ? PH().CurrentHealth : -1f; }
    static bool Dead() { return PH() != null && PH().IsDead; }
    static void Damage(float amount) { if (PH() != null) PH().TakeDamage(amount); }
    static void Retry() { if (PH() != null) PH().RetryCurrentLevel(); }

    static void HealTo(float target)
    {
        if (PH() == null || PH().IsDead) return;
        float need = target - PH().CurrentHealth;
        if (need > 0f) PH().Heal(need);
    }

    static bool DeathOverlay()
    {
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Name != "GameHud") continue;
            object v = P(mb, "DeathVisible");
            return v != null && (bool)v;
        }
        return false;
    }

    static void Log(string s) { _log.AppendLine(s); }

    static void Record()
    {
        _data.Add(new[] { _f, Time.unscaledTime, A(), HP() });
        _labels.Add(_label);
    }

    static void Flush()
    {
        try
        {
            var sb = new StringBuilder("frame,time,alpha,health,label\n");
            for (int i = 0; i < _data.Count; i++)
                sb.AppendFormat("{0},{1:F3},{2:F4},{3:F1},{4}\n", _data[i][0], _data[i][1], _data[i][2], _data[i][3], _labels[i]);
            File.WriteAllText(Path.GetFullPath(CsvPath), sb.ToString());
            File.WriteAllText(Path.GetFullPath(ReportPath), _log.ToString() + "\n[in progress @" + _f + "]");
        }
        catch (Exception e) { _log.AppendLine("flush error: " + e.Message); }
    }

    static void Done()
    {
        // Per-scenario envelope: peak, seconds to peak, seconds to decay under 3% of peak.
        var order = new List<string>(); var first = new Dictionary<string, int>(); var last = new Dictionary<string, int>();
        for (int i = 0; i < _labels.Count; i++)
        {
            if (!first.ContainsKey(_labels[i])) { first[_labels[i]] = i; order.Add(_labels[i]); }
            last[_labels[i]] = i;
        }
        _log.AppendLine();
        _log.AppendLine("=== envelope per scenario ===");
        _log.AppendLine("scenario              peak   rise(s) fade(s)  tail");
        foreach (string l in order)
        {
            int s = first[l], e = last[l], pi = s; float peak = 0f;
            for (int i = s; i <= e; i++) if (_data[i][2] > peak) { peak = _data[i][2]; pi = i; }
            float rise = _data[pi][1] - _data[s][1];
            float fade = -1f;
            for (int i = pi; i <= e; i++) if (_data[i][2] < peak * .03f) { fade = _data[i][1] - _data[pi][1]; break; }
            _log.AppendLine(string.Format("{0,-21} {1,5:F3}  {2,6:F3} {3,6:F3}  {4:F3}", l, peak, rise, fade, _data[e][2]));
        }
        _log.AppendLine("=== end ===");
        Flush();
    }

    static void Cap(string name)
    {
        Directory.CreateDirectory(Dir);
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir + "/" + name + ".png"));
    }
}
