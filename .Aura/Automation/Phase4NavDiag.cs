using System.Reflection;

// Thin driver for the throwaway Phase 4 navigation diagnostic, matching the Phase4Run reflection pattern.
public static class Phase4NavDiag
{
    public static string Level02()
    {
        return Call("Level02");
    }

    public static string SearchSpawn1()
    {
        return Call("SearchSpawn1");
    }

    public static string ApplySpawn1Fix()
    {
        return Call("ApplySpawn1Fix");
    }

    private static string Call(string method)
    {
        return (string)Assembly.Load("Assembly-CSharp-Editor").GetType("Phase4NavDiagnostic", true).GetMethod(method).Invoke(null, null);
    }
}
