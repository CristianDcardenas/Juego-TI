using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Play-Mode validation for the damage vignette. Drives PlayerHealth through its real API (the same
// entry point EnemyController uses) and records the vignette response every frame. The report is
// flushed at every milestone so partial evidence survives even if the run is interrupted.
public static class DamageVignetteTest
{
    const string Dir = ".Aura/Automation/DamageVignette";
    const string CsvPath = Dir + "/VignetteSamples.csv";
    const string ReportPath = Dir + "/VignetteReport.txt";

    struct Sample { public int Frame; public string Label; public float Time; public float Alpha; public float Health; }

    static int _frame;
    static Component _vignette, _health;
    static readonly List<Sample> _samples = new List<Sample>();
    static readonly StringBuilder _log = new StringBuilder();
    static string _label = "baseline";
    static string _lastAction = "started";

    public static string Execute()
    {
        if (!Application.isPlaying) return "NOT IN PLAY MODE";
        _frame = 0;
        _samples.Clear();
        _log = new StringBuilder();
        Directory.CreateDirectory(Dir);

        UnityEditor.EditorApplication.update -= Tick;
        UnityEditor.EditorApplication.update += Tick;
        return "scheduled";
    }

    static void Tick()
    {
        _frame++;
        try { Step(); if (_frame % 10 == 0) Flush(); }
        catch (Exception e)
        {
            _log.AppendLine("EXCEPTION frame " + _frame + ": " + e);
            Finish();
            UnityEditor.EditorApplication.update -= Tick;
        }
    }

    static void Step()
    {
        if (_frame == 3) SceneManager.LoadScene(SceneManager.GetActiveScene().name, LoadSceneMode.Single);
        if (_frame < 30) return;

        // The vignette reference becomes a destroyed object across the retry reload, so re-bind
        // periodically instead of trusting the first lookup.
        if (_frame == 60 || _frame == 620 || _frame % 120 == 0) Bind();
        if (_vignette == null || _health == null) { if (_frame > 700) Finish(); return; }

        switch (_frame)
        {
            case 30: Flush(); break;
            case 32: Capture("DamageVignette_Baseline"); Log("baseline alpha=" + A().ToString("F3") + " visible=" + V()); break;

            case 64: Act("small(8)", () => Damage(8f)); break;
            case 70: Capture("DamageVignette_Small"); break;

            case 126: Act("heal", () => HealTo(100f)); break;
            case 132: Act("moderate(25)", () => Damage(25f)); break;
            case 138: Capture("DamageVignette_Moderate"); break;

            case 200: Act("heal", () => HealTo(100f)); break;
            case 206: Act("heavy(45)", () => Damage(45f)); break;
            case 212: Capture("DamageVignette_Heavy"); break;

            case 290: Act("heal", () => HealTo(100f)); break;
            case 296: Act("repeat(15+15)", () => Damage(15f)); break;
            case 301: Damage(15f); break;
            case 307: Capture("DamageVignette_Repeat"); break;

            case 360: Act("heal", () => HealTo(100f)); break;
            case 366: Act("critical(75 -> 25hp)", () => Damage(75f)); break;
            case 372: Capture("DamageVignette_Critical_Hit"); break;
            case 430:
                Capture("DamageVignette_LowHealth");
                Log("low-health only: alpha=" + A().ToString("F3") + " warning=" + LowWarning() + " hp=" + HealthValue().ToString("F0"));
                break;

            case 446: Act("heal(100)", () => HealTo(100f)); break;
            case 480:
                Capture("DamageVignette_Healed");
                Log("after heal: alpha=" + A().ToString("F3") + " warning=" + LowWarning() + " hp=" + HealthValue().ToString("F0"));
                break;

            case 490: Act("death(100)", () => Damage(100f)); break;
            case 496: Capture("DamageVignette_Death"); break;
            case 520:
                Log("death+0.5s: alpha=" + A().ToString("F3") + " warning=" + LowWarning() + " dead=" + Dead());
                Log("death overlay visible=" + DeathOverlayVisible());
                break;

            case 530:
                Log("--- retry ---");
                Act("retry", () => Retry());
                break;

            case 620:
                Bind();
                Log("after retry: scene=" + SceneManager.GetActiveScene().name +
                    " hp=" + HealthValue().ToString("F0") + " alpha=" + A().ToString("F3") + " dead=" + Dead());
                break;
            case 624: Act("post-retry hit(20)", () => Damage(20f)); break;
            case 630: Capture("DamageVignette_AfterRetry"); break;
            case 640:
                Log("post-retry peak alpha=" + A().ToString("F3") + " (20 dmg expects ~0.51)");
                Log("vignette canvases in scene=" + CountVignettes());
                Log("canvas sorting order=" + SortingOrder() + " (HUD is 20)");
                break;
            case 660: Finish(); UnityEditor.EditorApplication.update -= Tick; return;
        }

        Record();
    }

    static void Act(string label, Action action)
    {
        _label = label;
        _lastAction = label;
        action();
        Log("action -> " + label + " hp=" + HealthValue().ToString("F0"));
    }

    static void Bind()
    {
        Component vignette = null, health = null;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            if (mb.GetType().Name == "DamageVignette") vignette = mb;
            if (mb.GetType().Name == "PlayerHealth") health = mb;
        }
        if (vignette != null) _vignette = vignette;
        if (health != null) _health = health;
        if (vignette != null) Log("bound vignette on " + vignette.gameObject.name);
    }

    static int CountVignettes()
    {
        int n = 0;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "DamageVignette") n++;
        return n;
    }

    static object Prop(Component c, string name)
    {
        var p = c.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(c);
    }

    static float A() { if (_vignette == null) return -1f; var v = Prop(_vignette, "VignetteAlpha"); return v == null ? -1f : Convert.ToSingle(v); }
    static bool V() { if (_vignette == null) return false; var v = Prop(_vignette, "VignetteVisible"); return v != null && (bool)v; }
    static bool LowWarning() { if (_vignette == null) return false; var v = Prop(_vignette, "LowHealthWarningActive"); return v != null && (bool)v; }
    static int SortingOrder()
    {
        if (_vignette == null) return -1;
        var canvas = _vignette.GetComponentInChildren<Canvas>(true);
        return canvas != null ? canvas.sortingOrder : -1;
    }

    static JuegoTI.Player.PlayerHealth H() => _health as JuegoTI.Player.PlayerHealth;
    static float HealthValue() => H() != null ? H().CurrentHealth : -1f;
    static bool Dead() => H() != null && H().IsDead;
    static void Damage(float amount) { if (H() != null) H().TakeDamage(amount); }
    static void Retry() { if (H() != null) H().RetryCurrentLevel(); }
    static void HealTo(float target)
    {
        var h = H();
        if (h == null || h.IsDead) return;
        float need = target - h.CurrentHealth;
        if (need > 0f) h.Heal(need);
    }

    static bool DeathOverlayVisible()
    {
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "GameHud")
            {
                var p = mb.GetType().GetProperty("DeathVisible");
                return p != null && (bool)p.GetValue(mb);
            }
        return false;
    }

    static void Log(string line) { _log.AppendLine(line); }

    static void Record()
    {
        if (_vignette == null) return;
        _samples.Add(new Sample { Frame = _frame, Label = _label, Time = Time.unscaledTime, Alpha = A(), Health = HealthValue() });
    }

    static void Flush()
    {
        try
        {
            File.WriteAllText(Path.GetFullPath(ReportPath), _log.ToString() + "\n[in progress, frame " + _frame + "]");
            var sb = new StringBuilder("frame,label,time,alpha,health\n");
            for (int i = 0; i < _samples.Count; i++)
            {
                var s = _samples[i];
                sb.AppendFormat("{0},{1},{2:F3},{3:F4},{4:F1}\n", s.Frame, s.Label, s.Time, s.Alpha, s.Health);
            }
            File.WriteAllText(Path.GetFullPath(CsvPath), sb.ToString());
        }
        catch (Exception e) { _log.AppendLine("flush failed: " + e.Message); }
    }

    // Per-scenario envelope analysis: peak, time to peak, and time to fall under 3% of peak.
    static void Analyse()
    {
        var order = new List<string>();
        var first = new Dictionary<string, int>();
        var last = new Dictionary<string, int>();
        for (int i = 0; i < _samples.Count; i++)
        {
            string l = _samples[i].Label;
            if (!first.ContainsKey(l)) { first[l] = i; order.Add(l); }
            last[l] = i;
        }

        _log.AppendLine();
        _log.AppendLine("=== envelope per scenario ===");
        _log.AppendLine("scenario                   peak   rise(s)  fade(s)  tail");
        foreach (string l in order)
        {
            int s = first[l], e = last[l];
            float peak = 0f; int peakIdx = s;
            for (int i = s; i <= e; i++) if (_samples[i].Alpha > peak) { peak = _samples[i].Alpha; peakIdx = i; }
            float rise = _samples[peakIdx].Time - _samples[s].Time;
            float fade = -1f;
            for (int i = peakIdx; i <= e; i++)
                if (_samples[i].Alpha < peak * .03f) { fade = _samples[i].Time - _samples[peakIdx].Time; break; }
            float tail = _samples[e].Alpha;
            _log.AppendLine(string.Format("{0,-26} {1,5:F3}  {2,6:F3}  {3,7:F3}  {4:F3}", l, peak, rise, fade, tail));
        }
    }

    static void Finish()
    {
        Analyse();
        _log.AppendLine();
        _log.AppendLine("=== done ===");
        try
        {
            File.WriteAllText(Path.GetFullPath(ReportPath), _log.ToString());
            var sb = new StringBuilder("frame,label,time,alpha,health\n");
            for (int i = 0; i < _samples.Count; i++)
            {
                var s = _samples[i];
                sb.AppendFormat("{0},{1},{2:F3},{3:F4},{4:F1}\n", s.Frame, s.Label, s.Time, s.Alpha, s.Health);
            }
            File.WriteAllText(Path.GetFullPath(CsvPath), sb.ToString());
        }
        catch (Exception e) { UnityEngine.Debug.LogError("DamageVignetteTest finish failed: " + e); }
    }

    public static string Capture(string name)
    {
        Directory.CreateDirectory(Dir);
        var path = Path.GetFullPath(Dir + "/" + name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        return path;
    }
}
