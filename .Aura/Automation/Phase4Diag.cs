using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Read-only Level 02 navigation diagnostic: are the EnemySpawn markers off the baked NavMesh because of where they
// sit, or because the bake does not cover walkable geometry there? Runs entirely in Edit Mode.
public static class Phase4Diag
{
    public static string Level02()
    {
        StringBuilder sb = new StringBuilder();
        EditorSceneManager.OpenScene("Assets/Scenes/Level02_CorruptedRuins.unity", OpenSceneMode.Single);
        Physics.SyncTransforms();
        sb.AppendLine("active scene: " + EditorSceneManager.GetActiveScene().path);

        int verts = 0, tris = 0;
        try
        {
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            verts = tri.vertices.Length;
            tris = tri.indices.Length / 3;
            sb.AppendLine("edit-mode navmesh: " + verts + " verts / " + tris + " tris");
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
                sb.AppendLine("    sample(1.5m): " + ok2 + (ok2 ? " dist " + close.distance.ToString("F3") : ""));
                NavMeshHit ground;
                bool floor = NavMesh.SamplePosition(new Vector3(m.position.x, 0f, m.position.z), out ground, 8f, NavMesh.AllAreas);
                sb.AppendLine("    sample at y=0: " + floor + (floor ? " dist " + ground.distance.ToString("F3") + " at " + ground.position.ToString("F3") : ""));

                RaycastHit down;
                bool solid = Physics.Raycast(m.position + Vector3.up * 40f, Vector3.down, out down, 80f, ~0, QueryTriggerInteraction.Ignore);
                sb.AppendLine("    downward ray: " + solid + (solid ? " hit '" + down.collider.name + "' layer " + down.collider.gameObject.layer +
                    " at y " + down.point.y.ToString("F3") + " path " + Path(down.collider.transform) : ""));

                Collider[] near = Physics.OverlapSphere(m.position + Vector3.up * .9f, 2.5f, ~0, QueryTriggerInteraction.Ignore);
                sb.AppendLine("    colliders within 2.5 m: " + near.Length);
                for (int c = 0; c < near.Length && c < 12; c++)
                    sb.AppendLine("        '" + near[c].name + "' layer " + near[c].gameObject.layer + " trigger " + near[c].isTrigger +
                        " center " + near[c].bounds.center.ToString("F2") + " size " + near[c].bounds.size.ToString("F2") +
                        " path " + Path(near[c].transform));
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

        // Every collider in the scene that could hold walkable floor, so the bake's reach can be compared with the markers.
        Collider[] all = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
        sb.AppendLine("total colliders in scene: " + all.Length);
        for (int i = 0; i < all.Length; i++)
        {
            Bounds b = all[i].bounds;
            bool nearCorner = Mathf.Abs(b.center.x + 15f) < 6f && Mathf.Abs(b.center.z - 13f) < 6f;
            if (!nearCorner) continue;
            sb.AppendLine("    corner collider '" + all[i].name + "' layer " + all[i].gameObject.layer + " trigger " + all[i].isTrigger +
                " center " + b.center.ToString("F2") + " size " + b.size.ToString("F2") + " path " + Path(all[i].transform));
        }
        return sb.ToString();
    }

    private static string Path(Transform t)
    {
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }
}
