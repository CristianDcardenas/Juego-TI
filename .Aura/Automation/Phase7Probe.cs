using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// READ-ONLY probe. Dumps the visual + collider structure of the active scene so Phase 7
// can be planned without guessing. Writes .Aura/Automation/Phase7Probe_<scene>.txt
public static class Phase7Probe
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static string V(Vector3 v) => v.x.ToString("0.###", Inv) + "," + v.y.ToString("0.###", Inv) + "," + v.z.ToString("0.###", Inv);

    public static string DirtyCheck()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            sb.Append(s.name).Append(" dirty=").Append(s.isDirty).Append(" path=").Append(s.path).AppendLine();
        }
        sb.Append("activePath=").Append(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
        return sb.ToString();
    }

    public static string Execute()
    {
        var sb = new StringBuilder();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        sb.AppendLine("SCENE " + scene.name + "  path=" + scene.path);
        sb.AppendLine("roots=" + scene.GetRootGameObjects().Length);

        int meshColliders = 0, colliders = 0, renderers = 0;

        foreach (var go in scene.GetRootGameObjects())
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                var g = t.gameObject;
                var cols = g.GetComponents<Collider>();
                var mf = g.GetComponent<MeshFilter>();
                var mr = g.GetComponent<MeshRenderer>();
                var hasSomething = cols.Length > 0 || mf != null || mr != null;
                if (!hasSomething) continue;

                if (mr != null) renderers++;
                sb.Append("OBJ ").Append(PathOf(t)).Append("  active=").Append(g.activeSelf);
                sb.Append("  layer=").Append(g.layer).Append("(").Append(LayerMask.LayerToName(g.layer)).Append(")");
                sb.Append("  tag=").Append(g.tag);
                sb.Append("  pos=").Append(V(t.position)).Append(" rot=").Append(V(t.eulerAngles)).Append(" scale=").Append(V(t.lossyScale));
                if (mf != null && mf.sharedMesh != null)
                    sb.Append("  mesh=").Append(mf.sharedMesh.name).Append(" verts=").Append(mf.sharedMesh.vertexCount);
                if (mr != null)
                {
                    sb.Append("  mats=[");
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        sb.Append(mats[i] == null ? "null" : AssetDatabase.GetAssetPath(mats[i]));
                        if (i < mats.Length - 1) sb.Append(" | ");
                    }
                    sb.Append("]  shadows=").Append(mr.shadowCastingMode);
                    sb.Append(" recv=").Append(mr.receiveShadows);
                }
                foreach (var c in cols)
                {
                    colliders++;
                    var mc = c as MeshCollider;
                    if (mc != null) meshColliders++;
                    sb.Append("  col=").Append(c.GetType().Name).Append("(");
                    if (mc != null) sb.Append("mesh=").Append(mc.sharedMesh == null ? "NULL" : mc.sharedMesh.name).Append(" convex=").Append(mc.convex);
                    var bc = c as BoxCollider; if (bc != null) sb.Append("size=").Append(V(bc.size)).Append(" center=").Append(V(bc.center));
                    var cc = c as CapsuleCollider; if (cc != null) sb.Append("r=").Append(cc.radius.ToString("0.###", Inv)).Append(" h=").Append(cc.height.ToString("0.###", Inv)).Append(" center=").Append(V(cc.center));
                    var sc = c as SphereCollider; if (sc != null) sb.Append("r=").Append(sc.radius.ToString("0.###", Inv));
                    sb.Append(" trigger=").Append(c.isTrigger).Append(")");
                }
                sb.AppendLine();
            }
        }

        sb.AppendLine("SUMMARY renderers=" + renderers + " colliders=" + colliders + " meshColliders=" + meshColliders);

        // Extents of the ground plane + the wall/boundary heights
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r.gameObject.scene != scene) continue;
            var b = r.bounds;
            if (b.size.x > 20f || b.size.z > 20f)
                sb.AppendLine("BIG " + PathOf(r.transform) + " center=" + V(b.center) + " size=" + V(b.size));
        }

        // Lighting / volume / render settings
        var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(l => l.gameObject.scene == scene).ToArray();
        foreach (var l in lights)
            sb.AppendLine("LIGHT " + PathOf(l.transform) + " type=" + l.type + " color=" + l.color + " intensity=" + l.intensity.ToString("0.###", Inv)
                + " shadows=" + l.shadows + " rot=" + V(l.transform.eulerAngles) + " range=" + l.range.ToString("0.###", Inv) + " enabled=" + l.enabled);

        foreach (var v in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (v.gameObject.scene != scene) continue;
            sb.AppendLine("VOLUME " + PathOf(v.transform) + " profile=" + (v.sharedProfile == null ? "NULL" : AssetDatabase.GetAssetPath(v.sharedProfile)) + " weight=" + v.weight.ToString("0.###", Inv));
            if (v.sharedProfile != null)
                foreach (var comp in v.sharedProfile.components)
                    sb.AppendLine("   EFFECT " + comp.GetType().Name + " active=" + comp.active);
        }

        sb.AppendLine("RENDER fog=" + UnityEngine.RenderSettings.fog + " color=" + UnityEngine.RenderSettings.fogColor + " mode=" + UnityEngine.RenderSettings.fogMode
            + " density=" + UnityEngine.RenderSettings.fogDensity.ToString("0.####", Inv) + " linear=" + UnityEngine.RenderSettings.fogStartDistance + ".." + UnityEngine.RenderSettings.fogEndDistance
            + " ambientMode=" + UnityEngine.RenderSettings.ambientMode + " sky=" + UnityEngine.RenderSettings.ambientSkyColor + " eq=" + UnityEngine.RenderSettings.ambientEquatorColor + " gnd=" + UnityEngine.RenderSettings.ambientGroundColor
            + " skybox=" + (UnityEngine.RenderSettings.skybox == null ? "NULL" : AssetDatabase.GetAssetPath(UnityEngine.RenderSettings.skybox)));

        // Materials in the project
        sb.AppendLine("--- MATERIALS ---");
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Game" }))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) continue;
            var kw = string.Join(",", m.shaderKeywords);
            sb.Append(p).Append("  shader=").Append(m.shader.name).Append("  kw=[").Append(kw).Append("]");
            if (m.HasProperty("_BaseColor")) sb.Append("  base=").Append(m.GetColor("_BaseColor"));
            if (m.HasProperty("_Color")) sb.Append("  color=").Append(m.GetColor("_Color"));
            if (m.HasProperty("_EmissionColor")) sb.Append("  emis=").Append(m.GetColor("_EmissionColor"));
            if (m.HasProperty("_Smoothness")) sb.Append("  smooth=").Append(m.GetFloat("_Smoothness").ToString("0.###", Inv));
            if (m.HasProperty("_Metallic")) sb.Append("  metal=").Append(m.GetFloat("_Metallic").ToString("0.###", Inv));
            if (m.HasProperty("_BaseMap")) { var t = m.GetTexture("_BaseMap"); sb.Append("  map=").Append(t == null ? "null" : AssetDatabase.GetAssetPath(t)); }
            sb.AppendLine();
        }

        sb.AppendLine("--- MESH ASSETS ---");
        foreach (var g in AssetDatabase.FindAssets("t:Mesh", new[] { "Assets/Game" }))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (m != null) sb.AppendLine(p + " verts=" + m.vertexCount + " tris=" + m.triangles.Length / 3 + " bounds=" + m.bounds.size);
        }

        var outPath = Path.Combine(Application.dataPath, "../.Aura/Automation/Phase7Probe_" + scene.name + ".txt");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        File.WriteAllText(outPath, sb.ToString());
        return "wrote " + Path.GetFullPath(outPath) + " (" + sb.Length + " chars)";
    }

    static string PathOf(Transform t)
    {
        var s = t.name;
        var p = t.parent;
        while (p != null) { s = p.name + "/" + s; p = p.parent; }
        return s;
    }
}
