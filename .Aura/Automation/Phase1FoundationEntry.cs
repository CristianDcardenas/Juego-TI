using System;
using System.IO;
using System.Linq;
using System.Reflection;

public static class Phase1FoundationEntry
{
    public static string PrepareEditorUtility()
    {
        const string source = ".Aura/Automation/Phase1FoundationTools.cs";
        const string destination = "Assets/Game/Editor/Phase1FoundationTools.cs";
        if (File.Exists(destination))
            throw new InvalidOperationException("Refusing to overwrite existing Editor utility: " + destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        File.Copy(source, destination);
        var database = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("UnityEditor.AssetDatabase", false))
            .First(type => type != null);
        database.GetMethod("Refresh", Type.EmptyTypes).Invoke(null, null);
        return "Imported Phase1FoundationTools as an Editor-only utility; wait for Unity compilation before invoking Install.";
    }

    public static string SaveProject()
    {
        var editor = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("UnityEditor.EditorApplication", false))
            .First(type => type != null);
        var saved = (bool)editor.GetMethod("ExecuteMenuItem", new[] { typeof(string) })
            .Invoke(null, new object[] { "File/Save Project" });
        if (!saved)
            throw new InvalidOperationException("Unity File/Save Project command failed.");
        return "Unity File/Save Project completed.";
    }

    public static string ValidateNewRun()
    {
        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .First(item => item.GetName().Name == "Assembly-CSharp");
        var type = assembly.GetType("JuegoTI.Game.GameSession", true);
        var session = type.GetProperty("Instance").GetValue(null, null);
        if (session == null || (double)type.GetProperty("CurrentTime").GetValue(session, null) != 540d ||
            (string)type.GetProperty("CurrentLevel").GetValue(session, null) != "Level01_CursedForest")
            throw new InvalidOperationException("Fresh Level01 run did not initialize at 540 minutes.");
        return "PASS: a fresh Play Mode run initializes Level01 at 09:00 / 540 minutes.";
    }

    public static string AuditChangedFiles()
    {
        var cutoff = new[]
        {
            File.GetCreationTimeUtc(".Aura/Automation/Phase1FoundationTools.cs"),
            File.GetCreationTimeUtc("Assets/Game/Scripts/Game/GameSession.cs")
        }.Min().AddSeconds(-2);
        var paths = new[] { "Assets", "ProjectSettings", "Packages", ".Aura" }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles(".", "*.csproj"))
            .Concat(Directory.GetFiles(".", "*.sln*"))
            .Where(path => File.GetLastWriteTimeUtc(path) >= cutoff)
            .Select(path => path.Replace('\\', '/'))
            .Select(path => path.StartsWith("./", StringComparison.Ordinal) ? path.Substring(2) : path)
            .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        return "Timestamp audit since " + cutoff.ToString("O") + " (not a version-control diff):\n" + string.Join("\n", paths);
    }

    public static string Install() { return Invoke("Install"); }
    public static string ValidateEditorAssets() { return Invoke("ValidateEditorAssets"); }
    public static string BeginRuntimeValidation() { return Invoke("BeginRuntimeValidation"); }
    public static string LoadLevel02ForValidation() { return Invoke("LoadLevel02ForValidation"); }
    public static string CheckLevel02AndRetry() { return Invoke("CheckLevel02AndRetry"); }
    public static string CheckRetryAndReturnToLevel01() { return Invoke("CheckRetryAndReturnToLevel01"); }
    public static string CompleteRuntimeValidation() { return Invoke("CompleteRuntimeValidation"); }
    public static string GetRuntimeValidationResult() { return Invoke("GetRuntimeValidationResult"); }

    private static string Invoke(string methodName)
    {
        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(item => item.GetName().Name == "Assembly-CSharp-Editor");
        var type = assembly == null ? null : assembly.GetType("Phase1FoundationTools", false);
        if (type == null)
            throw new InvalidOperationException("Compiled Phase1FoundationTools Editor utility is unavailable.");
        try
        {
            return (string)type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        catch (TargetInvocationException exception)
        {
            throw exception.InnerException ?? exception;
        }
    }
}
