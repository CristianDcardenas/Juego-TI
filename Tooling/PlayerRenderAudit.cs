using System.Text;
using UnityEngine;

// Lists every renderer under the Player hierarchy so any leftover/stray geometry that
// could be drawing over the weapon (e.g. old graybox cubes) becomes visible.
public static class PlayerRenderAudit
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        var player = GameObject.Find("LevelRoot/Player");
        if (player == null) return "Player NOT FOUND";

        var rs = player.GetComponentsInChildren<Renderer>(true);
        sb.AppendLine("renderers under Player = " + rs.Length);

        foreach (var r in rs)
        {
            string path = r.name;
            var t = r.transform;
            while (t.parent != null && t.parent != player.transform) { t = t.parent; path = t.name + "/" + path; }

            var mats = "";
            foreach (var m in r.sharedMaterials)
                mats += (m == null ? "NULL" : m.name + "[" + m.shader.name + "]") + " ";

            sb.AppendLine(string.Format("{0} | active={1} visible={2} tris={3} mats={4}",
                path, r.gameObject.activeInHierarchy, r.isVisible,
                r is MeshRenderer && r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null
                    ? (r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3).ToString() : "-",
                mats.Trim()));
        }

        sb.AppendLine();
        sb.AppendLine("--- duplicate WeaponRoots / stray weapon objects ---");
        foreach (var t in player.GetComponentsInChildren<Transform>(true))
            if (t.name.ToLower().Contains("weapon") || t.name.ToLower().Contains("rifle") || t.name.ToLower().Contains("pistol") || t.name.ToLower().Contains("gun"))
                sb.AppendLine("  " + t.name + " (children=" + t.childCount + ") mat=" +
                    (t.GetComponent<Renderer>() != null && t.GetComponent<Renderer>().sharedMaterial != null
                        ? t.GetComponent<Renderer>().sharedMaterial.name : "-") +
                    " tris=" + (t.GetComponent<MeshFilter>() != null && t.GetComponent<MeshFilter>().sharedMesh != null
                        ? (t.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3).ToString() : "-"));

        return sb.ToString();
    }
}
