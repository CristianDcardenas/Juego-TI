using System.Reflection;

// Thin driver so the Phase 3 acceptance harness can be armed and polled from outside the Editor assemblies.
public static class Phase3Run
{
    public static string Arm() { return Call("BeginValidation"); }
    public static string Peek() { return Call("Result"); }
    private static string Call(string method)
    {
        return (string)Assembly.Load("Assembly-CSharp-Editor").GetType("Phase3ValidationTools", true).GetMethod(method).Invoke(null, null);
    }
}
