using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Temporary diagnostic: renders the main camera off-screen with individual arcane-floor layers
/// disabled and reports the average floor colour, so each layer's contribution can be attributed
/// with numbers instead of guesses. Read-only: every layer is restored before returning.
/// </summary>
public static class ArcaneFloorLumaProbe
{
    private const string ReportPath = ".Aura/Automation/ArcaneFloor/Luma.txt";
    private const string Level02ReportPath = ".Aura/Automation/ArcaneFloor/Level02Frames.txt";
    private const string NightReportPath = ".Aura/Automation/ArcaneFloor/NightFrame.txt";
    private const string Level01Scene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string Level02Scene = "Assets/Scenes/Level02_CorruptedRuins.unity";

    // Rendered frames go next to Aura's own captures so they can be read back as images.
    private static readonly string CaptureDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AuraForUnity", "CapturedImages");

    public static string Execute()
    {
        var sb = new StringBuilder();
        RenderTexture rt = null;
        try
        {
            Camera cam = Camera.main;
            if (cam == null) { sb.AppendLine("no main camera"); }
            else
            {
                GameObject group = GameObject.Find("LevelRoot/Environment/ArcaneFloor");
                if (group == null) { sb.AppendLine("no ArcaneFloor group"); }

                rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                rt.Create();

                sb.AppendLine("--- children ---");
                if (group != null)
                {
                    foreach (Transform child in group.transform) sb.AppendLine("  " + child.name);
                }

                sb.AppendLine("--- per-layer floor average (r,g,b,luma) ---");
                sb.AppendLine("all enabled      " + Sample(cam, rt, "ArcaneFloor_AllOn.png"));
                if (group != null)
                {
                    SetGroupActive(group, false);
                    sb.AppendLine("all disabled     " + Sample(cam, rt, "ArcaneFloor_AllOff.png"));
                    SetGroupActive(group, true);

                    foreach (Transform child in group.transform)
                    {
                        child.gameObject.SetActive(false);
                        sb.AppendLine(("only-off " + child.name).PadRight(28) + Sample(cam, rt));
                        child.gameObject.SetActive(true);
                    }

                    // Engraving isolation: everything off, engraving alone on.
                    SetGroupActive(group, false);
                    Transform engraving = group.transform.Find("Engraving");
                    if (engraving != null)
                    {
                        engraving.gameObject.SetActive(true);
                        sb.AppendLine("only-on  Engraving".PadRight(28) + Sample(cam, rt, "ArcaneFloor_EngravingOnly.png"));
                        engraving.gameObject.SetActive(false);
                    }
                    else sb.AppendLine("only-on  Engraving            (child not found)");
                    SetGroupActive(group, true);
                }

                sb.AppendLine("captures: " + CaptureDir);

                sb.AppendLine("--- material readback ---");
                foreach (string path in new[]
                {
                    "Assets/Game/Materials/Arcane/Level01/RuneGreat.mat",
                    "Assets/Game/Materials/Arcane/Level01/RuneRingOuter.mat",
                    "Assets/Game/Materials/Arcane/Level01/RuneHover.mat",
                    "Assets/Game/Materials/Arcane/Level01/FlowLane.mat",
                    "Assets/Game/Materials/Arcane/Level01/PulseRingA.mat",
                    "Assets/Game/Materials/Arcane/Level01/Engraving.mat"
                })
                {
                    var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m == null) { sb.AppendLine(path + " MISSING"); continue; }
                    sb.AppendLine($"{m.name} shader={m.shader.name} fade={Read(m, "_Fade")} ringSharp={Read(m, "_RingSharp")} " +
                        $"intensity={Read(m, "_Intensity")} opacity={Read(m, "_Opacity")} mode={Read(m, "_Mode")} strength={Read(m, "_Strength")} " +
                        $"ringCount={Read(m, "_RingCount")} cutInner={Read(m, "_CutInner")}");
                }

                sb.AppendLine("RESULT OK");
            }
        }
        catch (Exception error)
        {
            sb.AppendLine("RESULT FAILED: " + error);
        }
        finally
        {
            if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            Camera cam = Camera.main;
            if (cam != null) cam.targetTexture = null;
            GameObject group = GameObject.Find("LevelRoot/Environment/ArcaneFloor");
            if (group != null) SetGroupActive(group, true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, sb.ToString());
        return "ok";
    }

    private static void SetGroupActive(GameObject group, bool active)
    {
        foreach (Transform child in group.transform) child.gameObject.SetActive(active);
    }

    private static string Sample(Camera cam, RenderTexture rt, string captureName = null)
    {
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;

        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();

        if (!string.IsNullOrEmpty(captureName)) SaveFrame(tex, captureName);

        // Lower half of the frame: the floor the player actually looks at.
        double r = 0, g = 0, b = 0;
        int count = 0;
        for (int y = 20; y < 130; y++)
        {
            for (int x = 120; x < 520; x += 2)
            {
                Color c = tex.GetPixel(x, y);
                r += c.r; g += c.g; b += c.b;
                count++;
            }
        }

        UnityEngine.Object.DestroyImmediate(tex);
        RenderTexture.active = null;
        cam.targetTexture = null;

        if (count == 0) return "(empty)";
        float ar = (float)(r / count), ag = (float)(g / count), ab = (float)(b / count);
        float luma = ar * .2126f + ag * .7152f + ab * .0722f;
        return $"({F(ar)},{F(ag)},{F(ab)}) luma={F(luma)}";
    }

    private static void SaveFrame(Texture2D tex, string fileName)
    {
        Directory.CreateDirectory(CaptureDir);
        byte[] png = tex.EncodeToPNG();
        File.WriteAllBytes(Path.Combine(CaptureDir, fileName), png);
    }

    /// <summary>
    /// Opens Level02, captures the same three frames for comparison, then reopens Level01.
    /// </summary>
    public static string Level02()
    {
        var sb = new StringBuilder();
        RenderTexture rt = null;
        try
        {
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                Level02Scene, UnityEditor.SceneManagement.OpenSceneMode.Single);

            Camera cam = Camera.main;
            if (cam == null) { sb.AppendLine("no main camera in Level02"); }
            else
            {
                GameObject group = GameObject.Find("LevelRoot/Environment/ArcaneFloor");
                if (group == null) sb.AppendLine("no ArcaneFloor group");
                else
                {
                    sb.AppendLine("scene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                    sb.AppendLine("cam=" + cam.transform.position.ToString("0.###") + " fov=" +
                        cam.fieldOfView.ToString("0.###", CultureInfo.InvariantCulture));

                    int children = 0;
                    foreach (Transform child in group.transform) children++;
                    sb.AppendLine("children=" + children);

                    rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                    rt.Create();

                    sb.AppendLine("all enabled      " + Sample(cam, rt, "Level02_AllOn.png"));

                    SetGroupActive(group, false);
                    sb.AppendLine("all disabled     " + Sample(cam, rt, "Level02_AllOff.png"));
                    SetGroupActive(group, true);

                    SetGroupActive(group, false);
                    Transform engraving = group.transform.Find("Engraving");
                    if (engraving != null)
                    {
                        engraving.gameObject.SetActive(true);
                        sb.AppendLine("only-on  Engraving".PadRight(28) + Sample(cam, rt, "Level02_EngravingOnly.png"));
                        engraving.gameObject.SetActive(false);
                    }
                    SetGroupActive(group, true);

                    sb.AppendLine("captures: " + CaptureDir);
                }
            }
            sb.AppendLine("RESULT OK");
        }
        catch (Exception error)
        {
            sb.AppendLine("RESULT FAILED: " + error);
        }
        finally
        {
            if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            try
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    Level01Scene, UnityEditor.SceneManagement.OpenSceneMode.Single);
            }
            catch (Exception error) { sb.AppendLine("restore failed: " + error.Message); }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Level02ReportPath));
        File.WriteAllText(Level02ReportPath, sb.ToString());
        return "ok";
    }

    /// <summary>
    /// Play-mode capture: jumps the authoritative clock to night, forces the lighting presentation,
    /// then renders the frame the player would see.
    /// </summary>
    public static string Night()
    {
        var sb = new StringBuilder();
        RenderTexture rt = null;
        try
        {
            var cycle = UnityEngine.Object.FindFirstObjectByType<JuegoTI.World.DayNightCycle>();
            sb.AppendLine("playMode=" + Application.isPlaying);
            if (cycle == null) sb.AppendLine("no DayNightCycle in scene");
            else
            {
                sb.AppendLine("before state=" + cycle.VisualStateName + " local=" +
                    cycle.LocalTimeOfDay.ToString("0.0", CultureInfo.InvariantCulture));

                JuegoTI.Game.GameSession session = JuegoTI.Game.GameSession.Instance ?? JuegoTI.Game.GameSession.GetOrCreate();
                bool advanced = session != null && session.AdvanceToNextOccurrenceOfTimeOfDay(1260d); // 21:00 local
                cycle.RefreshPresentation();
                sb.AppendLine("advanced=" + advanced + " state=" + cycle.VisualStateName + " local=" +
                    cycle.LocalTimeOfDay.ToString("0.0", CultureInfo.InvariantCulture) +
                    " clock=" + (session != null ? JuegoTI.Game.GameSession.FormatClock(session.CurrentTime) : "n/a"));

                Camera cam = Camera.main;
                if (cam == null) sb.AppendLine("no main camera");
                else
                {
                    rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                    rt.Create();
                    sb.AppendLine("night all-on   " + Sample(cam, rt, "Level01_Play_Night.png"));

                    GameObject group = GameObject.Find("LevelRoot/Environment/ArcaneFloor");
                    if (group != null)
                    {
                        SetGroupActive(group, false);
                        sb.AppendLine("night all-off  " + Sample(cam, rt, "Level01_Play_Night_AllOff.png"));
                        SetGroupActive(group, true);
                    }
                    sb.AppendLine("captures: " + CaptureDir);
                }
            }
            sb.AppendLine("RESULT OK");
        }
        catch (Exception error)
        {
            sb.AppendLine("RESULT FAILED: " + error);
        }
        finally
        {
            if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            Camera cam = Camera.main;
            if (cam != null) cam.targetTexture = null;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(NightReportPath));
        File.WriteAllText(NightReportPath, sb.ToString());
        return "ok";
    }

    private static string Read(Material m, string property)
    {
        if (!m.HasProperty(property)) return "n/a";
        return m.GetFloat(property).ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
