using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using JuegoTI.Game;
using JuegoTI.World;

public static class CapturePlates02
{
    const string Dir = ".Aura/Automation/Phase7Level01EnemyShots2";
    const string Out = ".Aura/Automation/CapturePlates02.txt";
    const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";

    static string F(float v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

    static GameObject enemy;
    static Camera cam;
    static readonly List<GameObject> temp = new List<GameObject>();
    static readonly List<Light> savedLights = new List<Light>();
    static readonly List<bool> savedLightEnabled = new List<bool>();

    static RenderTexture MakeRT(int w, int h)
    {
        RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        rt.antiAliasing = 4;
        rt.Create();
        return rt;
    }

    static Color[] RenderAndRead(int w, int h)
    {
        RenderTexture rt = MakeRT(w, h);
        RenderTexture prev = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBAHalf, false, true);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        Color[] px = tex.GetPixels();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
        return px;
    }

    static int SavePng(Color[] linearPx, int w, int h, string path)
    {
        Texture2D outTex = new Texture2D(w, h, TextureFormat.RGB24, false, false);
        Color[] o = new Color[linearPx.Length];
        for (int i = 0; i < linearPx.Length; i++)
        {
            Color c = linearPx[i];
            o[i] = new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(c.r)),
                             Mathf.LinearToGammaSpace(Mathf.Clamp01(c.g)),
                             Mathf.LinearToGammaSpace(Mathf.Clamp01(c.b)), 1f);
        }
        outTex.SetPixels(o);
        outTex.Apply();
        byte[] bytes = outTex.EncodeToPNG();
        File.WriteAllBytes(path, bytes);
        UnityEngine.Object.DestroyImmediate(outTex);
        return bytes.Length;
    }

    static float MeanLuma(Color[] px)
    {
        double acc = 0;
        for (int i = 0; i < px.Length; i++)
        {
            float r = Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].r));
            float g = Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].g));
            float b = Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].b));
            acc += 0.2126f * r + 0.7152f * g + 0.0722f * b;
        }
        return (float)(acc / Mathf.Max(1, px.Length));
    }

    static int DiffCount(Color[] a, Color[] b, float thresh)
    {
        int n = 0;
        for (int i = 0; i < a.Length && i < b.Length; i++)
        {
            float dr = Mathf.Abs(a[i].r - b[i].r);
            float dg = Mathf.Abs(a[i].g - b[i].g);
            float db = Mathf.Abs(a[i].b - b[i].b);
            if (dr + dg + db > thresh) n++;
        }
        return n;
    }

    public static string Execute()
    {
        var sb = new StringBuilder();
        Directory.CreateDirectory(Dir);

        // ---------- remember render settings ----------
        AmbientMode ambMode = RenderSettings.ambientMode;
        Color ambLight = RenderSettings.ambientLight;
        bool fog = RenderSettings.fog;

        // ---------- collect + disable existing directional lights ----------
        foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (l.type != LightType.Directional) continue;
            savedLights.Add(l);
            savedLightEnabled.Add(l.enabled);
            l.enabled = false;
        }

        // ---------- instantiate the enemy ----------
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) return "MISSING PREFAB " + PrefabPath;
        enemy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        enemy.name = "__PlateEnemy";

        // hide any other enemy instances' renderers so the plate shows one creature
        var hidden = new List<Renderer>();
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (t == null || t.gameObject == enemy) continue;
            if (t.IsChildOf(enemy.transform)) continue;
            Component ec = null;
            foreach (var c in t.GetComponents<Component>())
                if (c != null && c.GetType().Name == "EnemyController") { ec = c; break; }
            if (ec == null) continue;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true)) { if (r.enabled) { r.enabled = false; hidden.Add(r); } }
        }

        // ---------- camera ----------
        GameObject camGo = new GameObject("__PlateCam");
        temp.Add(camGo);
        cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 200f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.055f, 0.056f, 0.062f, 1f);

        // ---------- studio lights ----------
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.60f, 0.585f, 0.565f);
        RenderSettings.fog = false;
        AddLight("__KeyL", new Vector3(34f, -42f, 0f), new Color(1f, 0.965f, 0.92f), 1.75f);
        AddLight("__FillL", new Vector3(9f, 138f, 0f), new Color(0.80f, 0.86f, 1f), 0.60f);
        AddLight("__RimL", new Vector3(58f, 200f, 0f), new Color(0.92f, 0.95f, 1f), 0.50f);
        AddLight("__BounceL", new Vector3(-72f, 10f, 0f), new Color(0.95f, 0.90f, 0.82f), 0.35f);

        // enemy placed far below the level so nothing occludes it
        enemy.transform.position = new Vector3(0f, -500f, 0f);
        enemy.transform.rotation = Quaternion.identity;

        int sw = 1080, sh = 1440;
        Vector3 target = enemy.transform.position + Vector3.up * 1.06f;
        float dist = 3.75f, elev = 6f;

        sb.AppendLine("=== STUDIO TURNAROUND (fov 40, " + sw + "x" + sh + ", d=" + F(dist) + " m, elev " + F(elev) + " deg) ===");
        string[] names = { "F01_Front.png", "F02_FrontThreeQuarter.png", "F03_Side.png", "F04_BackThreeQuarter.png", "F05_Back.png" };
        float[] azim = { 0f, 35f, 90f, 145f, 180f };
        for (int i = 0; i < names.Length; i++)
        {
            Vector3 dir = Quaternion.Euler(-elev, azim[i], 0f) * Vector3.forward;
            cam.transform.position = target + dir * dist;
            cam.transform.LookAt(target);
            Color[] px = RenderAndRead(sw, sh);
            int bytes = SavePng(px, sw, sh, Dir + "/" + names[i]);
            sb.AppendLine("  " + names[i].PadRight(26) + " azim=" + F(azim[i]) + "  meanLuma=" + F(MeanLuma(px)) + "  " + bytes + " B");
        }
        sb.AppendLine();

        // ---------- in-level gameplay distance plates ----------
        Vector3 spawn = new Vector3(0f, 0f, -2f);
        var spawnMarker = GameObject.Find("LevelRoot/FutureGameplayMarkers/EnemySpawns/EnemySpawn_1");
        if (spawnMarker != null) spawn = spawnMarker.transform.position;
        spawn.y = 0f;

        enemy.transform.position = spawn;
        enemy.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // faces the camera, as it would while charging

        RenderSettings.ambientMode = ambMode;
        RenderSettings.ambientLight = ambLight;
        RenderSettings.fog = fog;
        foreach (var g in temp) { }
        for (int i = 0; i < temp.Count; i++)
            if (temp[i].name.EndsWith("L")) UnityEngine.Object.DestroyImmediate(temp[i]);
        temp.Clear();

        foreach (var l in savedLights) l.enabled = true;

        cam.fieldOfView = 60f;
        cam.clearFlags = CameraClearFlags.Skybox;
        int iw = 1600, ih = 900;

        Vector3 look = spawn + Vector3.up * 1.12f;
        Vector3 camPos = spawn + new Vector3(0f, 1.65f, -9.0f);
        cam.transform.position = camPos;
        cam.transform.LookAt(look);

        sb.AppendLine("=== IN-LEVEL FPS PLATES (fov 60, " + iw + "x" + ih + ", camera " + camPos.ToString("0.###") + " -> enemy " + spawn.ToString("0.###") + ", distance " + F(Vector3.Distance(camPos, look)) + " m) ===");

        DayNightCycle cycle = null;
        foreach (var c in UnityEngine.Object.FindObjectsByType<DayNightCycle>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) { cycle = c; break; }
        if (cycle != null) cycle.SetClockSuspended(true);
        sb.AppendLine("  cycle=" + (cycle != null ? "found" : "MISSING") + "  session=" + (GameSession.Instance != null ? "found" : "MISSING"));

        string[] shots = { "F06_Level01_Day_FPS.png", "F07_Level01_Sunset_FPS.png", "F08_Level01_Night_FPS.png" };
        double[] times = { 540d, 1050d, 1260d };
        string[] labels = { "Day 09:00", "Sunset 17:30", "Night 21:00" };

        Color[] dayBase = null;
        for (int i = 0; i < shots.Length; i++)
        {
            if (GameSession.Instance != null) GameSession.Instance.AdvanceToAtLeast(times[i]);
            if (cycle != null) cycle.RefreshPresentation();
            DynamicGI.UpdateEnvironment();

            Color[] px = RenderAndRead(iw, ih);
            if (i == 0) dayBase = px;
            int bytes = SavePng(px, iw, ih, Dir + "/" + shots[i]);
            sb.AppendLine("  " + shots[i].PadRight(30) + " " + labels[i].PadRight(14) + " local=" + F((float)times[i]) +
                          "  meanLuma=" + F(MeanLuma(px)) + "  " + bytes + " B");
        }
        sb.AppendLine();

        // ---------- green line identification: A/B by material family ----------
        sb.AppendLine("=== GREEN LINE A/B (day frame) ===");
        string[] mats = { "Assets/Game/Materials/Phase7/P7_Foliage.mat", "Assets/Game/Materials/Phase7/P7_Distant.mat" };
        string[] matTags = { "P7_Foliage", "P7_Distant" };
        for (int m = 0; m < mats.Length; m++)
        {
            var off = new List<Renderer>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r.sharedMaterial == null) continue;
                string p = AssetDatabase.GetAssetPath(r.sharedMaterial);
                if (p != mats[m]) continue;
                r.enabled = false;
                off.Add(r);
            }
            Color[] px = RenderAndRead(iw, ih);
            int diff = DiffCount(dayBase, px, 0.02f);
            int bytes = SavePng(px, iw, ih, Dir + "/_diag_no_" + matTags[m] + ".png");
            sb.AppendLine("  disable " + matTags[m].PadRight(12) + " renderers=" + off.Count.ToString().PadRight(4) +
                          " changedPixels=" + diff + "  " + bytes + " B");
            foreach (var r in off) r.enabled = true;
        }

        // ---------- cleanup ----------
        foreach (var r in hidden) r.enabled = true;
        foreach (var l2 in savedLights) l2.enabled = true;
        savedLights.Clear(); savedLightEnabled.Clear();

        GameObject enemyGo = enemy;
        UnityEngine.Object.DestroyImmediate(enemyGo);
        foreach (var g in temp) if (g != null) UnityEngine.Object.DestroyImmediate(g);
        temp.Clear();

        RenderSettings.ambientMode = ambMode;
        RenderSettings.ambientLight = ambLight;
        RenderSettings.fog = fog;
        if (cycle != null) cycle.SetClockSuspended(false);

        sb.AppendLine();
        sb.AppendLine("=== CLEANUP ===");
        sb.AppendLine("  temp enemy destroyed=" + (enemyGo == null));
        sb.AppendLine("  ambient restored mode=" + RenderSettings.ambientMode + " light=" + RenderSettings.ambientLight);
        sb.AppendLine("  directional lights restored=" + (savedLights.Count == 0));
        sb.AppendLine("  scene saved: NO (edit-mode only, temp objects removed)");

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[CapturePlates02] done");
        return sb.ToString();
    }

    static void AddLight(string name, Vector3 euler, Color color, float intensity)
    {
        GameObject go = new GameObject(name);
        temp.Add(go);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        go.transform.rotation = Quaternion.Euler(euler);
    }
}
