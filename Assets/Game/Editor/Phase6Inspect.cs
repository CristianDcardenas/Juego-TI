using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Throwaway Phase 6 inspection diagnostic (Editor only, read-only): dumps the authored portal placeholder in
// Level 01, the marker layout in both scenes, LevelRoot composition and the registered build scenes, so the
// portal can be built onto the existing reservation without guessing any coordinate.
public static class Phase6Inspect
{
    public static string Layers()
    {
        var sb = new StringBuilder();
        Scene scene = EditorSceneManager.OpenScene(Phase3SetupTools.Forest, OpenSceneMode.Single);
        var root = scene.GetRootGameObjects().First(g => g.name == "LevelRoot");
        var input = root.GetComponentInChildren<JuegoTI.Player.FpsInput>(true);
        var weapon = root.GetComponentInChildren<JuegoTI.Combat.HitscanWeapon>(true);
        sb.AppendLine("player layer: " + LayerMask.LayerToName(input.gameObject.layer) + " (" + input.gameObject.layer + ")");
        foreach (var c in input.GetComponentsInChildren<Collider>(true))
            sb.AppendLine("  player collider " + c.GetType().Name + " on " + c.gameObject.name + " layer " + LayerMask.LayerToName(c.gameObject.layer) + " trigger=" + c.isTrigger);
        sb.AppendLine("weapon hitMask: " + weapon.HitMask.value + " -> " + LayerNames(weapon.HitMask.value));
        for (int a = 0; a < 32; a++)
            for (int b = a; b < 32; b++)
                if (Physics.GetIgnoreLayerCollision(a, b))
                    sb.AppendLine("  MATRIX DISABLED: " + a + "(" + LayerMask.LayerToName(a) + ") <-> " + b + "(" + LayerMask.LayerToName(b) + ")");
        sb.AppendLine("portal target layer (World/8) vs player: " + Physics.GetIgnoreLayerCollision(8, input.gameObject.layer));
        sb.AppendLine("portal target layer (World/8) vs Enemy/9: " + Physics.GetIgnoreLayerCollision(8, 9));
        return sb.ToString();
    }

    private static string LayerNames(int mask)
    {
        var names = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) names.Add(i + ":" + LayerMask.LayerToName(i));
        return string.Join(",", names);
    }

    public static string All()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== BUILD SCENES ===");
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
            sb.AppendLine((s.enabled ? "  [x] " : "  [ ] ") + s.path);

        Dump(sb, Phase3SetupTools.Forest);
        Dump(sb, Phase3SetupTools.Ruins);

        EditorSceneManager.OpenScene(Phase3SetupTools.Forest, OpenSceneMode.Single);
        return sb.ToString();
    }

    private static void Dump(StringBuilder sb, string path)
    {
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        sb.AppendLine();
        sb.AppendLine("=== " + scene.name + " ===");
        sb.AppendLine("  scene path: " + scene.path);

        foreach (GameObject root in scene.GetRootGameObjects())
            sb.AppendLine("  root: " + root.name + "  (components: " +
                string.Join(", ", root.GetComponents<Component>().Select(c => c == null ? "<missing>" : c.GetType().Name)) + ")");

        var levelRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (levelRoot == null) { sb.AppendLine("  NO LevelRoot"); return; }

        sb.AppendLine("  LevelRoot components: " +
            string.Join(", ", levelRoot.GetComponents<Component>().Select(c => c == null ? "<missing>" : c.GetType().Name)));

        sb.AppendLine("  LevelRoot children:");
        foreach (Transform child in levelRoot.transform)
            sb.AppendLine("    - " + child.name + "  local " + child.localPosition.ToString("F3"));

        Transform markers = levelRoot.transform.Find("FutureGameplayMarkers");
        if (markers == null) { sb.AppendLine("  NO FutureGameplayMarkers"); return; }
        sb.AppendLine("  FutureGameplayMarkers local " + markers.localPosition.ToString("F3") + " world " + markers.position.ToString("F3"));
        Walk(sb, markers, "    ");
    }

    private static void Walk(StringBuilder sb, Transform t, string indent)
    {
        sb.Append("  ").Append(indent).Append(t.name)
          .Append("  local ").Append(t.localPosition.ToString("F3"))
          .Append("  world ").Append(t.position.ToString("F3"))
          .Append("  rot ").Append(t.localEulerAngles.ToString("F1"))
          .Append("  scale ").Append(t.localScale.ToString("F3"));

        var renderer = t.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            var filter = t.GetComponent<MeshFilter>();
            Material mat = renderer.sharedMaterial;
            sb.Append("  [mesh:").Append(filter != null && filter.sharedMesh != null ? filter.sharedMesh.name : "none")
              .Append(" mat:").Append(mat != null ? AssetDatabase.GetAssetPath(mat) : "none").Append(']');
        }

        foreach (Collider col in t.GetComponents<Collider>())
            sb.Append("  [collider:").Append(col.GetType().Name).Append(" enabled=").Append(col.enabled)
              .Append(" trigger=").Append(col.isTrigger).Append(" boundsC=").Append(col.bounds.center.ToString("F2"))
              .Append(" boundsS=").Append(col.bounds.size.ToString("F2")).Append(']');

        var light = t.GetComponent<Light>();
        if (light != null) sb.Append("  [light:").Append(light.type).Append(" intensity=").Append(light.intensity).Append(']');

        var particles = t.GetComponent<ParticleSystem>();
        if (particles != null) sb.Append("  [particles]");

        sb.AppendLine();
        foreach (Transform child in t) Walk(sb, child, indent + "  ");
    }
}
