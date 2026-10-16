using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Phase4Run15Audit
{
    public static string ConsoleAndState()
    {
        Type entries = typeof(EditorWindow).Assembly.GetType("UnityEditor.LogEntries");
        MethodInfo counts = entries.GetMethod("GetCountsByType", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        object[] args = { 0, 0, 0 };
        counts.Invoke(null, args);
        string text = "Console errors=" + args[0] + "; warnings=" + args[1] + "; logs=" + args[2] +
            "; playing=" + EditorApplication.isPlaying + "; compiling=" + EditorApplication.isCompiling +
            "; compileFailed=" + EditorUtility.scriptCompilationFailed + "; scene=" + SceneManager.GetActiveScene().path +
            "; sceneDirty=" + SceneManager.GetActiveScene().isDirty;
        File.WriteAllText(".Aura/Automation/Phase4Run15FinalEditorState.txt", text);
        return text;
    }
    public static string InspectVcs()
    {
        const string path = "ProjectSettings/VersionControlSettings.asset";
        string expected = File.ReadAllLines(".Aura/Automation/Phase4Run14Target/ProtectedBefore.txt")
            .Single(l => l.StartsWith(path + "|")).Split('|')[1];
        byte[] bytes = File.ReadAllBytes(path);
        string text = File.ReadAllText(path);
        string candidate = text.Replace("m_Mode: Unity Version Control", "m_Mode: Visible Meta Files");
        string hash;
        using (SHA256 sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(new UTF8Encoding(false).GetBytes(candidate))).Replace("-", "");
        return "Current mode " + typeof(EditorSettings).GetProperty("externalVersionControl", BindingFlags.Public | BindingFlags.Static).GetValue(null) +
            "; exact original baseline hash " + expected + "; Visible Meta Files candidate hash " + hash + "; EXACT MATCH=" + (hash == expected);
    }
    public static string ReloadProtectedForest()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        const string scene = "Assets/Scenes/Level01_CursedForest.unity";
        string expected = File.ReadAllLines(".Aura/Automation/Phase4Run14Target/ProtectedBefore.txt")
            .Single(l => l.StartsWith(scene + "|")).Split('|')[1];
        string current;
        using (SHA256 sha = SHA256.Create()) current = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(scene))).Replace("-", "");
        if (current != expected) throw new InvalidOperationException("Protected scene file changed; refusing cleanup.");
        // Discard only the validation session's in-memory render-setting dirtiness. Never save it to the scene.
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scene, UnityEditor.SceneManagement.OpenSceneMode.Single);
        return ConsoleAndState();
    }
    public static string Execute() { return ConsoleAndState() + "\n" + InspectVcs(); }
}
