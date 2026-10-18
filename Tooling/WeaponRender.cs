using System.IO;
using UnityEngine;

public static class WeaponRender
{
    const string Dir = ".Aura/Automation/WeaponVisual";

    public static string Execute()
    {
        Directory.CreateDirectory(Dir);
        var cam = Camera.main;
        var root = GameObject.Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
        if (cam == null || root == null) return "missing camera or WeaponRoot";

        var sb = new System.Text.StringBuilder();

        // 1) The real first-person gameplay view.
        Save(cam, 1600, 900, Dir + "/Gameplay_View.png", sb);

        // 2) A close product-style view of the same model, to judge geometry and materials.
        var rs = root.GetComponentsInChildren<Renderer>(true);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        Vector3 centre = b.center;

        var go = new GameObject("~WeaponInspectCam") { hideFlags = HideFlags.HideAndDontSave };
        var ic = go.AddComponent<Camera>();
        ic.fieldOfView = 30f;
        ic.nearClipPlane = .01f;
        ic.farClipPlane = 60f;
        ic.clearFlags = CameraClearFlags.SolidColor;
        ic.backgroundColor = new Color(.16f, .17f, .19f);
        ic.transform.position = centre + new Vector3(-.62f, .34f, -.70f).normalized * (b.size.magnitude * 2.15f);
        ic.transform.LookAt(centre);

        var key = new GameObject("~WeaponKey") { hideFlags = HideFlags.HideAndDontSave };
        var kl = key.AddComponent<Light>();
        kl.type = LightType.Directional;
        kl.intensity = 2.1f;
        kl.color = new Color(1f, .97f, .92f);
        key.transform.rotation = Quaternion.Euler(28f, 152f, 0f);

        var fill = new GameObject("~WeaponFill") { hideFlags = HideFlags.HideAndDontSave };
        var fl = fill.AddComponent<Light>();
        fl.type = LightType.Directional;
        fl.intensity = .85f;
        fl.color = new Color(.62f, .72f, .95f);
        fill.transform.rotation = Quaternion.Euler(12f, -46f, 0f);

        var rim = new GameObject("~WeaponRim") { hideFlags = HideFlags.HideAndDontSave };
        var rl = rim.AddComponent<Light>();
        rl.type = LightType.Directional;
        rl.intensity = 1.1f;
        rl.color = new Color(.85f, .90f, 1f);
        rim.transform.rotation = Quaternion.Euler(-14f, 16f, 0f);

        Save(ic, 1200, 800, Dir + "/Closeup_3Quarter.png", sb);

        // 3) Straight side-on view: the profile the player mostly sees.
        ic.transform.position = centre + Vector3.left * (b.size.magnitude * 2.05f);
        ic.transform.LookAt(centre);
        Save(ic, 1200, 800, Dir + "/Closeup_Left.png", sb);

        Object.DestroyImmediate(go); Object.DestroyImmediate(key);
        Object.DestroyImmediate(fill); Object.DestroyImmediate(rim);

        sb.AppendLine("bounds size = " + b.size);
        return sb.ToString();
    }

    static void Save(Camera camera, int w, int h, string path, System.Text.StringBuilder sb)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var prev = camera.targetTexture;
        camera.targetTexture = rt;
        camera.Render();
        camera.targetTexture = prev;

        var active = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = active;

        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        sb.AppendLine("wrote " + path);
    }
}
