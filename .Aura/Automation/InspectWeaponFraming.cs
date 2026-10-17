using System;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Phase 7 — camera/FOV + current weapon screen coverage, read only.
public static class InspectWeaponFraming
{
    const string PrefabPath = "Assets/Game/Prefabs/Player/Player.prefab";

    public static string Execute()
    {
        var sb = new StringBuilder();
        GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (root == null) return "ERROR: missing prefab";

        Camera cam = root.GetComponentInChildren<Camera>(true);
        if (cam == null) return "ERROR: no camera in prefab";
        sb.AppendLine("camera " + cam.name + " fov=" + F(cam.fieldOfView) + " near=" + F(cam.nearClipPlane) +
                      " far=" + F(cam.farClipPlane) + " aspect(default)=" + F(cam.aspect));

        var data = cam.GetUniversalAdditionalCameraData();
        sb.AppendLine("  postProcessing=" + data.renderPostProcessing + " antialiasing=" + data.antialiasing +
                      " renderShadows=" + data.renderShadows);

        Transform weapon = cam.transform.Find("WeaponRoot");
        sb.AppendLine("WeaponRoot local pos=" + weapon.localPosition.ToString() + " rot=" + weapon.localRotation.eulerAngles.ToString());
        sb.AppendLine();

        float fovV = cam.fieldOfView;
        float aspect = 16f / 9f;
        float tanV = Mathf.Tan(fovV * 0.5f * Mathf.Deg2Rad);
        float tanH = tanV * aspect;
        sb.AppendLine("assuming " + aspect.ToString("F3", CultureInfo.InvariantCulture) + " aspect -> halfV " + F(tanV) + " halfH " + F(tanH));

        foreach (Transform t in weapon.GetComponentsInChildren<Transform>(true))
        {
            var mr = t.GetComponent<MeshRenderer>();
            var mf = t.GetComponent<MeshFilter>();
            if (mr == null || mf == null || mf.sharedMesh == null) continue;

            Bounds b = mf.sharedMesh.bounds;
            Vector3 wc = t.TransformPoint(b.center);
            Vector3 halfW = t.TransformPoint(b.center + b.extents) - wc;
            // local-to-camera space
            Vector3 local = cam.transform.InverseTransformPoint(wc);
            Vector3 localHalf = cam.transform.InverseTransformVector(t.TransformVector(b.extents));
            float zMin = local.z - Mathf.Abs(localHalf.z);
            float zMax = local.z + Mathf.Abs(localHalf.z);
            float xMin = local.x - Mathf.Abs(localHalf.x);
            float xMax = local.x + Mathf.Abs(localHalf.x);
            float yMin = local.y - Mathf.Abs(localHalf.y);
            float yMax = local.y + Mathf.Abs(localHalf.y);

            sb.AppendLine("  " + t.name.PadRight(16) +
                          " camZ " + F(zMin) + ".." + F(zMax) +
                          " camX " + F(xMin) + ".." + F(xMax) +
                          " camY " + F(yMin) + ".." + F(yMax));

            if (zMax > 0.01f)
            {
                float zn = Mathf.Max(zMin, 0.05f);
                float sxMin = xMin / (zn * tanH), sxMax = xMax / (zMax * tanH);
                float syMin = yMin / (zn * tanV), syMax = yMax / (zMax * tanV);
                sb.AppendLine("      approx screen NDC x " + F(sxMin) + ".." + F(sxMax) + "  y " + F(syMin) + ".." + F(syMax) +
                              "   (|1| = screen edge)");
            }
        }

        return sb.ToString();
    }

    static string F(float v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }
}
