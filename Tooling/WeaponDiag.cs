using System;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

// Read-only diagnosis: why does the weapon read as a flat, uniform silhouette?
// Checks mesh normals, material surface/emission values and the scene's ambient + sun setup.
public static class WeaponDiag
{
    public static string Execute()
    {
        var sb = new StringBuilder();

        sb.AppendLine("=== ambient / lighting ===");
        sb.AppendLine("ambientMode = " + RenderSettings.ambientMode);
        sb.AppendLine("ambientLight = " + RenderSettings.ambientLight.ToString("F3"));
        sb.AppendLine("ambientSkyColor = " + RenderSettings.ambientSkyColor.ToString("F3"));
        sb.AppendLine("ambientEquatorColor = " + RenderSettings.ambientEquatorColor.ToString("F3"));
        sb.AppendLine("ambientGroundColor = " + RenderSettings.ambientGroundColor.ToString("F3"));
        sb.AppendLine("ambientIntensity = " + RenderSettings.ambientIntensity.ToString("F3"));

        var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach (var l in lights)
        {
            sb.AppendLine(string.Format("light {0} type={1} intensity={2:F2} color={3} cullingMask=0x{4:X} shadows={5} enabled={6}",
                l.name, l.type, l.intensity, l.color.ToString("F3"), l.cullingMask, l.shadows, l.enabled));
        }

        sb.AppendLine();
        sb.AppendLine("=== weapon meshes ===");
        var root = GameObject.Find("LevelRoot/Player/CameraRoot/MainCamera/WeaponRoot");
        if (root == null) return sb.ToString() + "WeaponRoot NOT FOUND";

        sb.AppendLine("weapon layer = " + root.layer + " (" + LayerMask.LayerToName(root.layer) + ")");

        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh;
            if (m == null) { sb.AppendLine(mf.name + " NO MESH"); continue; }

            var n = m.normals;
            string sample = "";
            int zero = 0;
            for (int i = 0; i < n.Length; i++)
            {
                if (n[i].sqrMagnitude < 0.01f) zero++;
                if (i < 4) sample += n[i].ToString("F2") + " ";
            }
            sb.AppendLine(string.Format("{0}: verts={1} normals={2} zeroNormals={3} tangents={4} uvs={5} bounds={6} first={7}",
                mf.name, m.vertexCount, n.Length, zero, m.tangents.Length, m.uv.Length, m.bounds.size.ToString("F3"), sample));
        }

        sb.AppendLine();
        sb.AppendLine("=== materials ===");
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var mat in r.sharedMaterials)
            {
                if (mat == null) { sb.AppendLine(r.name + " NULL MATERIAL"); continue; }
                sb.AppendLine(string.Format(
                    "{0} on {1}: shader={2} base={3} emis={4} metaspec={5} emisKeyword={6}",
                    mat.name, r.name, mat.shader.name,
                    mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor").ToString("F3") : "-",
                    mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor").ToString("F3") : "-",
                    mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic").ToString("F2") + "/" +
                        (mat.HasProperty("_Smoothness") ? mat.GetFloat("_Smoothness").ToString("F2") : "-") : "-",
                    mat.IsKeywordEnabled("_EMISSION")));
                break; // one line per renderer is enough
            }
        }

        return sb.ToString();
    }
}
