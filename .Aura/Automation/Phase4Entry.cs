using System;
using System.Reflection;

// Thin driver so the Phase 4 installer and acceptance harness can be invoked from outside the
// Editor assemblies (which is how the run is observed without touching the Editor UI).
public static class Phase4Entry
{
    public static string Install() { return Invoke("Phase4SetupTools", "Install"); }
    public static string Audit() { return Invoke("Phase4SetupTools", "Audit"); }
    public static string BeginValidation() { return Invoke("Phase4ValidationTools", "BeginValidation"); }
    public static string Result() { return Invoke("Phase4ValidationTools", "Result"); }
    // Reuses the Phase 3 audit: the protected baseline is the same 33 frozen files.
    public static string HashAudit() { return Invoke("Phase3HashAudit", "Execute"); }
    private static string Invoke(string type, string method)
    {
        try { return (string)Assembly.Load("Assembly-CSharp-Editor").GetType(type, true).GetMethod(method).Invoke(null, null); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
}
