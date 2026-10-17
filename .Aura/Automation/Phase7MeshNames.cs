using System.Text;
using UnityEditor;
using UnityEngine;

public static class Phase7MeshNames
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        foreach (string path in new[] { "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab", "Assets/Game/Prefabs/Player/Player.prefab" })
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            sb.AppendLine("=== " + path);
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                string dims = "";
                var mr = mf.GetComponent<Renderer>();
                if (mesh != null)
                {
                    var b = mesh.bounds;
                    dims = " size=" + b.size.ToString("0.###") + " center=" + b.center.ToString("0.###");
                }
                sb.AppendLine("  " + mf.name
                    + "  mesh=" + (mesh == null ? "NULL" : mesh.name)
                    + dims
                    + "  worldSize=" + (mr == null ? "-" : mr.bounds.size.ToString("0.###")));
            }
        }
        return sb.ToString();
    }
}
