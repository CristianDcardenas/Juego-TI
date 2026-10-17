using System.IO;
using UnityEditor;
using UnityEngine;

// Phase 7 A/B harness for the authoritative night-silhouette gate.
//
// The gate must be judged at ONE resolution: Phase4ValidationTools.NightSilhouette measures an 8 px
// margin and a 20 px band around the enemy mask, so the band's world footprint - and therefore
// backgroundMean - depends on the frame size. Comparing a run at one resolution against an archived
// baseline at another says nothing about the scene change.
//
// This temporarily puts the pre-swap Level02 scene back at its own asset path so the SAME gate harness
// can be run against the pre-swap and post-swap scenes back to back, at the same resolution.
// The .unity.meta is never touched, so the scene GUID is preserved throughout.
public static class Phase7SceneFileSwap
{
    const string Scene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    const string Backup = ".Aura/Automation/Backup";
    const string PreName = "Level02_CorruptedRuins.pre_stageB.unity";
    const string PostName = "Level02_CorruptedRuins.post_stageB.unity";

    static string Root { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..")); } }
    static string Live { get { return Path.Combine(Root, Scene.Replace('/', Path.DirectorySeparatorChar)); } }
    static string Pre { get { return Path.Combine(Root, Backup, PreName); } }
    static string Post { get { return Path.Combine(Root, Backup, PostName); } }

    static string Hash(string path)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var fs = File.OpenRead(path))
            return System.BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
    }

    public static string State()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("live : " + (File.Exists(Live) ? Hash(Live) : "MISSING") + "  " + Live);
        sb.AppendLine("pre  : " + (File.Exists(Pre) ? Hash(Pre) : "MISSING") + "  " + Pre);
        sb.AppendLine("post : " + (File.Exists(Post) ? Hash(Post) : "MISSING") + "  " + Post);
        sb.AppendLine("activeScene = " + UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path);
        return sb.ToString();
    }

    public static string StagePre()
    {
        if (EditorApplication.isPlaying) return "ABORT: exit Play Mode first.";
        if (!File.Exists(Pre)) return "ABORT: no pre-swap scene at " + Pre;
        if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path == Scene)
            return "ABORT: Level02 is the active scene; the file must not be replaced while it is open.";
        if (!File.Exists(Post)) File.Copy(Live, Post, false);
        File.Copy(Pre, Live, true);
        return Stamp("live Level02 is now the PRE-swap scene");
    }

    public static string StagePost()
    {
        if (EditorApplication.isPlaying) return "ABORT: exit Play Mode first.";
        if (!File.Exists(Post)) return "ABORT: no archived post-swap scene at " + Post;
        if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path == Scene)
            return "ABORT: Level02 is the active scene; the file must not be replaced while it is open.";
        File.Copy(Post, Live, true);
        return Stamp("live Level02 is now the POST-swap scene");
    }

    static string Stamp(string what)
    {
        AssetDatabase.ImportAsset(Scene, ImportAssetOptions.ForceUpdate);
        AssetDatabase.Refresh();
        return what + "\n" + State();
    }
}
