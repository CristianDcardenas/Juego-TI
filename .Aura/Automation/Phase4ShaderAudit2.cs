using System.Collections.Generic;
using System.IO;
using System.Text;

// Read-only diagnostic: locates URP's emission keyword gate in both RP packages, because the
// MCP grep tool returns false negatives for directory-level searches.
public static class Phase4ShaderAudit2
{
    public static string Execute()
    {
        string cache = "Library/PackageCache";
        var roots = new List<string>();
        foreach (string dir in Directory.GetDirectories(cache))
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith("com.unity.render-pipelines.universal@") ||
                name.StartsWith("com.unity.render-pipelines.core@"))
            {
                roots.Add(dir);
            }
        }

        var emission = new List<string>();
        var sample = new List<string>();
        var pbr = new List<string>();
        int scanned = 0;

        foreach (string root in roots)
        {
            foreach (string file in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".hlsl" && ext != ".shader" && ext != ".cginc") continue;
                scanned++;

                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    string tag = Path.GetFileName(file) + ":" + (i + 1) + "  " + line.Trim();
                    if (line.Contains("_EMISSION")) emission.Add(tag);
                    if (line.Contains("SampleEmission")) sample.Add(tag);
                    if (line.Contains("UniversalFragmentPBR")) pbr.Add(tag);
                }
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("package roots: " + string.Join(" | ", roots.ToArray()));
        sb.AppendLine("shader sources scanned: " + scanned);
        sb.AppendLine("--- _EMISSION (" + emission.Count + ") ---");
        foreach (string s in emission) sb.AppendLine(s);
        sb.AppendLine("--- SampleEmission (" + sample.Count + ") ---");
        foreach (string s in sample) sb.AppendLine(s);
        sb.AppendLine("--- UniversalFragmentPBR (" + pbr.Count + ") ---");
        foreach (string s in pbr) sb.AppendLine(s);
        return sb.ToString();
    }
}
