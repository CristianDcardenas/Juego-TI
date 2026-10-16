using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

// Thin driver for the run-13 Phase 4 acceptance harness, self-contained so it compiles on its own in memory.
// It arms / polls the harness by reflection and hashes the files whose non-modification this run has to prove, so
// the change report can carry the evidence instead of a claim.
public static class Phase4Run13
{
    private static string Call(string method)
    {
        return (string)Assembly.Load("Assembly-CSharp-Editor").GetType("Phase4ValidationTools", true)
            .GetMethod(method).Invoke(null, null);
    }

    public static string Arm() { return Call("BeginValidation"); }
    public static string Peek() { return Call("Result"); }

    public static string Execute() { return Digest(); }

    public static string Digest()
    {
        string[] files = {
            "Assets/Game/Materials/Enemy_GrayboxBody.mat",
            "Assets/Game/Materials/Enemy_GrayboxAccent.mat",
            "Assets/Scenes/Level01_CursedForest.unity",
            "Assets/Scenes/Level02_CorruptedRuins.unity"
        };
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < files.Length; i++)
        {
            string full = Path.GetFullPath(files[i]);
            if (!File.Exists(full)) { sb.AppendLine(files[i] + " MISSING"); continue; }
            string hash;
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(full))
            {
                hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            }
            sb.AppendLine(files[i] + " " + hash + " " + new FileInfo(full).Length);
        }
        return sb.ToString();
    }
}
