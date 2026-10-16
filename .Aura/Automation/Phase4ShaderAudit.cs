using System.Collections.Generic;
using System.IO;
using System.Text;

// Read-only diagnostic: locates where URP's Lit shader consumes the _EMISSION keyword.
// Exists because the MCP grep tool returns false negatives for directory-level searches.
public static class Phase4ShaderAudit
{
    public static string Execute()
    {
        string root = "Library/PackageCache/com.unity.render-pipelines.universal@327d93d1cbc8/Shaders";
        var hits = new List<string>();
        var defs = new List<string>();
        int scanned = 0;

        foreach (string file in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext != ".hlsl" && ext != ".shader" && ext != ".cginc") continue;
            scanned++;

            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Contains("_EMISSION"))
                {
                    hits.Add(Path.GetFileName(file) + ":" + (i + 1) + "  " + line.Trim());
                }
                if (line.Contains("UniversalFragmentPBR") && line.Contains("(") &&
                    (line.Contains("half4") || line.Contains("float4")))
                {
                    defs.Add(Path.GetFileName(file) + ":" + (i + 1) + "  " + line.Trim());
                }
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("root: " + root);
        sb.AppendLine("shader sources scanned: " + scanned);
        sb.AppendLine("--- _EMISSION occurrences (" + hits.Count + ") ---");
        foreach (string h in hits) sb.AppendLine(h);
        sb.AppendLine("--- UniversalFragmentPBR definitions (" + defs.Count + ") ---");
        foreach (string d in defs) sb.AppendLine(d);
        return sb.ToString();
    }
}
