using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

// Read-only check that the frozen Phase 1 / 2 / 2.1 sources, config, materials, meshes, render settings
// and input-asset meta captured in Phase3Baseline.txt are still byte-identical after Phase 3.
public static class Phase3HashAudit
{
    public static string Execute()
    {
        const string baseline = ".Aura/Automation/Phase3Baseline.txt";
        string[] lines = File.ReadAllLines(baseline);
        string[] mismatched = lines
            .Select(l => l.Split('|'))
            .Where(p => p.Length == 2 && Hash(p[0]) != p[1])
            .Select(p => p[0])
            .ToArray();
        return "Protected baseline files: " + lines.Length + "; mismatched: " + mismatched.Length
            + (mismatched.Length == 0 ? "; all byte-identical." : ": " + string.Join(", ", mismatched));
    }

    private static string Hash(string path)
    {
        if (!File.Exists(path)) return "MISSING";
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }
}
