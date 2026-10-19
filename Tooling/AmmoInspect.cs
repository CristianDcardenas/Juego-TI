using System.Text;
using UnityEngine;
using UnityEngine.AI;
using UnityEditor;
using UnityEngine.SceneManagement;

public static class AmmoInspect
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        Scene scene = SceneManager.GetActiveScene();
        sb.AppendLine("SCENE " + scene.name + " path=" + scene.path);

        GameObject ground = GameObject.Find("LevelRoot/Environment/Ground/ArenaGround_40x40m");
        if (ground != null)
        {
            var col = ground.GetComponent<Collider>();
            sb.AppendLine($"ground bounds = {(col != null ? col.bounds.ToString() : "no collider")}");
        }
        else sb.AppendLine("ground NOT FOUND");

        Transform playerSpawn = null, levelRoot = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "LevelRoot") levelRoot = root.transform;
        }
        if (levelRoot != null) playerSpawn = levelRoot.Find("FutureGameplayMarkers/PlayerSpawn");
        sb.AppendLine("playerSpawn = " + (playerSpawn != null ? playerSpawn.position.ToString("F2") : "NULL"));

        // NavMesh availability + sampled positions for the enemy spawn markers.
        var tri = NavMesh.CalculateTriangulation();
        sb.AppendLine($"navmesh vertices = {tri.vertices.Length}, indices = {tri.indices.Length}, areas = {tri.areas.Length}");
        if (levelRoot != null)
        {
            Transform spawns = levelRoot.Find("FutureGameplayMarkers/EnemySpawns");
            if (spawns != null)
            {
                for (int i = 0; i < spawns.childCount; i++)
                {
                    Transform t = spawns.GetChild(i);
                    bool ok = NavMesh.SamplePosition(t.position, out NavMeshHit hit, 2f, NavMesh.AllAreas);
                    sb.AppendLine($"  {t.name} pos={t.position.ToString("F2")} navmesh={(ok ? hit.position.ToString("F2") : "NO")}");
                }
            }
        }

        // Probe a grid of random-ish points to see how much of the arena is navmesh-covered.
        int sampled = 0, inside = 0;
        for (int x = -18; x <= 18; x += 3)
        {
            for (int z = -18; z <= 18; z += 3)
            {
                sampled++;
                if (NavMesh.SamplePosition(new Vector3(x, 0f, z), out NavMeshHit h, 2f, NavMesh.AllAreas))
                {
                    inside++;
                    if (Mathf.Abs(h.position.x) > 0.01f || Mathf.Abs(h.position.z) > 0.01f) { }
                }
            }
        }
        sb.AppendLine($"navmesh coverage probes: {inside}/{sampled} within 2m");

        // Downward raycast probes: is there ground under random arena points?
        int hits = 0, probes = 0;
        for (int x = -17; x <= 17; x += 4)
        {
            for (int z = -17; z <= 17; z += 4)
            {
                probes++;
                if (Physics.Raycast(new Vector3(x, 6f, z), Vector3.down, out RaycastHit r, 12f, ~0, QueryTriggerInteraction.Ignore))
                {
                    hits++;
                }
            }
        }
        sb.AppendLine($"downward ray probes hit ground: {hits}/{probes}");

        // Player
        GameObject player = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            var p = root.transform.Find("Player");
            if (p != null) { player = p.gameObject; break; }
        }
        sb.AppendLine("player instance = " + (player != null ? player.name + " pos=" + player.transform.position.ToString("F2") : "NULL"));

        // Player prefab inventory
        const string prefabPath = "Assets/Game/Prefabs/Player/Player.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab != null)
        {
            sb.AppendLine("PREFAB components: ");
            foreach (var c in prefab.GetComponents<Component>()) sb.AppendLine("  " + c.GetType().Name);
            var weapon = prefab.GetComponent<JuegoTI.Combat.HitscanWeapon>();
            sb.AppendLine("weapon = " + (weapon != null ? "present" : "MISSING"));
            var hud = prefab.GetComponent<JuegoTI.UI.GameHud>();
            sb.AppendLine("hud = " + (hud != null ? "present" : "MISSING"));
            var so = new SerializedObject(weapon);
            var it = so.GetIterator();
            while (it.NextVisible(true))
            {
                if (it.name == "m_Script" || it.name == "m_ObjectHideFlags") continue;
                sb.AppendLine($"    {it.name} = {it.propertyType}");
            }
        }

        sb.AppendLine("ACTIVE TOOL = " + ActiveEditorTracker.sharedTracker);
        return sb.ToString();
    }
}
