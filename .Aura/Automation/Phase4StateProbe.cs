using System.IO;
using System.Linq;
using System.Text;
using JuegoTI.Enemies;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Read-only state report after the Phase 4 install body ran and its audit rejected the scenes.
public static class Phase4StateProbe
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        string[] files =
        {
            "Assets/Game/Config/EnemyConfig_BasicEnemy.asset",
            "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab",
            "Assets/Game/Materials/Enemy_GrayboxBody.mat",
            "Assets/Game/Materials/Enemy_GrayboxAccent.mat",
            "Assets/Game/Navigation/Level01_CursedForest_NavMesh.asset",
            "Assets/Game/Navigation/Level02_CorruptedRuins_NavMesh.asset",
            ".Aura/Automation/Phase4Geometry_Level01_CursedForest.txt",
            ".Aura/Automation/Phase4Geometry_Level02_CorruptedRuins.txt",
            ".Aura/Automation/Phase4SetupLog.txt",
            ".Aura/Automation/Phase4AssetAudit.txt"
        };
        sb.AppendLine("--- expected outputs ---");
        foreach (string f in files)
            sb.AppendLine("  " + (File.Exists(f) ? "EXISTS  " : "MISSING ") + f +
                          (File.Exists(f) ? " (" + new FileInfo(f).Length + " bytes)" : ""));

        if (File.Exists(".Aura/Automation/Phase4SetupLog.txt"))
            sb.AppendLine("--- setup log ---\n" + File.ReadAllText(".Aura/Automation/Phase4SetupLog.txt"));

        foreach (string path in new[]
                 {
                     "Assets/Scenes/Level01_CursedForest.unity",
                     "Assets/Scenes/Level02_CorruptedRuins.unity"
                 })
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            sb.AppendLine("=== " + scene.name + "  isDirty=" + scene.isDirty);
            sb.AppendLine("  roots: " + string.Join(", ", roots.Select(r => r.name)));

            Transform[] environments = roots
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .Where(t => t.name == "Environment").ToArray();
            sb.AppendLine("  transforms named Environment = " + environments.Length);
            foreach (Transform e in environments)
                sb.AppendLine("    " + FullPath(e) + " components=" +
                              string.Join(",", e.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().Name)));

            NavMeshSurface[] surfaces = roots
                .SelectMany(r => r.GetComponentsInChildren<NavMeshSurface>(true)).ToArray();
            sb.AppendLine("  NavMeshSurface count = " + surfaces.Length);
            foreach (NavMeshSurface s in surfaces)
                sb.AppendLine("    " + FullPath(s.transform) +
                              "  parent=" + (s.transform.parent == null ? "<null>" : s.transform.parent.name) +
                              " parentIsRoot=" + (roots.Contains(s.transform.parent == null ? null : s.transform.parent.gameObject)) +
                              "  collect=" + s.collectObjects + " geom=" + s.useGeometry +
                              "  data=" + (s.navMeshData == null ? "<null>" : AssetDatabase.GetAssetPath(s.navMeshData)));

            EnemyHealth[] enemies = roots.SelectMany(r => r.GetComponentsInChildren<EnemyHealth>(true)).ToArray();
            sb.AppendLine("  EnemyHealth count = " + enemies.Length);
            foreach (EnemyHealth e in enemies)
                sb.AppendLine("    " + FullPath(e.transform) + "  prefab=" +
                              PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject));
        }
        return sb.ToString();
    }

    private static string FullPath(Transform t)
    {
        string p = t.name;
        for (Transform n = t.parent; n != null; n = n.parent) p = n.name + "/" + p;
        return p;
    }
}
