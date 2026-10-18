using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

public static class AmmoInspect2
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        Scene scene = SceneManager.GetActiveScene();
        sb.AppendLine("SCENE " + scene.name);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Player/Player.prefab");
        var weapon = prefab.GetComponent<JuegoTI.Combat.HitscanWeapon>();
        var so = new SerializedObject(weapon);
        var mask = so.FindProperty("hitMask");
        sb.AppendLine("weapon hitMask int = " + mask.intValue);
        for (int i = 0; i < 32; i++) if ((mask.intValue & (1 << i)) != 0) sb.AppendLine("   includes layer " + i + " " + LayerMask.LayerToName(i));
        sb.AppendLine("player prefab layer = " + prefab.layer + " (" + LayerMask.LayerToName(prefab.layer) + ")");
        var cc = prefab.GetComponent<CharacterController>();
        sb.AppendLine($"CharacterController radius={cc.radius} height={cc.height} center={cc.center}");

        GameObject player = GameObject.Find("LevelRoot/Player");
        if (player != null)
        {
            sb.AppendLine("instance layer = " + player.layer + " (" + LayerMask.LayerToName(player.layer) + ")");
            sb.AppendLine("instance position = " + player.transform.position.ToString("F2"));
        }

        Transform env = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "LevelRoot") env = root.transform;
        }
        if (env != null)
        {
            var ground = env.Find("Environment/Ground/ArenaGround_40x40m");
            if (ground != null) sb.AppendLine("ground layer = " + ground.gameObject.layer + " (" + LayerMask.LayerToName(ground.gameObject.layer) + ")");
            var bN = env.Find("Environment/Boundaries/Boundary_N");
            if (bN != null)
            {
                var c = bN.GetComponent<Collider>();
                sb.AppendLine($"Boundary_N layer={bN.gameObject.layer} pos={bN.position.ToString("F2")} bounds={(c != null ? c.bounds.ToString() : "none")}");
            }
        }

        return sb.ToString();
    }
}
