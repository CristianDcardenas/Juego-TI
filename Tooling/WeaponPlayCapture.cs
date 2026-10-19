using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Play-mode evidence capture for the Phase 8 weapon pass.
// Runs inside the live Play session, restarts the level once so the player is alive,
// then grabs real game-view frames (no UI camera tricks) plus a muzzle-flash frame.
public static class WeaponPlayCapture
{
    const string Dir = ".Aura/Automation/WeaponVisual";
    const string LogPath = Dir + "/PlayModeReport.txt";

    static int _frame;
    static StringBuilder _log = new StringBuilder();

    public static string Execute()
    {
        _log = new StringBuilder();
        _frame = 0;

        Directory.CreateDirectory(Dir);

        if (!Application.isPlaying) return "NOT IN PLAY MODE";

        var head = new StringBuilder();
        head.AppendLine("=== Weapon play-mode capture ===");
        head.AppendLine("scene=" + SceneManager.GetActiveScene().name + " timeScale=" + Time.timeScale);
        head.AppendLine(DumpWeapon(false));
        head.AppendLine(DumpWeaponConfig());

        UnityEditor.EditorApplication.update -= Tick;
        UnityEditor.EditorApplication.update += Tick;

        File.WriteAllText(LogPath, _log.ToString());
        return head.ToString();
    }

    static void Tick()
    {
        _frame++;

        // Restart the level so the player is alive and the weapon is in its normal pose.
        if (_frame == 5)
        {
            var name = SceneManager.GetActiveScene().name;
            _log.AppendLine("reloading scene " + name);
            SceneManager.LoadScene(name, LoadSceneMode.Single);
        }

        if (_frame == 55)
        {
            _log.AppendLine("--- after reload ---");
            _log.AppendLine("scene=" + SceneManager.GetActiveScene().name + " timeScale=" + Time.timeScale);
            _log.AppendLine(DumpWeapon(true));
            Capture("PlayMode_Gameplay");
        }

        if (_frame == 75) SetMuzzleFlash(true);

        // HitscanWeapon clears the flash on its own Update, so hold it on across several frames
        // and grab a few candidates — one of them lands while it is still enabled.
        if (_frame >= 70 && _frame <= 92) SetMuzzleFlash(true);

        if (_frame == 74 || _frame == 80 || _frame == 86)
        {
            Capture("PlayMode_MuzzleFlash_" + _frame);
            _log.AppendLine("muzzleFlash active = " + IsMuzzleFlashActive());
        }

        if (_frame == 95)
        {
            SetMuzzleFlash(false);
            UnityEditor.EditorApplication.update -= Tick;
            _log.AppendLine("capture sequence finished");
            File.WriteAllText(LogPath, _log.ToString());
        }
    }

    static void Capture(string name)
    {
        var path = Path.GetFullPath(Dir + "/" + name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        _log.AppendLine("capture -> " + path);
    }

    static GameObject Find(string p)
    {
        var go = GameObject.Find(p);
        if (go != null) return go;
        // fall back to a manual walk
        var parts = p.Split('/');
        var all = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform cur = null;
        foreach (var r in all)
            if (r.name == parts[0]) { cur = r.transform; break; }
        if (cur == null) return null;
        for (int i = 1; i < parts.Length; i++)
        {
            Transform next = null;
            for (int c = 0; c < cur.childCount; c++)
                if (cur.GetChild(c).name == parts[i]) { next = cur.GetChild(c); break; }
            if (next == null) return null;
            cur = next;
        }
        return cur.gameObject;
    }

    static GameObject MuzzleFlashGo()
    {
        var root = Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == "MuzzleFlash") return t.gameObject;
        return null;
    }

    static bool IsMuzzleFlashActive()
    {
        var go = MuzzleFlashGo();
        return go != null && go.activeSelf;
    }

    static void SetMuzzleFlash(bool on)
    {
        var go = MuzzleFlashGo();
        if (go != null) go.SetActive(on);
    }

    static string DumpWeapon(bool verbose)
    {
        var sb = new StringBuilder();
        var root = Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
        if (root == null) return "WeaponRoot NOT FOUND";

        sb.AppendLine("WeaponRoot localPosition=" + root.transform.localPosition.ToString("F3") +
                      " worldPosition=" + root.transform.position.ToString("F3"));

        var rs = root.GetComponentsInChildren<Renderer>(true);
        int tris = 0;
        foreach (var r in rs)
        {
            var mf = r.GetComponent<MeshFilter>();
            int t = mf != null && mf.sharedMesh != null ? mf.sharedMesh.triangles.Length / 3 : 0;
            tris += t;
            if (verbose)
            {
                var mats = "";
                foreach (var m in r.sharedMaterials)
                    mats += (m == null ? "NULL" : m.name) + " ";
                sb.AppendLine(string.Format("  {0} active={1} tris={2} visible={3} shadow={4} mats={5}",
                    r.name, r.gameObject.activeSelf, t, r.isVisible, r.shadowCastingMode, mats.Trim()));
            }
        }
        sb.AppendLine("renderers=" + rs.Length + " triangles=" + tris);

        var mz = MuzzleFlashGo();
        sb.AppendLine("muzzleFlash = " + (mz == null ? "MISSING" : mz.transform.parent.name + "/" + mz.name +
                      " active=" + mz.activeSelf + " localPos=" + mz.transform.localPosition.ToString("F3")));
        return sb.ToString();
    }

    static string DumpWeaponConfig()
    {
        var sb = new StringBuilder();
        var root = Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
        if (root == null) return "no WeaponRoot";

        foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            var t = mb.GetType();
            if (!t.Name.Contains("Weapon")) continue;
            sb.AppendLine("component " + t.Name + " on " + mb.gameObject.name);
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object v;
                try { v = f.GetValue(mb); } catch { v = "<err>"; }
                string s;
                var uo = v as UnityEngine.Object;
                if (v == null) s = "null";
                else if (uo != null) s = uo.name + (uo is Component ? " (" + ((Component)uo).transform.name + ")" : "");
                else s = v.ToString();
                sb.AppendLine("  " + f.Name + " = " + s);
            }
        }
        return sb.ToString();
    }
}
