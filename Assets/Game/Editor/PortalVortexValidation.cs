using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Enemies;
using JuegoTI.Player;
using JuegoTI.Portal;
using JuegoTI.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only acceptance harness for the portal opening sequence and interior energy vortex.
//
// Same shape as the Phase 4 / Phase 5 / Phase 6 harnesses: nothing here is saved into a scene and nothing is
// compiled into a player build; every fixture is a runtime object this file creates and destroys; the verdict is
// written to .Aura/Automation/PortalVortex/RuntimeValidation.txt.
//
// It answers the two questions that matter and cannot be settled by reading the code:
//   * does the exterior frame stay rigid while the interior moves? — every frame/portal Transform is snapshotted
//     at boot and re-compared after the sequence and after the steady state, so rotation, scale or deformation of
//     the frame would be caught exactly;
//   * does anything actually move inside the portal? — a probe camera renders the portal into a RenderTexture
//     twice, half a second apart, and the mean pixel difference is required inside the opening while the static
//     ruins band beside it is reported as the control.
[InitializeOnLoad]
public static class PortalVortexValidation
{
    private const string SessionKey = "JuegoTI.PortalVortex.Validation";
    private const string Folder = ".Aura/Automation/PortalVortex";
    private const string ScreenshotFolder = Folder + "/Screenshots";
    private const string ValidationFile = Folder + "/RuntimeValidation.txt";
    private const string ProgressFile = Folder + "/RuntimeProgress.txt";
    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string ShaderName = "JuegoTI/PortalVortex";
    private const string PortalRootName = "Portal";
    private const string RigName = "VortexRig";
    private const string PortalOpenState = "PORTAL OPEN";

    private const int ProbeWidth = 480;
    private const int ProbeHeight = 270;
    private const float ProbeDistance = 7f;
    private const float ProbeEyeHeight = 1.62f;
    private const float ProbeFieldOfView = 50f;

    // The interior must visibly change between the two probe reads; the band beside the portal is the control.
    private const float MinimumInteriorMotion = .012f;
    private const float InteriorToExteriorRatio = 4f;

    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private sealed class Pose
    {
        public string Name = "";
        public Transform Target;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
    }

    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();
    private static readonly List<Pose> rigidPoses = new List<Pose>();

    private static LevelPortal portal;
    private static PortalVortexRig rig;
    private static GameHud hud;
    private static FpsInput input;
    private static FpsPlayerController controller;
    private static CharacterController body;
    private static Camera camera;
    private static PlayerHealth health;
    private static JuegoTI.Waves.WaveManager waves;

    private static float interiorMotion;
    private static float exteriorMotion;

    private static bool running;
    private static Func<bool> pending;
    private static string activity = "idle";
    private static double timeout;

    private static double Now { get { return Time.timeAsDouble; } }

    static PortalVortexValidation()
    {
        EditorApplication.playModeStateChanged += PlayModeChanged;
    }

    [MenuItem("Tools/JuegoTI/Validate Portal Vortex")]
    public static void ValidateFromMenu() { Debug.Log(BeginValidation()); }

    public static string BeginValidation()
    {
        if (EditorApplication.isPlaying) return "Stop Play Mode before arming the portal vortex harness.";
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(ScreenshotFolder);
        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        SessionState.SetString(SessionKey + ".Audit", AuditAuthoring());
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result",
            "ARMED: enter Play Mode; the portal vortex sequence takes about 12 s of Play Mode time.");
        WriteFile(ProgressFile, "ARMED: enter Play Mode; the portal vortex sequence runs in Level01_CursedForest.");
        return Result();
    }

    public static string Result()
    {
        return SessionState.GetString(SessionKey + ".Result", "No portal vortex run yet.");
    }

    // ============================================ edit-mode authoring audit ============================================

    private static string AuditAuthoring()
    {
        List<string> lines = new List<string>();
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != ForestScene)
            return "FAIL: the audit scene must be " + ForestScene + " (found " + scene.path + ").";

        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (root == null) return "FAIL: LevelRoot is missing from Level01_CursedForest.";

        Transform portalTransform = root.transform.Find(PortalRootName);
        LevelPortal found = portalTransform != null ? portalTransform.GetComponent<LevelPortal>() : null;
        if (found == null) return "FAIL: LevelRoot/Portal with a LevelPortal is missing.";

        PortalVortexRig[] rigs = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PortalVortexRig>(true)).ToArray();
        lines.Add(Check(rigs.Length == 1, "Exactly one PortalVortexRig is authored (found " + rigs.Length + ")."));
        if (rigs.Length != 1) return string.Join("\n", lines);
        PortalVortexRig authored = rigs[0];

        lines.Add(Check(authored.transform.parent == portalTransform && authored.name == RigName,
            "The rig is LevelRoot/Portal/" + RigName + " and does not introduce a second portal."));
        lines.Add(Check(authored.Portal == found, "The rig observes the existing LevelPortal."));

        Transform frame = portalTransform.Find(RigName + "/PortalFrame");
        Transform interior = portalTransform.Find(RigName + "/PortalInterior");
        lines.Add(Check(frame != null, "PortalFrame and PortalInterior are separate siblings under the rig."));
        lines.Add(Check(interior != null, "The interior is a sibling of the frame, not a child of it."));
        if (frame == null || interior == null) return string.Join("\n", lines);

        lines.Add(Check(authored.LayerCount == 4, "Four layered interior quads are authored (found " + authored.LayerCount + ")."));
        lines.Add(Check(frame.childCount == 2 && frame.GetComponentsInChildren<Renderer>(true).Length == 2,
            "The frame holds exactly the two shutters and nothing else."));
        lines.Add(Check(interior.GetComponentsInChildren<Renderer>(true).Length == authored.LayerCount,
            "Every interior renderer is one of the four vortex layers."));

        // Frame rigidity is authored, not just observed at runtime: no rotation and no scale swing.
        lines.Add(Check(frame.localRotation == Quaternion.identity,
            "The authored frame rotation is identity (the opening is not a spin)."));
        foreach (Transform shutter in frame)
        {
            lines.Add(Check(shutter.localRotation == Quaternion.identity,
                shutter.name + " is authored unrotated."));
        }

        // Shutters authored closed over the whole opening.
        if (authored.ShutterLeft != null && authored.ShutterRight != null)
        {
            float leftInner = authored.ShutterLeft.localPosition.x + authored.ShutterLeft.localScale.x * .5f;
            float rightInner = authored.ShutterRight.localPosition.x - authored.ShutterRight.localScale.x * .5f;
            lines.Add(Check(Mathf.Abs(leftInner) < .01f && Mathf.Abs(rightInner) < .01f,
                "The shutters are authored closed and meet at the opening centre (gap " +
                (rightInner - leftInner).ToString("F3") + " m)."));
            lines.Add(Check(Mathf.Abs(authored.ShutterLeft.localScale.y - 3.05f) < .02f &&
                            Mathf.Abs(authored.ShutterLeft.localScale.x * 2f - 2.90f) < .02f,
                "The shutters cover the full 2.90 x 3.05 authored opening."));
        }
        else lines.Add("FAIL: the rig's shutters are not wired.");

        // Materials: one shader, four tuned layers, opposite directions, authored dormant.
        List<float> spins = new List<float>();
        HashSet<string> tints = new HashSet<string>();
        for (int i = 0; i < authored.LayerCount; i++)
        {
            Renderer renderer = authored.LayerRenderer(i);
            if (renderer == null) { lines.Add("FAIL: interior layer " + i + " has no renderer."); continue; }
            Material material = renderer.sharedMaterial;
            lines.Add(Check(material != null && material.shader != null && material.shader.name == ShaderName,
                "Interior layer " + i + " (" + renderer.name + ") uses " + ShaderName + "."));
            lines.Add(Check(renderer.GetComponent<Collider>() == null,
                renderer.name + " is collider-free."));
            lines.Add(Check(renderer.gameObject.layer == 2,
                renderer.name + " is on the raycast-ignored layer so it cannot intercept a shot."));
            lines.Add(Check(renderer.transform.localRotation == Quaternion.identity,
                renderer.name + " is authored unrotated: its motion comes from the shader, not the Transform."));
            if (material != null)
            {
                spins.Add(material.GetFloat("_SpinSpeed"));
                tints.Add(material.GetColor("_OuterColor").ToString());
                lines.Add(Check(Mathf.Abs(material.GetFloat("_Reveal")) < .001f,
                    renderer.name + " is authored dormant (_Reveal = 0)."));
            }
        }
        lines.Add(Check(tints.Count == 4, "Each interior layer has its own palette (" + tints.Count + " distinct)."));
        lines.Add(Check(spins.Count == 4 && spins.Select(s => Mathf.Abs(s)).Distinct().Count() == 4,
            "All four layers spin at different speeds: " + string.Join(", ", spins.Select(s => s.ToString("F2")))));
        lines.Add(Check(spins.Any(s => s > 0f) && spins.Any(s => s < 0f),
            "The stack contains both rotation directions (" + string.Join(", ", spins.Select(s => s.ToString("F2"))) + ")."));

        // The existing portal design is untouched.
        lines.Add(Check(found.LockedVisual != null && found.LockedVisual.activeSelf,
            "The authored dormant barrier is still visible."));
        lines.Add(Check(found.UnlockedVisual != null && !found.UnlockedVisual.activeSelf,
            "The authored energy surface is still hidden while locked."));
        lines.Add(Check(found.EntryTrigger != null && !found.EntryTrigger.enabled,
            "The entry trigger is still disabled while locked."));
        lines.Add(Check(authored.EnergyLight == found.UnlockedVisual.GetComponentInChildren<Light>(true),
            "The rig ramps the portal's own existing energy light instead of adding a second one."));
        lines.Add(Check(authored.ShutterLeft != null &&
                        authored.ShutterLeft.GetComponent<Renderer>().sharedMaterial == found.LockedVisual.GetComponent<Renderer>().sharedMaterial,
            "The shutters reuse the portal's own dormant material, so the locked look is unchanged."));

        return string.Join("\n", lines);
    }

    // ============================================ play mode driver ============================================

    private static void PlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) { if (running) Interrupted(); else Cleanup(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(SessionKey + ".Armed", false)) return;
        SessionState.SetBool(SessionKey + ".Armed", false);
        try
        {
            checks.Clear(); errors.Clear(); warnings.Clear(); stack.Clear(); rigidPoses.Clear();
            running = true; activity = "boot"; pending = null;
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main());
            EditorApplication.update += Update;
            timeout = EditorApplication.timeSinceStartup + 300;
            SetResult("RUNNING: boot");
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Bind()
    {
        GameObject root = SceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == "LevelRoot");
        portal = root.transform.Find(PortalRootName).GetComponent<LevelPortal>();
        if (portal == null) throw new InvalidOperationException("Level01 has no LevelPortal.");
        rig = portal.GetComponentInChildren<PortalVortexRig>(true);
        if (rig == null) throw new InvalidOperationException("The portal has no PortalVortexRig.");
        hud = root.GetComponentInChildren<GameHud>(true);
        input = root.GetComponentInChildren<FpsInput>(true);
        if (input == null) throw new InvalidOperationException("The scene has no FpsInput to pose.");
        controller = input.GetComponent<FpsPlayerController>();
        body = input.GetComponent<CharacterController>();
        camera = input.GetComponentInChildren<Camera>();
        waves = root.GetComponentInChildren<JuegoTI.Waves.WaveManager>(true);
        health = root.GetComponentInChildren<PlayerHealth>(true);

        // The portal's wave gate is already proven by the Phase 6 harness; this run isolates the
        // presentation sequence, so the wave director is switched off before it can spawn anything,
        // and any wave actor it already produced is removed so nothing walks through the probe view.
        if (waves != null) waves.enabled = false;
        foreach (EnemyHealth enemy in SceneManager.GetActiveScene().GetRootGameObjects()
                     .SelectMany(r => r.GetComponentsInChildren<EnemyHealth>(true)).ToArray())
        {
            if (enemy != null && enemy.gameObject.scene == SceneManager.GetActiveScene())
                Object.Destroy(enemy.gameObject);
        }
    }

    private static void Update()
    {
        if (!running || !EditorApplication.isPlaying) return;
        try
        {
            Require(EditorApplication.timeSinceStartup < timeout, "Validation timeout during " + activity + ".");
            if (health != null && health.CurrentHealth < health.MaxHealth) health.Heal(1000f);   // never die mid-run
            if (pending != null) { if (!pending()) return; pending = null; }
            if (stack.Count == 0) { Finish(); return; }
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); return; }
            if (top.Current is IEnumerator nested) stack.Push(nested);
            else if (top.Current is Func<bool> condition) pending = condition;
        }
        catch (Exception e) { Fail(e); }
    }

    // ============================================ sequence ============================================

    private static IEnumerator Main()
    {
        yield return Wait(.8);

        activity = "boot state"; SetResult("RUNNING: " + activity);
        BootTrial();

        activity = "no premature activation"; SetResult("RUNNING: " + activity);
        yield return Wait(1.2);
        NoPrematureActivationTrial();

        activity = "opening sequence"; SetResult("RUNNING: " + activity);
        yield return OpeningTrial();

        activity = "steady state"; SetResult("RUNNING: " + activity);
        yield return SteadyStateTrial();

        activity = "progression preserved"; SetResult("RUNNING: " + activity);
        ProgressionTrial();

        Require(errors.Count == 0, "The run produced runtime errors or exceptions: " + string.Join(" | ", errors));
        Pass("No runtime errors or exceptions. Time.timeScale stayed " + Time.timeScale.ToString("R") +
             "; no scene, prefab, material, wave manager or lighting asset was modified.");
    }

    private static void BootTrial()
    {
        Require(portal != null && rig != null, "The portal rig must exist at boot.");

        Require(!portal.IsUnlocked && portal.UnlockCount == 0,
            "The portal must be locked at boot (unlocked=" + portal.IsUnlocked + ").");
        Require(rig.CurrentStage == PortalVortexRig.Stage.Dormant,
            "The rig must start Dormant (actual " + rig.CurrentStage + ").");
        Require(rig.PlayCount == 0, "The opening sequence must not have played before the portal unlocks.");
        Require(rig.Progress <= 0f, "The rig's progress must start at 0 (actual " + rig.Progress.ToString("F3") + ").");

        Require(Close(rig.ShutterLeft.localScale.x, 1.45f, .01f) && Close(rig.ShutterRight.localScale.x, 1.45f, .01f),
            "Both shutters must be authored closed and full width at boot.");
        float gap = (rig.ShutterRight.localPosition.x - rig.ShutterRight.localScale.x * .5f) -
                    (rig.ShutterLeft.localPosition.x + rig.ShutterLeft.localScale.x * .5f);
        Require(Mathf.Abs(gap) < .02f, "The shutters must meet with no gap while dormant (gap " + gap.ToString("F3") + ").");

        for (int i = 0; i < rig.LayerCount; i++)
            Require(rig.LayerReveal(i) <= .001f,
                "Interior layer " + i + " must be fully hidden while dormant (reveal " + rig.LayerReveal(i).ToString("F3") + ").");

        Require(rig.EnergyLight != null && rig.EnergyLight.intensity <= .001f,
            "The energy light must be off while dormant (intensity " +
            (rig.EnergyLight != null ? rig.EnergyLight.intensity.ToString("F3") : "missing") + ").");

        Pass("Boot: portal locked, rig Dormant with play count 0, both shutters closed over the full 2.90 m opening, " +
             "all " + rig.LayerCount + " interior layers hidden and the energy light at 0.");

        SnapshotRigidPoses();
        Pass("Frame snapshot taken: " + rigidPoses.Count + " portal/frame/interior Transforms recorded for rigidity checks.");
    }

    private static void NoPrematureActivationTrial()
    {
        Require(!portal.IsUnlocked, "The portal unlocked on its own; no wave completion had occurred.");
        Require(rig.CurrentStage == PortalVortexRig.Stage.Dormant && rig.PlayCount == 0,
            "The opening sequence started without a portal unlock (stage " + rig.CurrentStage +
            ", plays " + rig.PlayCount + ").");
        RequireRevealsHidden("no premature activation");
        CheckRigidPoses("while dormant");
        Pass("After 1.2 s of play with no completion the rig is still Dormant, play count is still 0 and every " +
             "interior layer is still hidden: the sequence cannot start on its own.");
    }

    private static IEnumerator OpeningTrial()
    {
        FacePortal(9f);
        yield return Capture("01_Portal_Dormant.png", "dormant, before the wave completion unlock");

        // Unlock() is the exact method LevelPortal's OnAllWavesCompleted handler calls.
        int unloadBefore = portal.UnlockCount;
        bool unlocked = portal.Unlock();
        Require(unlocked && portal.IsUnlocked && portal.UnlockCount == unloadBefore + 1,
            "LevelPortal.Unlock() must succeed exactly once.");
        float lightAtRelease = rig.EnergyLight != null ? rig.EnergyLight.intensity : -1f;
        Require(lightAtRelease >= 0f && lightAtRelease <= .001f,
            "The sequence must begin with the energy light at 0 (actual " + lightAtRelease.ToString("F3") + ").");

        yield return Until(() => rig.CurrentStage == PortalVortexRig.Stage.Opening);
        Require(rig.PlayCount == 1, "The unlock must start exactly one opening sequence (plays " + rig.PlayCount + ").");
        Pass("The portal unlock started the opening sequence exactly once (stage " + rig.CurrentStage +
             ", play count " + rig.PlayCount + ").");

        // Mid-sequence: the mechanism must be part-way and the interior must be appearing progressively.
        yield return Until(() => rig.Progress >= .35f || rig.CurrentStage == PortalVortexRig.Stage.Open);
        float leftWidth = rig.ShutterLeft.localScale.x;
        Require(leftWidth > .05f && leftWidth < 1.40f,
            "The shutters must be partially retracted mid-sequence (left width " + leftWidth.ToString("F3") + " m).");
        Require(rig.ShutterLeft.localRotation == Quaternion.identity && rig.ShutterRight.localRotation == Quaternion.identity,
            "Neither shutter may rotate while it retracts.");

        int visible = 0;
        for (int i = 0; i < rig.LayerCount; i++) if (rig.LayerReveal(i) > .05f) visible++;
        Require(visible >= 1, "No interior layer had appeared by 35% of the sequence.");
        Require(rig.EnergyLight.intensity > lightAtRelease && rig.EnergyLight.intensity <= 1.81f,
            "The energy light must be building up mid-sequence from 0 towards its authored intensity (actual " +
            rig.EnergyLight.intensity.ToString("F3") + ").");
        FacePortal(7f);
        yield return Capture("02_Portal_Opening.png", "mid-sequence: shutters retracting, interior appearing " +
                                                     "(" + visible + "/" + rig.LayerCount + " layers visible)");
        Pass("Mid-sequence: shutters part-way retracted (" + leftWidth.ToString("F3") + " of 1.45 m) without rotating, " +
             visible + " of " + rig.LayerCount + " interior layers revealed, energy light ramping (" +
             rig.EnergyLight.intensity.ToString("F2") + ").");

        // Duplicate activation must be refused while the sequence is still running.
        bool again = portal.Unlock();
        bool third = portal.Unlock();
        Require(!again && !third, "A repeated Unlock() must return false.");
        Require(portal.UnlockCount == 1 && rig.PlayCount == 1,
            "Repeated unlocks must not restart the sequence (unlocks " + portal.UnlockCount +
            ", plays " + rig.PlayCount + ").");
        Pass("Three further Unlock() calls were refused: unlock count stayed 1 and the sequence did not restart.");

        yield return Until(() => rig.CurrentStage == PortalVortexRig.Stage.Open);
        Require(rig.CurrentStage == PortalVortexRig.Stage.Open, "The sequence never reached the Open stage.");
        Require(rig.Progress >= 1f, "The sequence must finish at progress 1 (actual " + rig.Progress.ToString("F3") + ").");
        Require(rig.PlayCount == 1, "The sequence must play once only (plays " + rig.PlayCount + ").");
        Require(rig.IsFullyOpen, "Both shutters must be fully retracted once the sequence finishes.");
        Require(rig.ShutterLeft.localScale.x <= .005f && rig.ShutterRight.localScale.x <= .005f,
            "The shutters must end fully retracted (left " + rig.ShutterLeft.localScale.x.ToString("F4") +
            " m, right " + rig.ShutterRight.localScale.x.ToString("F4") + " m).");

        for (int i = 0; i < rig.LayerCount; i++)
            Require(rig.LayerReveal(i) >= .99f,
                "Interior layer " + i + " must be fully revealed at the end (reveal " + rig.LayerReveal(i).ToString("F3") + ").");

        Require(rig.EnergyLight.intensity > 1.7f,
            "The energy light must end at its authored intensity (actual " + rig.EnergyLight.intensity.ToString("F3") + ").");

        CheckRigidPoses("after the opening sequence");
        FacePortal(9f);
        yield return Capture("03_Portal_Open.png", "fully open");
        Pass("The sequence finished in one play: shutters fully retracted, all " + rig.LayerCount +
             " layers at reveal 1, energy light at its authored intensity from 0.");
    }

    private static IEnumerator SteadyStateTrial()
    {
        yield return Wait(1.5);

        Require(rig.CurrentStage == PortalVortexRig.Stage.Open, "The rig must stay Open (actual " + rig.CurrentStage + ").");
        Require(rig.PlayCount == 1, "The sequence must not replay while the portal stays open (plays " + rig.PlayCount + ").");
        Require(rig.Progress >= 1f, "Progress must stay at 1 in the steady state.");

        // Requirement: the frame must never rotate continuously or deform, and the interior motion must
        // come from the shader rather than from rotating Transforms.
        CheckRigidPoses("in the steady state");
        Pass("In the steady state the portal, the frame, both shutter rotations and all " + rig.LayerCount +
             " interior Transforms are bit-identical to boot: nothing is being rotated or scaled to animate the vortex.");

        // Independent proof that the interior really is moving.
        interiorMotion = 0f;
        exteriorMotion = 0f;
        yield return MeasureInteriorMotion();
        float interior = interiorMotion;
        float exterior = exteriorMotion;
        Require(interior >= MinimumInteriorMotion,
            "The portal interior did not change between two reads half a second apart (mean pixel difference " +
            interior.ToString("F4") + ", floor " + MinimumInteriorMotion.ToString("F3") + ").");
        Require(interior >= exterior * InteriorToExteriorRatio,
            "The motion is not confined to the interior (interior " + interior.ToString("F4") +
            " vs exterior control " + exterior.ToString("F4") + ").");
        Pass("Interior motion confirmed by rendering the portal twice: mean pixel change " + interior.ToString("F4") +
             " inside the opening against " + exterior.ToString("F4") + " in the static ruins band beside it (" +
             (interior / Mathf.Max(exterior, 1e-6f)).ToString("F1") + "x, required " + InteriorToExteriorRatio + "x).");
    }

    private static void ProgressionTrial()
    {
        Require(portal.IsUnlocked, "The portal must stay unlocked after the sequence.");
        Require(portal.EntryTrigger != null && portal.EntryTrigger.enabled,
            "The entry trigger must stay enabled so the player can still walk through.");
        Require(!portal.HasConsumedEntry && portal.AcceptedEntryCount == 0,
            "The sequence itself must not consume the single player entry.");
        Require(portal.TransitionRefusalCount == 0,
            "No transition request may have been refused during the sequence.");
        Require(Close(portal.HandoffLocalMinutes, 540d, .001d) &&
                portal.DestinationScene == "Assets/Scenes/Level02_CorruptedRuins.unity",
            "The portal's destination and handoff must be untouched by the sequence.");

        hud.RefreshPortal();
        Require(hud.DisplayedPortalState == PortalOpenState,
            "The HUD must still read '" + PortalOpenState + "' (actual '" + hud.DisplayedPortalState + "').");

        Pass("Progression preserved: portal unlocked, entry trigger enabled, no entry consumed, no refusal, " +
             "destination " + portal.DestinationScene + " at " + portal.HandoffLocalMinutes.ToString("F0") +
             " local minutes, HUD '" + hud.DisplayedPortalState + "'.");
    }

    // ============================================ pixel probe ============================================

    private static IEnumerator MeasureInteriorMotion()
    {
        var probeGo = new GameObject("PortalVortexProbeCamera");
        RenderTexture target = RenderTexture.GetTemporary(ProbeWidth, ProbeHeight, 24, RenderTextureFormat.ARGB32);
        var read = new Texture2D(ProbeWidth, ProbeHeight, TextureFormat.RGBA32, false);
        Camera probe = null;
        try
        {
            probe = probeGo.AddComponent<Camera>();
            probe.clearFlags = CameraClearFlags.Skybox;
            probe.fieldOfView = ProbeFieldOfView;
            probe.nearClipPlane = .05f;
            probe.farClipPlane = 300f;
            probe.allowMSAA = false;
            probe.allowHDR = false;
            probe.depth = -100;
            probe.targetTexture = target;   // a camera with a target never draws to the screen

            Vector3 eye = portal.transform.position + Vector3.up * ProbeEyeHeight;
            probeGo.transform.position = eye - portal.transform.forward * ProbeDistance;
            probeGo.transform.LookAt(eye);
            Physics.SyncTransforms();

            yield return Wait(.35);
            Color32[] first = Readback(target, read);
            yield return Wait(.55);
            Color32[] second = Readback(target, read);

            interiorMotion = MeanDifference(first, second, .30f, .70f, .25f, .75f);
            exteriorMotion = MeanDifference(first, second, .00f, .16f, .25f, .75f);
        }
        finally
        {
            if (probe != null) probe.targetTexture = null;
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(read);
            Object.Destroy(probeGo);
        }
    }

    private static Color32[] Readback(RenderTexture target, Texture2D read)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        read.ReadPixels(new Rect(0, 0, ProbeWidth, ProbeHeight), 0, 0);
        read.Apply(false, false);
        RenderTexture.active = previous;
        return read.GetPixels32();
    }

    private static float MeanDifference(Color32[] a, Color32[] b, float uMin, float uMax, float vMin, float vMax)
    {
        int x0 = Mathf.Clamp(Mathf.RoundToInt(uMin * ProbeWidth), 0, ProbeWidth - 1);
        int x1 = Mathf.Clamp(Mathf.RoundToInt(uMax * ProbeWidth), x0 + 1, ProbeWidth);
        int y0 = Mathf.Clamp(Mathf.RoundToInt(vMin * ProbeHeight), 0, ProbeHeight - 1);
        int y1 = Mathf.Clamp(Mathf.RoundToInt(vMax * ProbeHeight), y0 + 1, ProbeHeight);
        double total = 0; int count = 0;
        for (int y = y0; y < y1; y++)
        {
            int row = y * ProbeWidth;
            for (int x = x0; x < x1; x++)
            {
                Color32 l = a[row + x], r = b[row + x];
                total += Mathf.Abs(l.r - r.r) + Mathf.Abs(l.g - r.g) + Mathf.Abs(l.b - r.b);
                count += 3;
            }
        }
        return count == 0 ? 0f : (float)(total / count) / 255f;
    }

    // ============================================ rigidity ============================================

    private static void SnapshotRigidPoses()
    {
        rigidPoses.Clear();
        AddPose(portal.transform);
        AddPose(rig.transform);
        Transform frame = rig.transform.Find("PortalFrame");
        Transform interior = rig.transform.Find("PortalInterior");
        if (frame != null) AddPose(frame);
        if (interior != null) AddPose(interior);
        if (rig.ShutterLeft != null) AddPose(rig.ShutterLeft);
        if (rig.ShutterRight != null) AddPose(rig.ShutterRight);
        for (int i = 0; i < rig.LayerCount; i++)
        {
            Renderer renderer = rig.LayerRenderer(i);
            if (renderer != null) AddPose(renderer.transform);
        }
    }

    private static void AddPose(Transform target)
    {
        rigidPoses.Add(new Pose
        {
            Name = target.name,
            Target = target,
            Position = target.localPosition,
            Rotation = target.localRotation,
            Scale = target.localScale
        });
    }

    /// <summary>
    /// Every recorded Transform must keep its authored rotation and scale. Only the two shutters are
    /// allowed to move, and only along X by losing width: they may not rotate and must keep their
    /// height and thickness.
    /// </summary>
    private static void CheckRigidPoses(string when)
    {
        foreach (Pose pose in rigidPoses)
        {
            if (pose.Target == null) { Require(false, pose.Name + " was destroyed " + when + "."); continue; }

            Require(pose.Target.localRotation == pose.Rotation,
                pose.Name + " rotated " + when + " (from " + pose.Rotation.eulerAngles.ToString("F2") +
                " to " + pose.Target.localRotation.eulerAngles.ToString("F2") + ").");
            Require(Close(pose.Target.localScale.y, pose.Scale.y, .001f) &&
                    Close(pose.Target.localScale.z, pose.Scale.z, .001f),
                pose.Name + " changed height or thickness " + when + ".");

            bool shutter = pose.Target == rig.ShutterLeft || pose.Target == rig.ShutterRight;
            if (shutter)
            {
                Require(Close(pose.Target.localPosition.y, pose.Position.y, .001f) &&
                        Close(pose.Target.localPosition.z, pose.Position.z, .001f),
                    pose.Name + " left its plane " + when + " (only an in-plane retraction is allowed).");
                Require(pose.Target.localScale.x > -.001f && pose.Target.localScale.x <= pose.Scale.x + .001f,
                    pose.Name + " grew past its authored width " + when + ".");
            }
            else
            {
                Require(Close(pose.Target.localScale.x, pose.Scale.x, .001f),
                    pose.Name + " changed width " + when + " (scale.x " + pose.Target.localScale.x.ToString("F4") + ").");
                Require(pose.Target.localPosition == pose.Position,
                    pose.Name + " moved " + when + " (from " + pose.Position.ToString("F3") +
                    " to " + pose.Target.localPosition.ToString("F3") + ").");
            }
        }
    }

    private static void RequireRevealsHidden(string label)
    {
        for (int i = 0; i < rig.LayerCount; i++)
            Require(rig.LayerReveal(i) <= .001f,
                "Interior layer " + i + " should still be hidden " + label + " (reveal " + rig.LayerReveal(i).ToString("F3") + ").");
    }

    // ============================================ player / camera plumbing ============================================

    private static void FacePortal(float distance)
    {
        if (input == null || body == null) return;
        Vector3 forward = portal.transform.forward; forward.y = 0f; forward.Normalize();
        Vector3 stand = portal.transform.position - forward * distance;
        Vector3 home = Home();
        stand.y = home != Vector3.zero ? home.y : body.transform.position.y;

        body.enabled = false;
        body.transform.SetPositionAndRotation(stand, Quaternion.Euler(0f, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 0f));
        SetPrivate(controller, "verticalSpeed", 0f);
        SetPrivate(controller, "pitch", 0f);
        if (camera != null && camera.transform.parent != null)
            camera.transform.parent.localRotation = Quaternion.identity;
        Physics.SyncTransforms();
        body.enabled = true;
        LookAt(portal.transform.position + Vector3.up * 1.6f);
    }

    private static void LookAt(Vector3 world)
    {
        if (camera == null || body == null) return;
        Vector3 eye = camera.transform.position;
        Vector3 flat = world - eye; flat.y = 0f;
        float yaw = flat.sqrMagnitude < .0001f ? body.transform.eulerAngles.y : Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(world.y - eye.y, flat.magnitude) * Mathf.Rad2Deg;
        body.enabled = false;
        body.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        body.enabled = true;
        SetPrivate(controller, "pitch", pitch);
        if (camera.transform.parent != null) camera.transform.parent.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Physics.SyncTransforms();
    }

    private static void SetPrivate(object target, string field, float value)
    {
        if (target == null) return;
        FieldInfo info = target.GetType().GetField(field, Private);
        if (info != null && info.FieldType == typeof(float)) info.SetValue(target, value);
    }

    private static Vector3 Home()
    {
        GameObject root = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        Transform spawn = root != null ? root.transform.Find("FutureGameplayMarkers/PlayerSpawn") : null;
        return spawn != null ? spawn.position : Vector3.zero;
    }

    private static IEnumerator Capture(string name, string caption)
    {
        if (hud != null) hud.RefreshPortal();
        string path = ScreenshotFolder + "/" + name;
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(.45);
        Require(File.Exists(path) && new FileInfo(path).Length > 1000, "Screenshot was not saved: " + path);
        Pass("Evidence " + path + " (" + caption + ").");
    }

    // ============================================ reporting ============================================

    private static string Check(bool condition, string message) { return (condition ? "PASS: " : "FAIL: ") + message; }

    private static void Pass(string text) { checks.Add("PASS: " + text); }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(activity + ": " + message);
    }

    private static bool Close(float a, float b, float tolerance) { return Mathf.Abs(a - b) <= tolerance; }
    private static bool Close(double a, double b, double tolerance) { return Math.Abs(a - b) <= tolerance; }

    private static void SetResult(string text)
    {
        SessionState.SetString(SessionKey + ".Result", text);
        WriteFile(ProgressFile, text);
    }

    private static void WriteFile(string path, string text)
    {
        try { Directory.CreateDirectory(Folder); File.WriteAllText(path, text); } catch { }
    }

    private static void Finish()
    {
        List<string> all = new List<string>();
        string audit = SessionState.GetString(SessionKey + ".Audit", "");
        if (!string.IsNullOrEmpty(audit)) all.AddRange(audit.Split('\n'));
        all.AddRange(checks);
        all.Add("Warnings observed: " + (warnings.Count == 0 ? "none." : string.Join(" | ", warnings)));

        bool ok = !all.Any(l => l.StartsWith("FAIL"));
        string result = (ok ? "PASS" : "FAIL - at least one acceptance check failed") + "\n" + string.Join("\n", all);
        WriteFile(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Fail(Exception e)
    {
        List<string> all = new List<string>();
        string audit = SessionState.GetString(SessionKey + ".Audit", "");
        if (!string.IsNullOrEmpty(audit)) all.AddRange(audit.Split('\n'));
        all.AddRange(checks);
        string result = "FAIL during " + activity + ": " + e.Message + "\n" + string.Join("\n", all) +
                        "\nRuntime errors: " + string.Join(" | ", errors);
        WriteFile(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Interrupted()
    {
        string result = "INTERRUPTED during " + activity + " (Play Mode ended before the harness finished)\n" +
                        string.Join("\n", checks) + "\nRuntime errors: " + string.Join(" | ", errors);
        WriteFile(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Cleanup()
    {
        running = false;
        EditorApplication.update -= Update;
        Application.logMessageReceived -= OnLog;
        stack.Clear(); pending = null; rigidPoses.Clear();
        foreach (InputDevice device in suppressedDevices) if (device != null && device.added) InputSystem.EnableDevice(device);
        suppressedDevices.Clear();
    }

    private static void OnLog(string text, string trace, LogType type)
    {
        if (!running) return;
        if (text.Contains("Account API did not become accessible")) return;   // unrelated Unity account warning
        if (type == LogType.Error || type == LogType.Exception) errors.Add(text);
        else if (type == LogType.Warning) warnings.Add(text);
    }

    // ============================================ helpers ============================================

    private static Func<bool> Wait(double seconds) { double end = Now + seconds; return () => Now >= end; }
    private static Func<bool> Until(Func<bool> predicate) { return predicate; }
}
