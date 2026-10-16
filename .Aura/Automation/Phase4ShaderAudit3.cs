using System.Collections.Generic;
using System.IO;
using System.Text;

// Read-only diagnostic: prints URP's SampleEmission definition (the emission keyword gate).
public static class Phase4ShaderAudit3
{
    public static string Execute()
    {
        var found = new List<string>();
        foreach (string file in Directory.GetFiles("Library/PackageCache", "SurfaceInput.hlsl", SearchOption.AllDirectories))
        {
            found.Add(file);
        }
        foreach (string file in Directory.GetFiles("Library/PackageCache", "SurfaceInput.hlsl.meta", SearchOption.AllDirectories))
        {
            // ignore metas
        }

        var sb = new StringBuilder();
        foreach (string path in found)
        {
            sb.AppendLine("=== " + path + " ===");
            string[] lines = File.ReadAllLines(path);
            int first = 48;
            int last = System.Math.Min(lines.Length, 64);
            for (int i = first; i < last; i++)
            {
                sb.AppendLine((i + 1) + ": " + lines[i]);
            }
        }
        if (found.Count == 0) sb.AppendLine("SurfaceInput.hlsl not found under Library/PackageCache");
        return sb.ToString();
    }
}
