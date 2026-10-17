using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Post-regeneration integrity check: material values, GUID stability, and the Level01 scene's
// WaveManager reference to the new prefab.
public static class VerifyAfterRegen
{
    private static string C(Color c)
    {
        return "(" + c.r.ToString("F6", CultureInfo.InvariantCulture) + ", " + c.g.ToString("F6", CultureInfo.InvariantCulture) + ", " + c.b.ToString("F6", CultureInfo.InvariantCulture) + ")";
    }

    public static string Execute()
    {
        var log = new StringBuilder();
        try
        {
            string[] mats =
            {
                "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
                "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat",
                "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
                "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat",
                "Assets/Game/Materials/Enemy_GrayboxBody.mat",
                "Assets/Game/Materials/Enemy_GrayboxAccent.mat"
            };
            log.AppendLine("materials");
            foreach (string p in mats)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) { log.AppendLine("  " + p + "  MISSING"); continue; }
                log.AppendLine("  " + System.IO.Path.GetFileName(p));
                log.AppendLine("    shader    " + m.shader.name);
                log.AppendLine("    base      " + C(m.GetColor("_BaseColor")) + "  smooth " + m.GetFloat("_Smoothness").ToString("F2", CultureInfo.InvariantCulture));
                log.AppendLine("    emis      " + C(m.GetColor("_EmissionColor")) + "  _EMISSION " + (m.IsKeywordEnabled("_EMISSION") ? "ON" : "off"));
                log.AppendLine("    guid      " + AssetDatabase.AssetPathToGUID(p));
            }

            log.AppendLine();
            log.AppendLine("meshes (guids)");
            foreach (string n in new[] { "Body", "Legs", "Arms", "Hands", "Branches", "Vegetation", "Corruption", "Eyes" })
            {
                string p = "Assets/Game/Models/EnemyLevel01/EnemyLeaf01_" + n + ".asset";
                Mesh me = AssetDatabase.LoadAssetAtPath<Mesh>(p);
                log.AppendLine("  " + n.PadRight(11) + (me == null ? "MISSING" : "v " + me.vertexCount + " t " + (me.triangles.Length / 3)) + "  guid " + AssetDatabase.AssetPathToGUID(p));
            }

            log.AppendLine();
            string prefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
            GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            log.AppendLine("prefab guid   " + AssetDatabase.AssetPathToGUID(prefabPath) + "  type " + PrefabUtility.GetPrefabAssetType(pf));

            // Renderer -> material mapping, resolved through the asset (not an instance).
            log.AppendLine("renderer -> material");
            foreach (MeshRenderer r in pf.GetComponentsInChildren<MeshRenderer>(true))
                log.AppendLine("  " + r.transform.name.PadRight(11) + " <- " + (r.sharedMaterial != null ? AssetDatabase.GetAssetPath(r.sharedMaterial) : "<null>"));

            // BasicEnemy.prefab must be untouched: one Visual child carrying a Cube mesh.
            log.AppendLine();
            GameObject old = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Enemies/BasicEnemy.prefab");
            var sbOld = new StringBuilder();
            foreach (Transform t in old.GetComponentsInChildren<Transform>(true))
            {
                MeshFilter mf = t.GetComponent<MeshFilter>();
                MeshRenderer mr = t.GetComponent<MeshRenderer>();
                sbOld.Append("  " + t.name + " [");
                if (mf != null) sbOld.Append("mesh " + (mf.sharedMesh != null ? mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount : "<null>"));
                if (mr != null) sbOld.Append(" mat " + (mr.sharedMaterial != null ? mr.sharedMaterial.name : "<null>"));
                sbOld.AppendLine("]  children " + t.childCount);
            }
            log.AppendLine("BasicEnemy.prefab (Level02) unchanged check");
            log.Append(sbOld.ToString());

            // Level01 scene reference.
            log.AppendLine();
            UnityEngine.SceneManagement.Scene sc = EditorSceneManager.GetActiveScene();
            log.AppendLine("active scene  " + sc.path + "  dirty " + sc.isDirty);
            var wmType = System.Type.GetType("JuegoTI.Waves.WaveManager, Assembly-CSharp");
            log.AppendLine("WaveManager type " + (wmType != null ? "found" : "NULL"));
            if (wmType != null)
            {
                foreach (Object o in Object.FindObjectsByType(wmType, FindObjectsSortMode.None))
                {
                    var so = new SerializedObject(o);
                    SerializedProperty sp = so.FindProperty("enemyPrefab");
                    GameObject referenced = sp != null ? sp.objectReferenceValue as GameObject : null;
                    log.AppendLine("  " + ((Component)o).gameObject.name + ".enemyPrefab = " + (referenced != null ? AssetDatabase.GetAssetPath(referenced) : "<null>")
                        + "   guid-match " + (referenced != null && AssetDatabase.GetAssetPath(referenced) == prefabPath));
                }
            }
        }
        catch (System.Exception e)
        {
            log.AppendLine("EXCEPTION: " + e);
        }
        return log.ToString();
    }
}
