using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

public static class Phase2Entry
{
    public static string Baseline()
    {
        var paths = new[] { "Assets/Scenes/SampleScene.unity", "Assets/Scenes/SampleScene.unity.meta", "Assets/Game/Scripts/Game/GameSession.cs", "Assets/Game/Scripts/Game/LevelController.cs", "Assets/Game/Scripts/Game/LevelConfig.cs", "Assets/Game/Config/Level01_CursedForest.asset", "Assets/Game/Config/Level02_CorruptedRuins.asset", "Assets/Settings/PC_RPAsset.asset", "Assets/Settings/PC_Renderer.asset", "Assets/Settings/SampleSceneProfile.asset", "ProjectSettings/EditorBuildSettings.asset", "Assets/InputSystem_Actions.inputactions.meta" };
        if (File.Exists(".Aura/Automation/Phase2Baseline.txt")) throw new InvalidOperationException("Baseline already exists; refusing to replace it.");
        File.WriteAllLines(".Aura/Automation/Phase2Baseline.txt", paths.Select(p => p + "|" + Hash(p)).ToArray());
        var queries = new[] { "Unity.InputSystem|UnityEngine.InputSystem.InputAction|Clone,Enable,Disable,IsPressed,Dispose", "UnityEngine.CoreModule|UnityEngine.Rendering.SphericalHarmonicsL2|AddAmbientLight,AddDirectionalLight", "Unity.RenderPipelines.Universal.Runtime|UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset|shadowCascadeCount,shadowDistance,supportsAdditionalLightShadows", "UnityEngine.CoreModule|UnityEngine.RenderSettings|ambientProbe,ambientSkyColor,ambientEquatorColor,ambientGroundColor" };
        return string.Join("\n", queries.Select(q => { var f=q.Split('|'); var t=Assembly.Load(f[0]).GetType(f[1], true); return t.FullName + ": " + string.Join(", ", f[2].Split(',').Select(n => n + "=" + t.GetMember(n).Length)); }).ToArray()) + "\nProtected Phase 1 files hashed to Phase2Baseline.txt.";
    }
    public static string Install() { return Invoke("Phase2SetupTools", "Install"); }
    public static string Inspect() { return Invoke("Phase2SetupTools", "Inspect"); }
    public static string RepairReferences() { return Invoke("Phase2SetupTools", "RepairReferences"); }
    public static string TuneReadability() { return Invoke("Phase2SetupTools", "TuneReadability"); }
    public static string BeginValidation() { return Invoke("Phase2ValidationTools", "BeginValidation"); }
    public static string Result() { return Invoke("Phase2ValidationTools", "Result"); }
    public static string PrepareColdStart() { return Invoke("Phase2ValidationTools", "PrepareColdStart"); }
    public static string ValidateColdStart() { return Invoke("Phase2ValidationTools", "ValidateColdStart"); }
    public static string CaptureDay() { return Invoke("Phase2ValidationTools", "CaptureDay"); }
    public static string CaptureAfternoon() { return Invoke("Phase2ValidationTools", "CaptureAfternoon"); }
    public static string CaptureSunset() { return Invoke("Phase2ValidationTools", "CaptureSunset"); }
    public static string CaptureTwilight() { return Invoke("Phase2ValidationTools", "CaptureTwilight"); }
    public static string CaptureNight() { return Invoke("Phase2ValidationTools", "CaptureNight"); }
    public static string Audit()
    {
        var changes = File.ReadAllLines(".Aura/Automation/Phase2Baseline.txt").Where(line => { var p=line.Split('|'); return Hash(p[0]) != p[1]; }).ToArray();
        if(changes.Length != 0) throw new InvalidOperationException("Protected files changed: " + string.Join(";", changes));
        return "PASS: all protected Phase 1 scripts/configs, SampleScene + meta, original PC URP/renderer/profile, input meta/GUID and build registrations are byte-identical.";
    }
    private static string Hash(string path) { using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""); }
    private static string Invoke(string typeName, string method)
    {
        try { return (string)Assembly.Load("Assembly-CSharp-Editor").GetType(typeName, true).GetMethod(method, BindingFlags.Public|BindingFlags.Static).Invoke(null,null); }
        catch(TargetInvocationException e) { throw e.InnerException ?? e; }
    }
}
