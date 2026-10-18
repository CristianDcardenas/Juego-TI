using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Functional validation of the firing path after the weapon rebuild, plus real muzzle-flash
// evidence. Everything here happens at runtime only and is discarded when play mode stops.
public static class WeaponFunctionalTest
{
    const string Dir = ".Aura/Automation/WeaponVisual";
    const string LogPath = Dir + "/FunctionalReport.txt";

    static int _frame;
    static StringBuilder _log = new StringBuilder();
    static Component _weapon, _health;
    static float _before, _afterFirst, _afterCooldown;
    static bool _shot1, _shot2Immediate, _shot3;
    static int _shotsBefore;

    public static string Execute()
    {
        if (!Application.isPlaying) return "NOT IN PLAY MODE";
        _frame = 0;
        _log = new StringBuilder();
        Directory.CreateDirectory(Dir);
        File.WriteAllText(Path.GetFullPath(LogPath), "running\n");

        UnityEditor.EditorApplication.update -= Tick;
        UnityEditor.EditorApplication.update += Tick;
        return "scheduled";
    }

    static void Tick()
    {
        _frame++;
        try
        {
            if (_frame == 3) SceneManager.LoadScene(SceneManager.GetActiveScene().name, LoadSceneMode.Single);
            if (_frame == 70) SetupAndFirstShot();
            if (_frame == 72) ImmediateSecondShot();
            if (_frame == 100) ThirdShotAfterCooldown();
            if (_frame == 110) { Finish(); UnityEditor.EditorApplication.update -= Tick; }
        }
        catch (Exception e)
        {
            _log.AppendLine("EXCEPTION at frame " + _frame + ": " + e);
            File.WriteAllText(Path.GetFullPath(LogPath), _log.ToString());
            UnityEditor.EditorApplication.update -= Tick;
        }
    }

    static Component FindWeapon()
    {
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "HitscanWeapon") return mb;
        return null;
    }

    static Component FindEnemy()
    {
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "EnemyHealth") return mb;
        return null;
    }

    static float Prop(Component c, string name)
    {
        var p = c.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return p == null ? float.NaN : Convert.ToSingle(p.GetValue(c));
    }

    static void SetupAndFirstShot()
    {
        _weapon = FindWeapon();
        var enemy = FindEnemy();
        var cam = Camera.main;

        _log.AppendLine("=== setup ===");
        if (_weapon == null) { _log.AppendLine("FAIL: HitscanWeapon not found"); return; }
        if (enemy == null) { _log.AppendLine("FAIL: no EnemyHealth in scene"); return; }
        if (cam == null) { _log.AppendLine("FAIL: no Camera.main"); return; }

        var damage = Prop(_weapon, "Damage");
        var interval = Prop(_weapon, "FireInterval");
        _shotsBefore = (int)Prop(_weapon, "ShotsFired");
        _log.AppendLine(string.Format("Damage={0} FireInterval={1} ShotsFired(before)={2}", damage, interval, _shotsBefore));

        // Freeze the target so the shot geometry is deterministic, and park it 8 m down the bore line.
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "EnemyController") mb.enabled = false;

        var tf = enemy.transform;
        var rigidbody = enemy.GetComponent<Rigidbody>();
        if (rigidbody != null) rigidbody.isKinematic = true;
        tf.position = cam.transform.position + cam.transform.forward * 8f;
        Physics.SyncTransforms();

        _health = enemy;
        _before = Prop(enemy, "CurrentHealth");
        _log.AppendLine("target enemy = " + enemy.gameObject.name + " health before = " + _before);

        _shot1 = (bool)_weapon.GetType().GetMethod("TryFire").Invoke(_weapon, null);
        _afterFirst = Prop(enemy, "CurrentHealth");
        ScreenCapture.CaptureScreenshot(Path.GetFullPath(Dir + "/PlayMode_MuzzleFlash.png"));

        _log.AppendLine(string.Format("shot 1 accepted={0} health after={1} delta={2} muzzleVisible={3} shotsFired={4} lastHit={5}",
            _shot1, _afterFirst, _before - _afterFirst,
            Prop(_weapon, "MuzzleVisible") > 0.5f,
            Prop(_weapon, "ShotsFired"),
            DescribeLastHit()));
    }

    static string DescribeLastHit()
    {
        var p = _weapon.GetType().GetProperty("LastHitCollider");
        var c = p != null ? p.GetValue(_weapon) as Collider : null;
        return c == null ? "none" : c.name + " (layer " + c.gameObject.layer + ")";
    }

    static void ImmediateSecondShot()
    {
        if (_weapon == null) return;
        _shot2Immediate = (bool)_weapon.GetType().GetMethod("TryFire").Invoke(_weapon, null);
        _log.AppendLine(string.Format("shot 2 fired immediately: accepted={0} (must be False: cooldown) health={1}",
            _shot2Immediate, Prop(_health, "CurrentHealth")));
    }

    static void ThirdShotAfterCooldown()
    {
        if (_weapon == null) return;
        // Re-park the frozen target: the impact pulse can nudge it off the bore line.
        var cam = Camera.main;
        if (cam != null && _health != null)
        {
            _health.transform.position = cam.transform.position + cam.transform.forward * 8f;
            Physics.SyncTransforms();
        }
        _shot3 = (bool)_weapon.GetType().GetMethod("TryFire").Invoke(_weapon, null);
        _afterCooldown = Prop(_health, "CurrentHealth");
        _log.AppendLine(string.Format("shot 3 after cooldown: accepted={0} health={1} totalDamage={2} lastHit={3}",
            _shot3, _afterCooldown, _before - _afterCooldown, DescribeLastHit()));
    }

    static void Finish()
    {
        _log.AppendLine("=== hud ===");
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            var n = mb.GetType().Name;
            if (n == "GameHud")
            {
                _log.AppendLine("HUD present on " + mb.gameObject.name +
                                " healthBarFraction=" + Prop(mb, "HealthBarFraction").ToString("F3"));
                var cross = mb.transform.Find("Crosshair");
                _log.AppendLine("crosshair child = " + (cross != null ? cross.name : "not under HUD"));
            }
        }
        _log.AppendLine("shotsFired total = " + Prop(_weapon, "ShotsFired"));
        _log.AppendLine("player health = " + Prop(FindPlayerHealth(), "CurrentHealth"));
        _log.AppendLine("DONE");
        File.WriteAllText(Path.GetFullPath(LogPath), _log.ToString());
    }

    static Component FindPlayerHealth()
    {
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "PlayerHealth") return mb;
        return null;
    }
}
