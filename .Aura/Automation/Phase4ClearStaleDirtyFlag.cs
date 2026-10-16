using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

// Clears the stale scene-level dirty flag on the active scene by reopening it from disk.
//
// Justification, established read-only by Phase4DirtySceneProbe / Phase4RenderSettingsProbe /
// Phase4SignatureProbe before this script ran:
//   1. zero dirty Components in the scene,
//   2. live RenderSettings equal the values serialized in the scene file on disk (all 11 fields),
//   3. the live LevelRoot signature equals the frozen Phase 3 snapshot byte for byte,
//   4. no baked lightmap / occlusion / navmesh data in the scene.
// So the flag is stale editor state, not an authored edit.
public static class Phase4ClearStaleDirtyFlag
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        Scene scene = SceneManager.GetActiveScene();
        string path = scene.path;
        string beforeSha = Sha(path);
        long beforeBytes = new FileInfo(path).Length;
        sb.AppendLine("scene=" + path + " isDirtyBefore=" + scene.isDirty);
        sb.AppendLine("diskShaBefore=" + beforeSha + " bytesBefore=" + beforeBytes);

        if (!scene.isDirty) { sb.AppendLine("RESULT: nothing to do, scene already clean."); return sb.ToString(); }

        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

        Scene active = SceneManager.GetActiveScene();
        string afterSha = Sha(path);
        long afterBytes = new FileInfo(path).Length;
        sb.AppendLine("isDirtyAfter=" + active.isDirty + " name=" + active.name);
        sb.AppendLine("diskShaAfter=" + afterSha + " bytesAfter=" + afterBytes);
        sb.AppendLine("diskUnchanged=" + (afterSha == beforeSha && afterBytes == beforeBytes));
        sb.AppendLine("rootCount=" + active.rootCount);

        bool clean = !active.isDirty;
        sb.AppendLine(clean
            ? "RESULT: PASS - stale dirty flag cleared; the scene file on disk was not rewritten."
            : "RESULT: FAIL - scene is dirty again immediately; something actively writes scene-level state.");
        return sb.ToString();
    }

    private static string Sha(string p)
    {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-", "");
    }
}
