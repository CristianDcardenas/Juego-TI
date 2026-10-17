using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 — read-only inspection of the current player weapon visual hierarchy.
public static class InspectWeaponVisuals
{
    const string PrefabPath = "Assets/Game/Prefabs/Player/Player.prefab";
    const string Out = ".Aura/Automation/InspectWeaponVisuals.txt";

    static string F(float v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

    public static string Execute()
    {
        var sb = new StringBuilder();
        GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (root == null) return "ERROR: missing " + PrefabPath;

        sb.AppendLine("=== PLAYER PREFAB HIERARCHY ===");
        Dump(sb, root.transform, 0);

        sb.AppendLine();
        sb.AppendLine("=== MATERIALS REFERENCED ===");
        var mats = new List<string>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
                if (m != null) { string p = AssetDatabase.GetAssetPath(m); if (!mats.Contains(p)) mats.Add(p); }
        foreach (var p in mats) sb.AppendLine("  " + p);
        sb.AppendLine("  count=" + mats.Count);

        sb.AppendLine();
        sb.AppendLine("=== HITSCANWEAPON SERIALIZED FIELDS ===");
        foreach (var mb in root.GetComponents<MonoBehaviour>())
        {
            if (mb == null) continue;
            var so = new SerializedObject(mb);
            sb.AppendLine("  -- " + mb.GetType().Name);
            var it = so.GetIterator();
            bool enter = true;
            while (it.NextVisible(enter))
            {
                enter = false;
                if (it.depth > 0) continue;
                string val = "";
                switch (it.propertyType)
                {
                    case SerializedPropertyType.Float: val = it.floatValue.ToString("0.####", CultureInfo.InvariantCulture); break;
                    case SerializedPropertyType.Integer: val = it.intValue.ToString(); break;
                    case SerializedPropertyType.Boolean: val = it.boolValue.ToString(); break;
                    case SerializedPropertyType.String: val = "\"" + it.stringValue + "\""; break;
                    case SerializedPropertyType.ObjectReference:
                        val = it.objectReferenceValue == null ? "null"
                              : (AssetDatabase.GetAssetPath(it.objectReferenceValue) != ""
                                    ? AssetDatabase.GetAssetPath(it.objectReferenceValue)
                                    : it.objectReferenceValue.name + " [" + it.objectReferenceValue.GetType().Name + "]");
                        break;
                    case SerializedPropertyType.LayerMask: val = "mask=" + it.intValue; break;
                    case SerializedPropertyType.Vector3: val = it.vector3Value.ToString(); break;
                    default: val = "<" + it.propertyType + ">"; break;
                }
                sb.AppendLine("     " + it.name + " = " + val);
            }
        }

        File.WriteAllText(Out, sb.ToString());
        return sb.ToString();
    }

    static void Dump(StringBuilder sb, Transform t, int depth)
    {
        var mr = t.GetComponent<MeshRenderer>();
        var mf = t.GetComponent<MeshFilter>();
        string extra = "";
        if (mr != null)
        {
            extra = "  [MeshRenderer";
            if (mf != null && mf.sharedMesh != null)
                extra += " mesh=" + mf.sharedMesh.name + " verts=" + mf.sharedMesh.vertexCount +
                         " tris=" + (mf.sharedMesh.triangles.Length / 3);
            extra += " mats=";
            foreach (var m in mr.sharedMaterials) extra += (m != null ? m.name : "null") + ",";
            extra += " shadows=" + mr.shadowCastingMode + "]";
        }
        var lr = t.GetComponent<Light>();
        if (lr != null) extra += "  [Light " + lr.type + " intensity=" + F(lr.intensity) + " range=" + F(lr.range) + "]";
        if (t.GetComponent<ParticleSystem>() != null) extra += "  [ParticleSystem]";

        sb.AppendLine(new string(' ', depth * 2) + t.name +
                      "  pos=" + F(t.localPosition.x) + "," + F(t.localPosition.y) + "," + F(t.localPosition.z) +
                      " rot=" + F(t.localRotation.eulerAngles.x) + "," + F(t.localRotation.eulerAngles.y) + "," + F(t.localRotation.eulerAngles.z) +
                      " scale=" + F(t.localScale.x) + "," + F(t.localScale.y) + "," + F(t.localScale.z) +
                      (t.gameObject.activeSelf ? "" : " [inactive]") +
                      extra);

        for (int i = 0; i < t.childCount; i++) Dump(sb, t.GetChild(i), depth + 1);
    }
}
