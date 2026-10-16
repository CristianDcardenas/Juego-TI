using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class Phase4Run14
{
    private const string AuditFolder = ".Aura/Automation/Phase4Run14Target";
    private static object Call(string type, string method, params object[] args)
    {
        return Assembly.Load("Assembly-CSharp-Editor").GetType(type, true).GetMethod(method).Invoke(null, args);
    }
    public static string ArmTarget() { return (string)Call("Phase4NightTargetTools", "Arm"); }
    public static string PeekTarget() { return (string)Call("Phase4NightTargetTools", "Result"); }
    public static string SampleA() { return (string)Call("Phase4NightTargetTools", "Sample", "Emission_A"); }
    public static string SampleB() { return (string)Call("Phase4NightTargetTools", "Sample", "Emission_B"); }
    public static string ArmFull() { return (string)Call("Phase4ValidationTools", "BeginValidation"); }
    public static string PeekFull() { return (string)Call("Phase4ValidationTools", "Result"); }
    public static string Inspect()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Enemy_GrayboxBody.mat");
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Enemies/BasicEnemy.prefab");
        CapsuleCollider collider = prefab.GetComponent<CapsuleCollider>();
        Color emission = material.GetColor("_EmissionColor"), albedo = material.GetColor("_BaseColor");
        return "Shader " + material.shader.name + "; keywords " + string.Join(",", material.shaderKeywords) +
            "; GI " + material.globalIlluminationFlags + "; emission " + emission.ToString("F6") + "; base " + albedo.ToString("F6") +
            "; collider radius " + collider.radius + "; height " + collider.height + "; center " + collider.center.ToString("F6") +
            "; direction " + collider.direction + "; trigger " + collider.isTrigger + "; enabled " + collider.enabled;
    }
    public static string ArchiveBaseline()
    {
        string archive = ".Aura/Automation/Phase4Run13Archive";
        if (Directory.Exists(archive)) throw new InvalidOperationException("Archive already exists; refusing overwrite.");
        Directory.CreateDirectory(archive);
        foreach (string name in new[] { "Phase4ChangeReport.md", "Phase4RuntimeValidation.txt", "Phase4Progress.txt" })
            File.Copy(".Aura/Automation/" + name, archive + "/" + name);
        Directory.CreateDirectory(archive + "/Screenshots");
        foreach (string path in Directory.GetFiles(".Aura/Automation/Phase4Screenshots", "*.png"))
            File.Copy(path, archive + "/Screenshots/" + Path.GetFileName(path));
        Directory.CreateDirectory(AuditFolder);
        string[] files = Directory.GetFiles("Assets/Game", "*", SearchOption.AllDirectories)
            .Where(p => !p.Replace('\\', '/').Contains("/Editor/")).Concat(Directory.GetFiles("Assets/Scenes", "*", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles("Assets/Settings", "*", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles("ProjectSettings", "*", SearchOption.AllDirectories))
            .Concat(new[] { "Assets/Game/Editor/NightSilhouetteSampler.cs", "Assets/InputSystem_Actions.inputactions", "Assets/InputSystem_Actions.inputactions.meta" })
            .Distinct().OrderBy(p => p).ToArray();
        File.WriteAllLines(AuditFolder + "/ProtectedBefore.txt", files.Select(p => p.Replace('\\', '/') + "|" + Hash(p)));
        string text = "Archived Run13 report, terminal/progress and screenshots; protected baseline " + files.Length + " files.\n" + Inspect();
        File.WriteAllText(AuditFolder + "/Inspection.txt", text);
        return text;
    }
    public static string Audit()
    {
        string[] lines = File.ReadAllLines(AuditFolder + "/ProtectedBefore.txt");
        string[] changed = lines.Select(l => l.Split('|')).Where(p => Hash(p[0]) != p[1]).Select(p => p[0] + "|" + p[1] + "|" + Hash(p[0])).ToArray();
        string text = "Protected files " + lines.Length + "; changed " + changed.Length + "\n" + string.Join("\n", changed) + "\n" + Inspect();
        File.WriteAllText(AuditFolder + "/ProtectedAfter.txt", text);
        return text;
    }
    private static string Hash(string file)
    {
        if (!File.Exists(file)) return "MISSING";
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-", "");
    }
    public static string InspectView()
    {
        Assembly assembly = typeof(EditorWindow).Assembly;
        Type sizesType = assembly.GetType("UnityEditor.GameViewSizes");
        object sizes = sizesType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
        MethodInfo getGroup = sizesType.GetMethod("GetGroup");
        object group = getGroup.Invoke(sizes, new[] { Enum.ToObject(getGroup.GetParameters()[0].ParameterType, 0) });
        Type groupType = group.GetType();
        int count = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null);
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            object size = groupType.GetMethod("GetGameViewSize").Invoke(group, new object[] { i });
            text.AppendLine(i + " " + size.GetType().GetProperty("width").GetValue(size) + "x" + size.GetType().GetProperty("height").GetValue(size));
        }
        return text.ToString();
    }
    public static string SetFullHD()
    {
        Type viewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        EditorWindow view = EditorWindow.GetWindow(viewType);
        viewType.GetProperty("selectedSizeIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, 3);
        view.Focus(); view.Repaint();
        return "Selected existing fixed 1920x1080 Game View preset (index 3).";
    }
    public static string ReframeBaseline()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("Runtime only.");
        Assembly game = Assembly.Load("Assembly-CSharp");
        Type enemyType = game.GetType("JuegoTI.Enemies.EnemyController");
        Type playerType = game.GetType("JuegoTI.Player.FpsPlayerController");
        Component enemy = (Component)UnityEngine.Object.FindFirstObjectByType(enemyType);
        Component player = (Component)UnityEngine.Object.FindFirstObjectByType(playerType);
        CharacterController body = player.GetComponent<CharacterController>();
        Vector3 flat = enemy.transform.position - player.transform.position; flat.y = 0f;
        body.enabled = false;
        player.transform.position -= flat.normalized * .9f;
        body.enabled = true;
        Camera.main.transform.rotation = Quaternion.LookRotation(enemy.transform.position + Vector3.up - Camera.main.transform.position);
        Physics.SyncTransforms();
        return "Reframed target-only fixture 0.9m farther away to retain full feet/background band. No saved scene edit. " + (string)Call("Phase4NightTargetTools", "Sample", "Baseline_HudFree_FullHD");
    }
    public static string ApplyA() { return ApplyEmission(1.6f, "Emission_A"); }
    public static string ApplyB() { return ApplyEmission(1.7f, "Emission_B"); }
    public static string ApplyC() { return ApplyEmission(1.85f, "Emission_C_Run15"); }
    public static string ArchiveRun14()
    {
        string archive = ".Aura/Automation/Phase4Run14FullArchive";
        if (Directory.Exists(archive)) throw new InvalidOperationException("Archive exists; refusing overwrite.");
        Directory.CreateDirectory(archive + "/Screenshots");
        foreach (string name in new[] { "Phase4RuntimeValidation.txt", "Phase4Progress.txt" })
            File.Copy(".Aura/Automation/" + name, archive + "/" + name);
        foreach (string file in Directory.GetFiles(".Aura/Automation/Phase4Screenshots"))
            File.Copy(file, archive + "/Screenshots/" + Path.GetFileName(file));
        return "Preserved full Run14: 75 PASS/1FAIL at x1.7, before Run15.";
    }
    private static string ApplyEmission(float factor, string id)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Enemy_GrayboxBody.mat");
        Color before = material.GetColor("_EmissionColor");
        Color next = new Color(.011f * factor, .016f * factor, .028f * factor, 1f);
        Undo.RecordObject(material, "Phase4 controlled body emission " + factor);
        material.SetColor("_EmissionColor", next);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        string text = id + ": original RGB x " + factor + "; " + before.ToString("F6") + " -> " + next.ToString("F6") + "\n" + Inspect();
        File.WriteAllText(AuditFolder + "/" + id + "_Material.txt", text);
        return text;
    }
    public static string ExactBaseline() { return Exact("Baseline_HudFree_FullHD"); }
    public static string ExactA() { return Exact("Emission_A"); }
    public static string ExactB() { return Exact("Emission_B"); }
    private static string Exact(string id)
    {
        Type sampler = Assembly.Load("Assembly-CSharp-Editor").GetType("NightSilhouetteSampler");
        Type enemyType = Assembly.Load("Assembly-CSharp").GetType("JuegoTI.Enemies.EnemyController");
        Component enemy = (Component)UnityEngine.Object.FindFirstObjectByType(enemyType);
        string stem = ".Aura/Automation/Phase4Screenshots/Run14_" + id;
        Texture2D frame = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        Texture2D off = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            ImageConversion.LoadImage(frame, File.ReadAllBytes(stem + ".png"));
            ImageConversion.LoadImage(off, File.ReadAllBytes(stem + "_EmissionOff.png"));
            object[] args = { enemy.gameObject, Camera.main, frame.width, frame.height, "Assets/Game/Materials/Enemy_GrayboxBody.mat", "Assets/Game/Materials/Enemy_GrayboxAccent.mat", 29, null };
            object mask = sampler.GetMethod("Build").Invoke(null, args);
            if (mask == null || args[7] != null) throw new InvalidOperationException("Mask: " + args[7]);
            object measured = sampler.GetMethod("Measure").Invoke(null, new object[] { frame, mask, 8, 20 });
            object control = sampler.GetMethod("Measure").Invoke(null, new object[] { off, mask, 8, 20 });
            string text = "Sample: " + JsonUtility.ToJson(measured, true) + "\nControl: " + JsonUtility.ToJson(control, true);
            File.WriteAllText(AuditFolder + "/" + id + "_Exact.txt", text);
            return text;
        }
        finally { UnityEngine.Object.Destroy(frame); UnityEngine.Object.Destroy(off); }
    }
    public static string Execute() { return Inspect(); }
}
