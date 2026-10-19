using System.Text;
using UnityEngine;

public static class WeaponProbe
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        var cam = Camera.main;
        if (cam == null) return "no main camera";
        sb.AppendLine("CAM name=" + cam.name + " fov=" + cam.fieldOfView + " near=" + cam.nearClipPlane + " aspect=" + cam.aspect + " worldPos=" + cam.transform.position);
        sb.AppendLine("Unity=" + Application.unityVersion);

        var go = GameObject.Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
        if (go == null) return sb.ToString() + "WeaponRoot NOT FOUND";
        sb.AppendLine("WeaponRoot lp=" + go.transform.localPosition + " ls=" + go.transform.localScale);

        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var b = r.bounds;
            float minX = 9f, minY = 9f, maxX = -9f, maxY = -9f;
            bool near = false;
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + new Vector3(((i & 1) == 0 ? -1f : 1f) * b.extents.x,
                                               ((i & 2) == 0 ? -1f : 1f) * b.extents.y,
                                               ((i & 4) == 0 ? -1f : 1f) * b.extents.z);
                var vp = cam.WorldToViewportPoint(c);
                if (vp.z < cam.nearClipPlane) near = true;
                if (vp.x < minX) minX = vp.x; if (vp.x > maxX) maxX = vp.x;
                if (vp.y < minY) minY = vp.y; if (vp.y > maxY) maxY = vp.y;
            }
            var mf = r.GetComponent<MeshFilter>();
            string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " v=" + mf.sharedMesh.vertexCount : "?";
            string mats = "";
            foreach (var m in r.sharedMaterials)
                mats += (m == null ? "NULL" : m.name + "[" + m.shader.name + "]") + " ";
            sb.AppendLine(string.Format("{0} active={1} mesh={2} lp={3} ls={4} vpX[{5:F3},{6:F3}] vpY[{7:F3},{8:F3}] clippedByNear={9} mats={10}",
                r.name, r.gameObject.activeInHierarchy, mesh, r.transform.localPosition, r.transform.localScale,
                minX, maxX, minY, maxY, near, mats));
        }

        var camT = cam.transform;
        foreach (var w in new[] { new Vector3(0f, 0f, -0.33f), new Vector3(0f, 0f, 0.415f), new Vector3(0f, -0.17f, -0.07f), new Vector3(0f, 0.1075f, 0.29f) })
        {
            var wp = go.transform.TransformPoint(w);
            var vp = cam.WorldToViewportPoint(wp);
            sb.AppendLine("local " + w + " -> vp " + vp.ToString("F3"));
        }
        return sb.ToString();
    }
}
