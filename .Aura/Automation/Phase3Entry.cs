using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;

public static class Phase3Entry
{
    public static string Baseline()
    {
        const string output = ".Aura/Automation/Phase3Baseline.txt";
        if (File.Exists(output)) throw new InvalidOperationException("Baseline already exists.");
        var files = AssetDatabase.FindAssets("", new[] { "Assets/Game/Scripts/Game", "Assets/Game/Scripts/World", "Assets/Game/Config", "Assets/Game/Materials", "Assets/Game/Models" })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => File.Exists(p)).Concat(new[] { "Assets/InputSystem_Actions.inputactions.meta", "ProjectSettings/QualitySettings.asset", "ProjectSettings/EditorSettings.asset", "ProjectSettings/EditorBuildSettings.asset", "Assets/Scenes/SampleScene.unity" }).Distinct();
        File.WriteAllLines(output, files.Select(p => p + "|" + Hash(p)).ToArray());
        File.Copy("Assets/InputSystem_Actions.inputactions", ".Aura/Automation/Phase3Before_InputActions.json", false);
        foreach (string name in new[] { "Level01_CursedForest", "Level02_CorruptedRuins" })
            File.Copy("Assets/Scenes/" + name + ".unity", ".Aura/Automation/Phase3Before_" + name + ".unity", false);
        return "Protected Phase1/2/2.1 source/config/material/mesh/rendering hashes saved; input and both scenes backed up.";
    }
    public static string Install() { return Invoke("Phase3SetupTools", "Install"); }
    public static string Audit() { return Invoke("Phase3SetupTools", "Audit"); }
    public static string BeginValidation() { return Invoke("Phase3ValidationTools", "BeginValidation"); }
    public static string Result() { return Invoke("Phase3ValidationTools", "Result"); }
    public static string Probe()
    {
        var assembly = Assembly.Load("Unity.InputSystem");
        var inputSystem = assembly.GetType("UnityEngine.InputSystem.InputSystem");
        var actions = inputSystem.GetProperty("actions", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        var source = AssetDatabase.LoadMainAssetAtPath("Assets/InputSystem_Actions.inputactions");
        var enabled = source.GetType().GetProperty("enabled").GetValue(source);
        return "Unity project-wide actions == source: " + ReferenceEquals(actions, source) + "; shared asset engine-enabled: " + enabled;
    }
    private static string Invoke(string type, string method)
    {
        try { return (string)Assembly.Load("Assembly-CSharp-Editor").GetType(type, true).GetMethod(method).Invoke(null, null); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
    private static string Hash(string path) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""); }
}
