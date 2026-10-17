using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Phase 7 preview: renders every generated mesh to a contact sheet so the geometry can be judged
// before it is baked into either gameplay scene.
//
// Everything happens in a throwaway additive scene that is created and closed inside this call, so
// the open gameplay scene is never modified, dirtied or saved. Each mesh is normalised to a common
// cell size so wildly different props (a 66 m bank vs a 3 cm rune bar) can be compared at once, and
// the camera is framed from the real union of the placed renderers rather than a guess.
public static class Phase7MeshPreview
{
    const string MeshFolder = "Assets/Game/Models/Phase7";
    const string OutDir = ".Aura/Automation/Phase7Screenshots";
    const int Cols = 7;
    const float Cell = 1.35f;   // world size the largest mesh dimension is normalised to
    const float Gap = 1.45f;    // cell pitch as a multiple of Cell
    const float ZOffset = -5000f; // grid is parked far outside any loaded scene's geometry
    const float CamBack = 80f;

    public static string Execute()
    {
        Directory.CreateDirectory(OutDir);

        var paths = new List<string>();
        foreach (var g in AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }))
            paths.Add(AssetDatabase.GUIDToAssetPath(g));
        paths.Sort(System.StringComparer.Ordinal);

        Scene previous = SceneManager.GetActiveScene();
        Scene preview = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(preview);

        var report = new StringBuilder();
        var cleanup = new List<Object>();

        try
        {
            var litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (litShader == null) litShader = Shader.Find("Standard");
            var mat = new Material(litShader);
            mat.SetColor("_BaseColor", new Color(.74f, .74f, .76f));
            mat.SetFloat("_Smoothness", .12f);
            mat.SetFloat("_Metallic", 0f);
            cleanup.Add(mat);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.30f, .33f, .38f);

            var lightGo = new GameObject("PreviewSun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, .96f, .90f);
            light.intensity = 1.35f;
            lightGo.transform.rotation = Quaternion.Euler(35f, 205f, 0f);

            int rows = Mathf.CeilToInt(paths.Count / (float)Cols);
            float pitch = Cell * Gap;
            var all = new List<Renderer>();
            int placed = 0;

            for (int i = 0; i < paths.Count; i++)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(paths[i]);
                if (mesh == null) continue;

                var go = new GameObject(mesh.name);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                all.Add(mr);

                Vector3 size = mesh.bounds.size;
                float ext = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                go.transform.localScale = Vector3.one * (ext > 1e-5f ? Cell / ext : 1f);

                int cx = i % Cols, cy = i / Cols;
                go.transform.position = new Vector3(
                    (cx - (Cols - 1) * .5f) * pitch,
                    ((rows - 1) * .5f - cy) * pitch,
                    ZOffset);

                placed++;
                report.AppendLine((i + 1).ToString("00") + "  " + mesh.name.PadRight(26) + " " + size.ToString("F3"));
            }

            // Frame the camera from the real union of everything placed, then re-derive ortho size.
            var union = all[0].bounds;
            for (int i = 1; i < all.Count; i++) union.Encapsulate(all[i].bounds);

            var camGo = new GameObject("PreviewCam");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.transform.position = new Vector3(union.center.x, union.center.y, ZOffset - CamBack);
            cam.transform.rotation = Quaternion.identity;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = CamBack * 2f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.09f, .10f, .12f);

            const int W = 1600, H = 1100;
            float aspect = (float)W / H;
            cam.orthographicSize = Mathf.Max(union.extents.y, union.extents.x / aspect) * 1.04f;

            string path1 = OutDir + "/Phase7_MeshSheet.png";
            Capture(cam, W, H, path1);

            lightGo.transform.rotation = Quaternion.Euler(4f, 258f, 0f);
            light.intensity = 1.7f;
            RenderSettings.ambientLight = new Color(.13f, .14f, .17f);
            Capture(cam, W, H, OutDir + "/Phase7_MeshSheet_Raking.png");

            report.AppendLine();
            report.AppendLine("--- largest rendered bounds ---");
            all.Sort((a, b) => b.bounds.size.magnitude.CompareTo(a.bounds.size.magnitude));
            for (int i = 0; i < Mathf.Min(6, all.Count); i++)
                report.AppendLine("  " + all[i].name.PadRight(26) + " world " + all[i].bounds.size.ToString("F3") + "  centre " + all[i].bounds.center.ToString("F3"));

            report.AppendLine();
            report.AppendLine("placed        : " + placed + " in " + Cols + " x " + rows);
            report.AppendLine("render extent : " + union.size.ToString("F3"));
            report.AppendLine("ortho size    : " + cam.orthographicSize.ToString("F3"));
            report.AppendLine("sheets        : " + path1 + " , " + OutDir + "/Phase7_MeshSheet_Raking.png");
        }
        finally
        {
            foreach (var o in cleanup) if (o != null) Object.DestroyImmediate(o);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(preview, true);
        }

        string text = report.ToString();
        File.WriteAllText(".Aura/Automation/Phase7MeshSheetOrder.txt", text);
        return text;
    }

    static void Capture(Camera cam, int w, int h, string path)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();

        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;

        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
    }
}
