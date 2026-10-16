using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Read-only: proves whether the live LevelRoot graph still equals the frozen Phase 3 snapshot,
// which is what decides if the stale scene dirty flag carries anything worth preserving.
public static class Phase4SignatureProbe
{
    public static string Execute()
    {
        Scene scene = SceneManager.GetActiveScene();
        var sb = new StringBuilder();
        sb.AppendLine("scene=" + scene.path + " isDirty=" + scene.isDirty);
        sb.AppendLine("diskSceneSha256=" + Sha(scene.path));
        sb.AppendLine("diskSceneBytes=" + new FileInfo(scene.path).Length);
        sb.AppendLine("diskSceneWriteTimeUtc=" + File.GetLastWriteTimeUtc(scene.path).ToString("o"));

        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (root == null) { sb.AppendLine("FATAL: no LevelRoot in the active scene."); return sb.ToString(); }

        Type tools = Type.GetType("Phase4SetupTools, Assembly-CSharp-Editor") ?? typeof(Phase4SetupTools);
        MethodInfo signature = tools.GetMethod("Signature", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo difference = tools.GetMethod("DescribeDifference", BindingFlags.NonPublic | BindingFlags.Static);
        if (signature == null) { sb.AppendLine("FATAL: Phase4SetupTools.Signature not found."); return sb.ToString(); }

        string actual = (string)signature.Invoke(null, new object[] { root.transform });
        string frozen = ".Aura/Automation/Phase3Geometry_" + Path.GetFileNameWithoutExtension(scene.path) + ".txt";
        if (!File.Exists(frozen)) { sb.AppendLine("FATAL: missing frozen snapshot " + frozen); return sb.ToString(); }
        string expected = File.ReadAllText(frozen);

        sb.AppendLine("frozenSnapshot=" + frozen + " bytes=" + new FileInfo(frozen).Length);
        sb.AppendLine("liveSignatureBytes=" + Encoding.UTF8.GetByteCount(actual));
        bool match = actual == expected;
        sb.AppendLine("SIGNATURE_MATCH=" + match);
        if (!match)
        {
            sb.AppendLine("first difference: " + difference.Invoke(null, new object[] { expected, actual }));
            string[] a = expected.Split('\n'), b = actual.Split('\n');
            sb.AppendLine("line counts expected=" + a.Length + " live=" + b.Length);
        }
        return sb.ToString();
    }

    private static string Sha(string path)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }
}
