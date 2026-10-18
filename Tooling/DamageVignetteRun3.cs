using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Run 3: (a) proves the REAL enemy attack path drives the vignette in Level01, and
// (b) proves the effect works in Level02 as well. Also measures the actual canvas sorting order.
public static class DamageVignetteRun3
{
    const string Dir = ".Aura/Automation/DamageVignette";
    static int _f;
    static Component _vig, _hp;
    static Transform _player;
    static readonly StringBuilder _log = new StringBuilder();
    static float _healthBefore = -1f, _lastHealth = -1f;
    static bool _enemyAttackSeen;
    static string _sceneStage = "level01";

    public static string Execute()
    {
        if (!Application.isPlaying) return "NOT IN PLAY MODE";
        _f = 0; _log.Length = 0; _enemyAttackSeen = false; _healthBefore = -1f; _lastHealth = -1f;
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
            Write("Run3Report"); UnityEditor.EditorApplication.update -= Tick;
        }
    }

    static void Step()
    {
        if (_f == 3) SceneManager.LoadScene(SceneManager.GetActiveScene().name, LoadSceneMode.Single);
        if (_f < 40) return;
        if (_f % 30 == 0 || _f == 45) Bind();
        if (_hp == null) return;

        // ---------------- Level01: wait for a real enemy attack --------------------
        if (_sceneStage == "level01")
        {
            if (_f == 46)
            {
                Log("--- Level01: real enemy attack test ---");
                Log("scene=" + SceneManager.GetActiveScene().name);
                Log("canvas sorting order (DamageVignetteCanvas)=" + VignetteCanvasOrder() + " | HUD canvas=" + HudCanvasOrder());
                Log("maxHealth=" + PH().MaxHealth + " hp=" + HP());
                int acquired = 0;
                foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                {
                    if (mb == null || mb.GetType().Name != "EnemyController") continue;
                    object t = Prop(mb, "TargetAcquired");
                    if (t != null && (bool)t) acquired++;
                }
                Log("enemies with an acquired target: " + acquired);
                // Stand the player on top of the nearest enemy so its melee range is satisfied.
                MovePlayerNextToNearestEnemy();
                _healthBefore = HP();
                _lastHealth = HP();
            }

            if (_f > 46)
            {
                float hp = HP();
                if (hp < _lastHealth - .01f)
                {
                    if (!_enemyAttackSeen)
                    {
                        _enemyAttackSeen = true;
                        Log("ENEMY DAMAGE: hp " + _lastHealth.ToString("F0") + " -> " + hp.ToString("F0") +
                            "  vignette alpha=" + A().ToString("F3") + "  (frame " + _f + ")");
                        Cap("DamageVignette_EnemyHit");
                    }
                    _lastHealth = hp;
                }
                if (_f == 46 + 60) Log("t+1s: hp=" + HP() + " alpha=" + A().ToString("F3"));
                if (_f == 46 + 180) Log("t+3s: hp=" + HP() + " alpha=" + A().ToString("F3"));
            }

            if (_f == 260)
            {
                float hp = HP();
                Log("enemy damage total: " + (_healthBefore - hp).ToString("F0") + " hp; attacks landed=" + (_enemyAttackSeen ? "yes" : "no"));
                _sceneStage = "level02";
                SceneManager.LoadScene("Level02_CorruptedRuins", LoadSceneMode.Single);
                Log("--- switching to Level02 ---");
                _hp = null; _vig = null;
            }
            return;
        }

        // ---------------- Level02 -------------------------------------------------
        if (_sceneStage == "level02")
        {
            if (_f == 300) { Log("Level02 scene=" + SceneManager.GetActiveScene().name + " hp=" + HP()); }
            if (_f == 306) { Damage(25f); Log("Level02 hit 25 -> hp=" + HP()); }
            if (_f == 312) { Cap("DamageVignette_Level02"); Log("Level02 peak alpha=" + A().ToString("F3") + " (expect ~0.573)"); }
            if (_f == 380) { Log("Level02 settled alpha=" + A().ToString("F3")); }
            if (_f == 400) { Write("Run3Report"); UnityEditor.EditorApplication.update -= Tick; return; }
        }
    }

    static void MovePlayerNextToNearestEnemy()
    {
        Transform best = null; float bestDist = float.MaxValue;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Name != "EnemyController") continue;
            object d = Prop(mb, "IsDead");
            if (d != null && (bool)d) continue;
            float dist = Vector3.Distance(mb.transform.position, _player.position);
            if (dist < bestDist) { bestDist = dist; best = mb.transform; }
        }
        if (best == null) { Log("no living enemy found"); return; }
        Vector3 p = best.position;
        _player.position = new Vector3(p.x, p.y + .1f, p.z + 1.2f);
        Log("player moved next to enemy '" + best.name + "' at " + p + "; player now " + _player.position);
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
        if (v != null) { _vig = v; _player = v.transform; }
        if (h != null) _hp = h;
    }

    static int VignetteCanvasOrder()
    {
        if (_player == null) return -1;
        foreach (var c in _player.GetComponentsInChildren<Canvas>(true))
            if (c.name == "DamageVignetteCanvas") return c.sortingOrder;
        return -999;
    }

    static int HudCanvasOrder()
    {
        if (_player == null) return -1;
        foreach (var c in _player.GetComponentsInChildren<Canvas>(true))
            if (c.name == "GameHudCanvas") return c.sortingOrder;
        return -999;
    }

    static object Prop(object o, string name)
    {
        var p = o.GetType().GetProperty(name);
        return p == null ? null : p.GetValue(o);
    }

    static float A() { if (_vig == null) return -1f; object v = Prop(_vig, "VignetteAlpha"); return v == null ? -1f : Convert.ToSingle(v); }
    static JuegoTI.Player.PlayerHealth PH() { return _hp as JuegoTI.Player.PlayerHealth; }
    static float HP() { return PH() != null ? PH().CurrentHealth : -1f; }
    static void Damage(float a) { if (PH() != null) PH().TakeDamage(a); }
    static void Log(string s) { _log.AppendLine(s); }

    static void Write(string name)
    {
        File.WriteAllText(Path.GetFullPath(Dir + "/" + name + ".txt"), _log.ToString());
    }

    static void Cap(string name)
    {
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir + "/" + name + ".png"));
    }
}
