using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Phase5Entry
{
    public static string Install() { return Invoke("Phase5SetupTools", "Install"); }
    public static string Audit() { return Invoke("Phase5SetupTools", "Audit"); }
    public static string BeginValidation() { return Invoke("Phase5ValidationTools", "BeginValidation"); }
    public static string Result() { return Invoke("Phase5ValidationTools", "Result"); }
    public static string HashAudit() { return Invoke("Phase3HashAudit", "Execute"); }

    public static string ReloadCleanForest()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        EditorSceneManager.OpenScene("Assets/Scenes/Level01_CursedForest.unity", OpenSceneMode.Single);
        Type entries = typeof(EditorWindow).Assembly.GetType("UnityEditor.LogEntries");
        MethodInfo counts = entries.GetMethod("GetCountsByType", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        object[] args = { 0, 0, 0 };
        counts.Invoke(null, args);
        string text = "Console errors=" + args[0] + "; warnings=" + args[1] + "; logs=" + args[2] +
            "; playing=" + EditorApplication.isPlaying + "; compiling=" + EditorApplication.isCompiling +
            "; compileFailed=" + EditorUtility.scriptCompilationFailed + "; scene=" + SceneManager.GetActiveScene().path +
            "; sceneDirty=" + SceneManager.GetActiveScene().isDirty;
        File.WriteAllText(".Aura/Automation/Phase5FinalEditorState.txt", text);
        return text;
    }

    private static string Invoke(string type, string method)
    {
        try { return (string)Assembly.Load("Assembly-CSharp-Editor").GetType(type, true).GetMethod(method).Invoke(null, null); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
}
