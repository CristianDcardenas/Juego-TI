using System.Text;
using Unity.AI.Navigation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Throwaway Phase 4 navigation diagnostic (Editor only): are the EnemySpawn markers off the baked NavMesh because
// of where they sit, or because the bake does not cover walkable geometry there? Read-only.
public static class Phase4NavDiagnostic
{
    public static string Level02()
    {
        StringBuilder sb = new StringBuilder();
        EditorSceneManager.OpenScene("Assets/Scenes/Level02_CorruptedRuins.unity", OpenSceneMode.Single);
        Physics.SyncTransforms();
        sb.AppendLine("active scene: " + EditorSceneManager.GetActiveScene().path);

        try
        {
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            sb.AppendLine("edit-mode navmesh: " + tri.vertices.Length + " verts / " + (tri.indices.Length / 3) + " tris");
        }
        catch (System.Exception e) { sb.AppendLine("edit-mode navmesh: unavailable (" + e.Message + ")"); }

        GameObject root = GameObject.Find("LevelRoot");
        sb.AppendLine("LevelRoot found: " + (root != null));
        if (root == null) return sb.ToString();

        Transform spawns = root.transform.Find("FutureGameplayMarkers/EnemySpawns");
        sb.AppendLine("EnemySpawns children: " + (spawns == null ? -1 : spawns.childCount));
        if (spawns != null)
        {
            for (int i = 0; i < spawns.childCount; i++)
            {
                Transform m = spawns.GetChild(i);
                sb.AppendLine("--- " + m.name + " world " + m.position.ToString("F3"));
                NavMeshHit hit;
                bool ok = NavMesh.SamplePosition(m.position, out hit, 8f, NavMesh.AllAreas);
                sb.AppendLine("    sample(8m): " + ok + (ok ? " dist " + hit.distance.ToString("F3") + " at " + hit.position.ToString("F3") : ""));
                NavMeshHit close;
                bool ok2 = NavMesh.SamplePosition(m.position, out close, 1.5f, NavMesh.AllAreas);
                sb.AppendLine("    sample(1.5m): " + ok2 + (ok2 ? " dist " + close.distance.ToString("F3") + " at " + close.position.ToString("F3") : ""));
                NavMeshHit ground;
                Vector3 flat = new Vector3(m.position.x, 0f, m.position.z);
                bool floor = NavMesh.SamplePosition(flat, out ground, 8f, NavMesh.AllAreas);
                sb.AppendLine("    sample at y=0: " + floor + (floor ? " dist " + ground.distance.ToString("F3") + " at " + ground.position.ToString("F3") : ""));

                RaycastHit down;
                bool solid = Physics.Raycast(m.position + Vector3.up * 40f, Vector3.down, out down, 80f, ~0, QueryTriggerInteraction.Ignore);
                sb.AppendLine("    downward ray: " + solid + (solid ? " hit '" + down.collider.name + "' layer " + down.collider.gameObject.layer +
                    " at y " + down.point.y.ToString("F3") + " path " + FullPath(down.collider.transform) : ""));

                Collider[] near = Physics.OverlapSphere(m.position + Vector3.up * .9f, 2.5f, ~0, QueryTriggerInteraction.Ignore);
                sb.AppendLine("    colliders within 2.5 m: " + near.Length);
                for (int c = 0; c < near.Length && c < 12; c++)
                    sb.AppendLine("        '" + near[c].name + "' layer " + near[c].gameObject.layer + " trigger " + near[c].isTrigger +
                        " center " + near[c].bounds.center.ToString("F2") + " size " + near[c].bounds.size.ToString("F2") +
                        " path " + FullPath(near[c].transform));
            }
        }

        Transform enemies = root.transform.Find("Phase4TestEnemies");
        if (enemies != null)
            for (int i = 0; i < enemies.childCount; i++)
            {
                Transform e = enemies.GetChild(i);
                NavMeshHit hit;
                bool ok = NavMesh.SamplePosition(e.position, out hit, 2f, NavMesh.AllAreas);
                sb.AppendLine("enemy '" + e.name + "' at " + e.position.ToString("F3") + " sample " + ok + (ok ? " dist " + hit.distance.ToString("F3") : ""));
            }

        Transform environment = root.transform.Find("Environment");
        sb.AppendLine("Environment child count: " + (environment == null ? -1 : environment.childCount));
        if (environment != null)
        {
            NavMeshSurface surface = environment.GetComponent<NavMeshSurface>();
            sb.AppendLine("surface: " + (surface == null ? "none" : "collect=" + surface.collectObjects + " geometry=" + surface.useGeometry +
                " layerMask=" + surface.layerMask.value + " size=" + surface.size.ToString("F2") + " center=" + surface.center.ToString("F2") +
                " data=" + (surface.navMeshData == null ? "null" : surface.navMeshData.name)));
            for (int i = 0; i < environment.childCount && i < 40; i++)
            {
                Transform child = environment.GetChild(i);
                Collider col = child.GetComponent<Collider>();
                sb.AppendLine("    env['" + child.name + "'] layer " + child.gameObject.layer + " collider " + (col == null ? "none" : col.GetType().Name) +
                    " bounds " + (col == null ? "-" : col.bounds.center.ToString("F2") + " / " + col.bounds.size.ToString("F2")));
            }
        }

        Collider[] all = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
        sb.AppendLine("total colliders in scene: " + all.Length);
        for (int i = 0; i < all.Length; i++)
        {
            Bounds b = all[i].bounds;
            if (Mathf.Abs(b.center.x + 15f) > 6f || Mathf.Abs(b.center.z - 13f) > 6f) continue;
            sb.AppendLine("    corner collider '" + all[i].name + "' layer " + all[i].gameObject.layer + " trigger " + all[i].isTrigger +
                " center " + b.center.ToString("F2") + " size " + b.size.ToString("F2") + " path " + FullPath(all[i].transform));
        }
        return sb.ToString();
    }

    private static string FullPath(Transform t)
    {
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }

    // Applies the one-data-point fix: the Level 02 EnemySpawn_1 marker moves off the rubble block it was authored
    // underneath and onto ground-level NavMesh with 1.1 m of capsule clearance. Nothing else in the scene is touched.
    public static string ApplySpawn1Fix()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Level02_CorruptedRuins.unity", OpenSceneMode.Single);
        GameObject root = GameObject.Find("LevelRoot");
        Transform marker = root.transform.Find("FutureGameplayMarkers/EnemySpawns/EnemySpawn_1");
        Vector3 before = marker.localPosition;
        marker.localPosition = new Vector3(-16.75f, 0f, 12f);
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        NavMeshHit hit;
        bool ok = NavMesh.SamplePosition(marker.position, out hit, .5f, NavMesh.AllAreas);
        NavMeshPath path = new NavMeshPath();
        Vector3 playerSpawn = root.transform.Find("FutureGameplayMarkers/PlayerSpawn").position;
        bool routed = NavMesh.CalculatePath(hit.position, playerSpawn, NavMesh.AllAreas, path);
        float length = 0f;
        for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
        return "EnemySpawn_1 local " + before.ToString("F3") + " -> " + marker.localPosition.ToString("F3") +
            ", world " + marker.position.ToString("F3") + ", saved " + saved + ", sample(0.5m) " + ok +
            (ok ? " at " + hit.distance.ToString("F3") + " m" : "") + ", path " + (routed ? path.status.ToString() : "none") +
            " over " + length.ToString("F2") + " m";
    }

    // The Level 02 rubble field decorates the arena corner around EnemySpawn_1, so the marker sits under a rubble
    // block whose walkable top is 0.628 m above it. This searches the arena for the nearest ground-level NavMesh
    // point that is clear of geometry and can path to the player region, which is what a spawn marker must offer.
    public static string SearchSpawn1()
    {
        StringBuilder sb = new StringBuilder();
        EditorSceneManager.OpenScene("Assets/Scenes/Level02_CorruptedRuins.unity", OpenSceneMode.Single);
        Physics.SyncTransforms();
        GameObject root = GameObject.Find("LevelRoot");
        Vector3 playerSpawn = root.transform.Find("FutureGameplayMarkers/PlayerSpawn").position;
        Vector3 origin = new Vector3(-15f, 0f, 13f);
        sb.AppendLine("player spawn " + playerSpawn.ToString("F3") + ", current marker " + origin.ToString("F3"));
        sb.AppendLine("ground NavMesh reference y from EnemySpawn_3: " + Sample(new Vector3(15f, 0f, 10f)));

        Search(sb, playerSpawn, origin, .45f);
        Search(sb, playerSpawn, origin, 1.1f);
        return sb.ToString();
    }

    private static void Search(StringBuilder sb, Vector3 playerSpawn, Vector3 origin, float clearance)
    {
        float bestScore = float.MaxValue;
        string best = "none";
        int accepted = 0;
        for (float x = -19.5f; x <= -6f; x += .25f)
        {
            for (float z = 4f; z <= 19.5f; z += .25f)
            {
                Vector3 p = new Vector3(x, 0f, z);
                NavMeshHit hit;
                if (!NavMesh.SamplePosition(p, out hit, .6f, NavMesh.AllAreas) || hit.distance > .1f) continue;
                if (Mathf.Abs(hit.position.y - .067f) > .15f) continue;
                if (p.y < origin.y) continue;
                if (Blocked(p, clearance)) continue;
                NavMeshPath path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, playerSpawn, NavMesh.AllAreas, path)) continue;
                if (path.status != NavMeshPathStatus.PathComplete) continue;
                float length = 0f;
                bool contained = true;
                for (int i = 1; i < path.corners.Length; i++)
                {
                    length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    if (Mathf.Abs(path.corners[i].x) > 19.5f || Mathf.Abs(path.corners[i].z) > 19.5f) contained = false;
                }
                if (!contained || length < 1f || length > 120f) continue;
                accepted++;
                float score = Vector2.Distance(new Vector2(x, z), new Vector2(origin.x, origin.z));
                string line = "candidate (" + p.ToString("F2") + ") sample " + hit.distance.ToString("F3") +
                    " surfaceY " + hit.position.y.ToString("F3") + " path " + length.ToString("F2") + " m, moved " +
                    score.ToString("F2") + " m from the current marker";
                if (score < bestScore) { bestScore = score; best = line; }
            }
        }
        sb.AppendLine("clearance " + clearance.ToString("F2") + " m -> accepted " + accepted + ", nearest valid: " + best);
    }

    private static string Sample(Vector3 p)
    {
        NavMeshHit hit;
        return NavMesh.SamplePosition(p, out hit, 1f, NavMesh.AllAreas) ? hit.position.ToString("F3") + " (d " + hit.distance.ToString("F3") + ")" : "none";
    }

    // Enemy-capsule clearance: only geometry that rises above the arena floor counts, so the 0.6 m ground slab the
    // capsule always overlaps does not mask every candidate.
    private static bool Blocked(Vector3 point, float radius)
    {
        Vector3 bottom = point + Vector3.up * .15f;
        Vector3 top = point + Vector3.up * 1.7f;
        Collider[] hits = Physics.OverlapCapsule(bottom, top, radius, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
            if (hits[i].bounds.max.y > .15f) return true;
        return false;
    }
}
