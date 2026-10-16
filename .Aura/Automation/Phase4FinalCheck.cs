using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Final read-only confirmation that the Phase 4 install landed exactly as intended and that the
// frozen Phase 3 geometry is untouched.
public static class Phase4FinalCheck
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        foreach (string f in new[]
                 {
                     ".Aura/Automation/Phase4AssetAudit.txt",
                     ".Aura/Automation/Phase4SetupLog.txt",
                     ".Aura/Automation/Phase4Geometry_Level01_CursedForest.txt",
                     ".Aura/Automation/Phase4Geometry_Level02_CorruptedRuins.txt"
                 })
            sb.AppendLine((File.Exists(f) ? "EXISTS  " : "MISSING ") + f +
                          (File.Exists(f) ? " (" + new FileInfo(f).Length + " bytes)" : ""));

        sb.AppendLine("--- Phase 4 signature vs frozen Phase 3 signature ---");
        foreach (string scene in new[] { "Level01_CursedForest", "Level02_CorruptedRuins" })
        {
            string a = ".Aura/Automation/Phase3Geometry_" + scene + ".txt";
            string b = ".Aura/Automation/Phase4Geometry_" + scene + ".txt";
            bool same = File.Exists(a) && File.Exists(b) && File.ReadAllText(a) == File.ReadAllText(b);
            sb.AppendLine("  " + scene + ": pre-Phase-4 geometry identical = " + same +
                          "  phase3=" + Sha(a) + "  phase4=" + Sha(b));
        }

        sb.AppendLine("--- Phase4AssetAudit.txt ---");
        if (File.Exists(".Aura/Automation/Phase4AssetAudit.txt"))
            sb.Append(File.ReadAllText(".Aura/Automation/Phase4AssetAudit.txt"));
        return sb.ToString();
    }

    private static string Sha(string p)
    {
        if (!File.Exists(p)) return "<missing>";
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-", "").Substring(0, 16);
    }
}
