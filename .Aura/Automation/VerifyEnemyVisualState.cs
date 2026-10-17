using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 - structural verification after the material rebuild.
//
// The materials were rebuilt by cloning the project's working URP material and writing the result over the
// existing files, keeping their .meta files so every GUID stayed put. This confirms that outcome from the
// asset side: the prefab still points at the same four material assets, the keyword now survives on disk,
// the gameplay root and its collider / agent are untouched, the mesh budget is unchanged, the enemy config
// values are unchanged, and Level02's own prefab and materials were not disturbed.
public static class VerifyEnemyVisualState
{
    private const string Prefab = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string Level02Prefab = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
    private const string Config = "Assets/Game/Config/EnemyConfig_BasicEnemy.asset";
    private const string StatusFile = ".Aura/Automation/VerifyEnemyVisualState.txt";

    private static readonly StringBuilder Log = new StringBuilder();

    public static string Execute()
    {
        Log.AppendLine("Phase 7 - enemy visual state verification (after the material rebuild)");
        Log.AppendLine();

        Materials();
        PrefabChecks();
        ConfigDump();
        Level02Checks();

        string text = Log.ToString();
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), text);
        return text;
    }

    private static void Materials()
    {
        Log.AppendLine("--- materials");
        string[] paths =
        {
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat",
            "Assets/Game/Materials/Enemy_GrayboxBody.mat",
            "Assets/Game/Materials/Enemy_GrayboxAccent.mat"
        };

        for (int i = 0; i < paths.Length; i++)
        {
            string path = paths[i];
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { Log.AppendLine("  " + Path.GetFileName(path) + " : MISSING"); continue; }
            string guid;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out guid, out long localId);
            Log.AppendLine("  " + Path.GetFileName(path));
            Log.AppendLine("    guid " + guid + "  shader " + (m.shader == null ? "<null>" : m.shader.name));
            Log.AppendLine("    base " + Col(m.GetColor("_BaseColor")) +
                           "  emission " + Col(m.GetColor("_EmissionColor")) +
                           "  smoothness " + F2(m.GetFloat("_Smoothness")));
            Log.AppendLine("    memory _EMISSION " + (m.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF") +
                           "   disk " + DiskKeyword(path));
        }
        Log.AppendLine();
    }

    private static void PrefabChecks()
    {
        Log.AppendLine("--- " + Prefab);
        GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (root == null) { Log.AppendLine("  MISSING"); return; }

        string prefabGuid;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(root, out prefabGuid, out long rootLocalId);
        Log.AppendLine("  guid " + prefabGuid);

        Component[] rootComponents = root.GetComponents<Component>();
        Log.AppendLine("  root components: " + rootComponents.Length);
        for (int i = 0; i < rootComponents.Length; i++)
            Log.AppendLine("    " + (rootComponents[i] == null ? "<missing script>" : rootComponents[i].GetType().Name));

        CapsuleCollider capsule = root.GetComponent<CapsuleCollider>();
        Log.AppendLine("  capsule: " + (capsule == null ? "<none>" :
            "r " + F2(capsule.radius) + " h " + F2(capsule.height) + " c " + V(capsule.center)));
        Log.AppendLine("  colliders total   : " + root.GetComponentsInChildren<Collider>(true).Length);

        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        int nonRoot = 0;
        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i].transform != root.transform) nonRoot++;
        Log.AppendLine("  colliders off root: " + nonRoot);
        Log.AppendLine("  rigidbodies       : " + root.GetComponentsInChildren<Rigidbody>(true).Length);
        Log.AppendLine("  navmesh agents    : " + root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true).Length);

        Transform visual = root.transform.Find("Visual");
        if (visual == null) { Log.AppendLine("  Visual node MISSING"); return; }
        Log.AppendLine("  visual children   : " + visual.childCount);

        int tris = 0, verts = 0, renderers = 0, scripts = 0;
        for (int i = 0; i < visual.childCount; i++)
        {
            Transform child = visual.GetChild(i);
            MeshFilter filter = child.GetComponent<MeshFilter>();
            MeshRenderer renderer = child.GetComponent<MeshRenderer>();
            MonoBehaviour[] behaviours = child.GetComponents<MonoBehaviour>();
            scripts += behaviours.Length;
            Mesh mesh = filter == null ? null : filter.sharedMesh;
            if (mesh != null) { tris += mesh.triangles.Length / 3; verts += mesh.vertexCount; }
            if (renderer != null)
            {
                renderers++;
                Material shared = renderer.sharedMaterial;
                string path = shared == null ? "<none>" : AssetDatabase.GetAssetPath(shared);
                Log.AppendLine("    " + child.name.PadRight(12) + " tris " + (mesh == null ? 0 : mesh.triangles.Length / 3) +
                               " v " + (mesh == null ? 0 : mesh.vertexCount) +
                               "  mesh " + (mesh == null ? "<none>" : mesh.name) +
                               "  mat " + (shared == null ? "<none>" : shared.name) +
                               "  path " + path);
            }
        }
        Log.AppendLine("  totals            : " + renderers + " renderers, " + tris + " tris, " + verts + " verts, " +
                       scripts + " scripts on visual children");
        Log.AppendLine();
    }

    private static void ConfigDump()
    {
        Log.AppendLine("--- " + Config);
        UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(Config);
        if (asset == null) { Log.AppendLine("  MISSING"); return; }
        SerializedObject so = new SerializedObject(asset);
        SerializedProperty it = so.GetIterator();
        while (it.NextVisible(true))
        {
            switch (it.propertyType)
            {
                case SerializedPropertyType.Float:
                    Log.AppendLine("  " + it.name + " = " + F3(it.floatValue)); break;
                case SerializedPropertyType.Integer:
                    Log.AppendLine("  " + it.name + " = " + it.intValue.ToString(CultureInfo.InvariantCulture)); break;
                case SerializedPropertyType.Boolean:
                    Log.AppendLine("  " + it.name + " = " + it.boolValue); break;
                case SerializedPropertyType.String:
                    Log.AppendLine("  " + it.name + " = \"" + it.stringValue + "\""); break;
                case SerializedPropertyType.ObjectReference:
                    Log.AppendLine("  " + it.name + " = " +
                        (it.objectReferenceValue == null ? "<none>" : it.objectReferenceValue.name)); break;
            }
        }
        Log.AppendLine();
    }

    private static void Level02Checks()
    {
        Log.AppendLine("--- " + Level02Prefab + " (Level02 still uses this one)");
        GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        GameObject level02 = AssetDatabase.LoadAssetAtPath<GameObject>(Level02Prefab);
        if (level02 == null) { Log.AppendLine("  MISSING"); return; }
        Transform visual = level02.transform.Find("Visual");
        Log.AppendLine("  visual children: " + (visual == null ? "<no Visual node>" : visual.childCount.ToString()));
        if (visual == null) return;
        for (int i = 0; i < visual.childCount; i++)
        {
            Transform child = visual.GetChild(i);
            MeshFilter filter = child.GetComponent<MeshFilter>();
            MeshRenderer renderer = child.GetComponent<MeshRenderer>();
            Mesh mesh = filter == null ? null : filter.sharedMesh;
            Log.AppendLine("    " + child.name.PadRight(12) + " v " + (mesh == null ? 0 : mesh.vertexCount) +
                           "  mat " + (renderer == null || renderer.sharedMaterial == null ? "<none>" : renderer.sharedMaterial.name));
        }
        Log.AppendLine();
    }

    private static string DiskKeyword(string path)
    {
        if (!File.Exists(path)) return "<missing>";
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].TrimStart().StartsWith("m_ValidKeywords", StringComparison.Ordinal)) continue;
            StringBuilder b = new StringBuilder(lines[i].Trim());
            for (int j = i + 1; j < lines.Length && lines[j].TrimStart().StartsWith("-", StringComparison.Ordinal); j++)
                b.Append(' ').Append(lines[j].Trim());
            return b.ToString();
        }
        return "<no keyword block>";
    }

    private static string Col(Color c) { return "(" + F3(c.r) + "," + F3(c.g) + "," + F3(c.b) + ")"; }
    private static string V(Vector3 v) { return "(" + F2(v.x) + "," + F2(v.y) + "," + F2(v.z) + ")"; }
    private static string F3(double v) { return v.ToString("F3", CultureInfo.InvariantCulture); }
    private static string F2(double v) { return v.ToString("F2", CultureInfo.InvariantCulture); }
}
