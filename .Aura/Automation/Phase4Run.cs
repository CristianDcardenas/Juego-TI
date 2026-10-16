using System.Reflection;

// Thin driver so the Phase 4 acceptance harness can be armed and polled from outside the Editor assemblies.
public static class Phase4Run
{
    public static string Arm() { return Call("BeginValidation"); }
    public static string Peek() { return Call("Result"); }
    private static string Call(string method)
    {
        return (string)Assembly.Load("Assembly-CSharp-Editor").GetType("Phase4ValidationTools", true).GetMethod(method).Invoke(null, null);
    }
}
