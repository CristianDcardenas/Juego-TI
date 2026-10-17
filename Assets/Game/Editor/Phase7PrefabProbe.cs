using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// READ-ONLY: dumps the replaceable visual hierarchy of the enemy and player prefabs so the Phase 7
// rebuild is reversible (exact mesh, material, local transform of every visual child).
public static class Phase7PrefabProbe
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string V(Vector3 v) => v.x.ToString("0.#####", Inv) + " " + v.y.ToString("0.#####", Inv) + " " + v.z.ToString("0.#####", Inv);

    public static string Execute()
    {
        var sb = new StringBuilder();
        Dump(sb, "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab");
        Dump(sb, "Assets/Game/Prefabs/Player/Player.prefab");
        string outPath = Path.Combine(Application.dataPath, "../.Aura/Automation/Phase7PrefabProbe.txt");
        File.WriteAllText(outPath, sb.ToString());
        return "wrote " + outPath;
    }

    static void Dump(StringBuilder sb, string path)
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (root == null) { sb.AppendLine("MISSING PREFAB " + path); return; }
        sb.AppendLine("=== " + path + " ===");
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            var mf = t.GetComponent<MeshFilter>();
            var mr = t.GetComponent<MeshRenderer>();
            sb.Append("  ").Append(Rel(t, root.transform));
            sb.Append("  active=").Append(t.gameObject.activeSelf);
            sb.Append("  localPos=").Append(V(t.localPosition));
            sb.Append("  localRot=").Append(V(t.localEulerAngles));
            sb.Append("  localScale=").Append(V(t.localScale));
            if (mf != null) sb.Append("  mesh=").Append(mf.sharedMesh == null ? "NULL" : AssetDatabase.GetAssetPath(mf.sharedMesh));
            if (mr != null)
            {
                sb.Append("  mat=");
                foreach (var m in mr.sharedMaterials)
                    sb.Append(m == null ? "null" : AssetDatabase.GetAssetPath(m)).Append(',');
                sb.Append("  shadows=").Append(mr.shadowCastingMode).Append(" recv=").Append(mr.receiveShadows);
            }
            var comps = t.GetComponents<Component>();
            if (comps.Length > 2)
            {
                sb.Append("  comps=[");
                foreach (var c in comps) if (c != null) sb.Append(c.GetType().Name).Append(' ');
                sb.Append(']');
            }
            sb.AppendLine();
        }
    }

    static string Rel(Transform t, Transform root)
    {
        var s = t.name;
        var p = t.parent;
        while (p != null && p != root) { s = p.name + "/" + s; p = p.parent; }
        return s;
    }
}
