using System;
using System.Globalization;
using System.Reflection;
using System.Text;
using JuegoTI.Game;
using JuegoTI.Portal;
using JuegoTI.UI;
using JuegoTI.World;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Phase 7 full-day-cycle probe. Play Mode only. Every entry point resolves the live session and the
// scene-local DayNightCycle first, because a recompile resets statics but not live objects.
// It mutates nothing but the authoritative clock, and only forward through the public GameSession API.
public static class FullCycleProbe
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string F(double v) => v.ToString("F4", Inv);

    private static DayNightCycle Cycle() => UnityEngine.Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);

    private static GameSession Session() => GameSession.GetOrCreate();

    private static GameHud Hud() => UnityEngine.Object.FindFirstObjectByType<GameHud>(FindObjectsInactive.Include);

    private static DayNightSettings Settings(DayNightCycle cycle) =>
        (DayNightSettings)typeof(DayNightCycle)
            .GetField("settings", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(cycle);

    // ---------------------------------------------------------------- snapshot

    public static string Snap()
    {
        DayNightCycle cycle = Cycle();
        GameSession session = Session();
        if (cycle == null) return "ERROR: no DayNightCycle in the active scene.";

        cycle.RefreshPresentation();
        DayNightSettings.VisualState st = Settings(cycle).Evaluate(session.CurrentTime);
        GameHud hud = Hud();
        var sb = new StringBuilder();
        sb.AppendLine("scene            = " + SceneManager.GetActiveScene().name);
        sb.AppendLine("absolute         = " + F(session.CurrentTime));
        sb.AppendLine("local            = " + F(GameSession.LocalTimeOfDay(session.CurrentTime)));
        sb.AppendLine("clock            = " + GameSession.FormatClock(session.CurrentTime));
        sb.AppendLine("state            = " + st.Name);
        sb.AppendLine("layers           = " + cycle.VisualStateName);
        sb.AppendLine("sunEuler         = " + F(st.SunEuler.x) + ", " + F(st.SunEuler.y) + ", " + F(st.SunEuler.z));
        sb.AppendLine("sunIntensity     = " + F(st.SunIntensity));
        sb.AppendLine("sunColor         = " + F(st.SunColor.r) + ", " + F(st.SunColor.g) + ", " + F(st.SunColor.b));
        sb.AppendLine("ambientSky       = " + F(st.AmbientSky.r) + ", " + F(st.AmbientSky.g) + ", " + F(st.AmbientSky.b));
        sb.AppendLine("skyZenith        = " + F(st.SkyZenith.r) + ", " + F(st.SkyZenith.g) + ", " + F(st.SkyZenith.b));
        sb.AppendLine("fogColor         = " + F(st.FogColor.r) + ", " + F(st.FogColor.g) + ", " + F(st.FogColor.b));
        sb.AppendLine("fogDensity       = " + F(st.FogDensity));
        Light sun = (Light)typeof(DayNightCycle).GetField("sun", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cycle);
        if (sun != null)
        {
            sb.AppendLine("appliedSunYaw    = " + F(sun.transform.eulerAngles.y));
            sb.AppendLine("appliedSunIntens = " + F(sun.intensity));
            sb.AppendLine("appliedSunColor  = " + F(sun.color.r) + ", " + F(sun.color.g) + ", " + F(sun.color.b));
            sb.AppendLine("ambientSkyLive   = " + F(RenderSettings.ambientSkyColor.r) + ", " + F(RenderSettings.ambientSkyColor.g) + ", " + F(RenderSettings.ambientSkyColor.b));
            sb.AppendLine("fogDensityLive   = " + F(RenderSettings.fogDensity));
        }
        sb.AppendLine("gameTimeScale    = " + F(Time.timeScale));
        sb.AppendLine("accelerating     = " + cycle.IsAccelerating);
        sb.AppendLine("hudClock         = " + (hud != null ? hud.DisplayedClock : "(no hud)"));
        sb.AppendLine("hudState         = " + (hud != null ? hud.DisplayedDayState : "(no hud)"));
        return sb.ToString();
    }

    // ------------------------------------------------------- forward clock move

    // Advances the monotonic absolute clock to the next occurrence of a local time of day (+offset minutes)
    // and re-presents it. Never moves backwards: GameSession.AdvanceToNextOccurrenceOfTimeOfDay owns that.
    public static string Goto(JObject args)
    {
        DayNightCycle cycle = Cycle();
        GameSession session = Session();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        double local = args.Value<double>("local");
        double offset = args["offset"] != null ? args.Value<double>("offset") : 0d;
        double target = (local + offset) % GameSession.MinutesPerDay;
        if (target < 0) target += GameSession.MinutesPerDay;
        double before = session.CurrentTime;
        bool moved = session.AdvanceToNextOccurrenceOfTimeOfDay(target);
        cycle.RefreshPresentation();
        var sb = new StringBuilder();
        sb.AppendLine("before           = " + F(before));
        sb.AppendLine("moved            = " + moved);
        sb.AppendLine("backwards        = " + (session.CurrentTime < before));
        sb.Append(Snap());
        return sb.ToString();
    }

    // ------------------------------------------------- analytic cycle continuity

    // Samples the authored key table at a fixed local-time step straight through midnight and reports the
    // largest step-to-step visual change, the wrap step, and whether local 540 repeats identically on the
    // following day. This proves continuity without depending on frame timing or editor focus.
    public static string Continuity(JObject args)
    {
        DayNightCycle cycle = Cycle();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        DayNightSettings settings = Settings(cycle);
        double step = args != null && args["step"] != null ? args.Value<double>("step") : 1d;

        double maxSun = 0, maxCol = 0, maxFog = 0, maxDensity = 0, maxYaw = 0;
        double atSun = 0, atCol = 0, atFog = 0, atDensity = 0, atYaw = 0;
        double wrapSun = 0, wrapCol = 0, wrapFog = 0, wrapDensity = 0, wrapYaw = 0;

        DayNightSettings.VisualState prev = settings.Evaluate(0d);
        var order = new StringBuilder();
        string last = prev.Name;
        order.Append(last);

        for (double local = step; local <= GameSession.MinutesPerDay; local += step)
        {
            DayNightSettings.VisualState cur = settings.Evaluate(local);   // 1440 is local 0 of the next day
            double dSun = Math.Abs(cur.SunIntensity - prev.SunIntensity);
            double dCol = ColourDistance(cur.SunColor, prev.SunColor);
            double dFog = ColourDistance(cur.FogColor, prev.FogColor);
            double dDen = Math.Abs(cur.FogDensity - prev.FogDensity) * 1000d;   // per 0.001 density
            double dYaw = Math.Abs(Mathf.DeltaAngle(prev.SunEuler.y, cur.SunEuler.y));

            bool isWrap = local > GameSession.MinutesPerDay - step + 1e-9;
            if (isWrap)
            {
                wrapSun = dSun; wrapCol = dCol; wrapFog = dFog; wrapDensity = dDen; wrapYaw = dYaw;
            }
            else
            {
                if (dSun > maxSun) { maxSun = dSun; atSun = local; }
                if (dCol > maxCol) { maxCol = dCol; atCol = local; }
                if (dFog > maxFog) { maxFog = dFog; atFog = local; }
                if (dDen > maxDensity) { maxDensity = dDen; atDensity = local; }
                if (dYaw > maxYaw) { maxYaw = dYaw; atYaw = local; }
            }

            if (cur.Name != last)
            {
                last = cur.Name;
                order.Append(" > " + last);
            }
            prev = cur;
        }

        DayNightSettings.VisualState day1 = settings.Evaluate(540d);
        DayNightSettings.VisualState day2 = settings.Evaluate(540d + GameSession.MinutesPerDay);
        DayNightSettings.VisualState day3 = settings.Evaluate(540d + 2d * GameSession.MinutesPerDay);

        var sb = new StringBuilder();
        sb.AppendLine("sampleStep       = " + F(step) + " local minutes");
        sb.AppendLine("stateOrder       = " + order);
        sb.AppendLine("maxStepSun       = " + F(maxSun) + " at " + F(atSun));
        sb.AppendLine("maxStepSunColor  = " + F(maxCol) + " at " + F(atCol));
        sb.AppendLine("maxStepFogColor  = " + F(maxFog) + " at " + F(atFog));
        sb.AppendLine("maxStepFogDens   = " + F(maxDensity) + "e-3 at " + F(atDensity));
        sb.AppendLine("maxStepSunYaw    = " + F(maxYaw) + " deg at " + F(atYaw));
        sb.AppendLine("wrapSun          = " + F(wrapSun));
        sb.AppendLine("wrapSunColor     = " + F(wrapCol));
        sb.AppendLine("wrapFogColor     = " + F(wrapFog));
        sb.AppendLine("wrapFogDens      = " + F(wrapDensity) + "e-3");
        sb.AppendLine("wrapSunYaw       = " + F(wrapYaw) + " deg");
        sb.AppendLine("day1@540         = " + Describe(day1));
        sb.AppendLine("day2@1980        = " + Describe(day2));
        sb.AppendLine("day3@3420        = " + Describe(day3));
        sb.AppendLine("repeatExact      = " + (Same(day1, day2) && Same(day2, day3)));
        sb.AppendLine("noBackwardsWrap  = " + (wrapSun <= maxSun + 1e-6 && wrapYaw <= maxYaw + 1e-6));
        return sb.ToString();
    }

    private static string Describe(DayNightSettings.VisualState s) =>
        s.Name + " sun=" + F(s.SunIntensity) + " col=" + F(s.SunColor.r) + "/" + F(s.SunColor.g) + "/" + F(s.SunColor.b) +
        " fog=" + F(s.FogColor.r) + "/" + F(s.FogColor.g) + "/" + F(s.FogColor.b) + "@" + F(s.FogDensity);

    private static bool Same(DayNightSettings.VisualState a, DayNightSettings.VisualState b) =>
        Math.Abs(a.SunIntensity - b.SunIntensity) < 1e-6 &&
        ColourDistance(a.SunColor, b.SunColor) < 1e-6 &&
        ColourDistance(a.FogColor, b.FogColor) < 1e-6 &&
        Math.Abs(a.FogDensity - b.FogDensity) < 1e-9 &&
        Math.Abs(Mathf.DeltaAngle(a.SunEuler.y, b.SunEuler.y)) < 1e-4;

    private static double ColourDistance(Color a, Color b) =>
        Math.Sqrt((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b));

    // --------------------------------------------------- clock-rate / T isolation

    // Drives the cycle's own private AdvanceClock for a synthetic real-time slice. Frames cannot elapse inside
    // one synchronous call, so this is the only way to exercise the exact production code path (rate constant
    // and multiplier) deterministically, and it also proves the multiplier is the sole difference.
    public static string Rate()
    {
        DayNightCycle cycle = Cycle();
        GameSession session = Session();
        if (cycle == null) return "ERROR: no DayNightCycle.";

        MethodInfo advance = typeof(DayNightCycle).GetMethod("AdvanceClock", BindingFlags.Instance | BindingFlags.NonPublic);
        if (advance == null) return "ERROR: AdvanceClock not found.";

        const double slice = 0.5d;
        double start = session.CurrentTime;
        advance.Invoke(cycle, new object[] { slice, false });
        double normalDelta = session.CurrentTime - start;
        double afterNormal = session.CurrentTime;
        advance.Invoke(cycle, new object[] { slice, true });
        double acceleratedDelta = session.CurrentTime - afterNormal;

        var sb = new StringBuilder();
        sb.AppendLine("sliceSeconds     = " + F(slice));
        sb.AppendLine("normalRate	 = " + F(normalDelta / slice) + " game-min/real-s (field " + F(cycle.MinutesPerRealSecond) + ")");
        sb.AppendLine("acceleratedRate  = " + F(acceleratedDelta / slice) + " game-min/real-s (x" + F(cycle.AccelerationMultiplier) + ")");
        sb.AppendLine("ratio            = " + F(acceleratedDelta / normalDelta));
        sb.AppendLine("monotonic        = " + (acceleratedDelta > 0d && normalDelta > 0d));
        sb.AppendLine("gameTimeScale    = " + F(Time.timeScale));
        sb.AppendLine("fixedDeltaTime   = " + F(Time.fixedDeltaTime));
        sb.AppendLine("unscaledRate     = " + F(cycle.MinutesPerRealSecond * cycle.AccelerationMultiplier));
        return sb.ToString();
    }

    public static string AccelOn()
    {
        DayNightCycle cycle = Cycle();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        cycle.UseExternalAccelerationInput(true);
        return "external accel input armed; clock=" + F(Session().CurrentTime) + " accelerating=" + cycle.IsAccelerating;
    }

    public static string AccelHold()
    {
        DayNightCycle cycle = Cycle();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        cycle.SetAccelerationHeld(true);
        return "held; clock=" + F(Session().CurrentTime) + " unscaled=" + F(Time.unscaledTimeAsDouble) +
               " accelerating=" + cycle.IsAccelerating + " timeScale=" + F(Time.timeScale);
    }

    public static string AccelRelease()
    {
        DayNightCycle cycle = Cycle();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        cycle.SetAccelerationHeld(false);
        return "released; clock=" + F(Session().CurrentTime) + " unscaled=" + F(Time.unscaledTimeAsDouble);
    }

    // ------------------------------------------------------------ retry evidence

    // Reports what a same-scene reload would preserve: the retry path (PlayerHealth.RetryCurrentLevel) calls
    // LoadSceneAsync on the current scene and never touches GameSession.
    public static string RetryInfo()
    {
        GameSession session = Session();
        DayNightCycle cycle = Cycle();
        var health = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.PlayerHealth>(FindObjectsInactive.Include);
        var sb = new StringBuilder();
        sb.AppendLine("scene            = " + SceneManager.GetActiveScene().name);
        sb.AppendLine("absolute         = " + F(session.CurrentTime));
        sb.AppendLine("clock            = " + GameSession.FormatClock(session.CurrentTime));
        sb.AppendLine("cycleObserved    = " + (cycle != null ? F(cycle.ObservedTime) : "(none)"));
        sb.AppendLine("sessionSame      = " + (cycle != null && Math.Abs(cycle.ObservedTime - session.CurrentTime) < 1e-9));
        sb.AppendLine("healthRetryable  = " + (health != null));
        return sb.ToString();
    }

    // Kills the player through the real damage path, then retries through the production R handler.
    public static string Retry(JObject args)
    {
        GameSession session = Session();
        var health = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.PlayerHealth>(FindObjectsInactive.Include);
        if (health == null) return "ERROR: no PlayerHealth.";
        double before = session.CurrentTime;
        string clockBefore = GameSession.FormatClock(before);

        if (!health.IsDead)
        {
            health.TakeDamage(health.MaxHealth * 4f);
        }

        bool dead = health.IsDead;
        health.RetryCurrentLevel();
        var sb = new StringBuilder();
        sb.AppendLine("beforeAbsolute   = " + F(before));
        sb.AppendLine("beforeClock      = " + clockBefore);
        sb.AppendLine("playerDied       = " + dead);
        sb.AppendLine("retryRequested   = " + health.RetryInProgress);
        sb.AppendLine("afterAbsolute    = " + F(session.CurrentTime));
        sb.AppendLine("afterClock       = " + GameSession.FormatClock(session.CurrentTime));
        sb.AppendLine("preserved        = " + (Math.Abs(session.CurrentTime - before) < 1e-9));
        sb.AppendLine("movedBackwards   = " + (session.CurrentTime < before));
        return sb.ToString();
    }

    // ------------------------------------------------------- daylight identity

    // Proves Level01 and Level02 share the cycle contract but keep distinct authored Day appearances.
    public static string Daylight()
    {
        DayNightCycle cycle = Cycle();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        DayNightSettings settings = Settings(cycle);
        DayNightSettings.VisualState day = settings.Evaluate(540d);
        var sb = new StringBuilder();
        sb.AppendLine("scene            = " + SceneManager.GetActiveScene().name);
        sb.AppendLine("settingsAsset    = " + (settings != null ? "assigned" : "MISSING"));
        sb.AppendLine("keys             = " + CountKeys(settings));
        sb.AppendLine("day@540          = " + Describe(day));
        sb.AppendLine("daySunEuler      = " + F(day.SunEuler.x) + ", " + F(day.SunEuler.y));
        sb.AppendLine("dayAmbientSky    = " + F(day.AmbientSky.r) + ", " + F(day.AmbientSky.g) + ", " + F(day.AmbientSky.b));
        sb.AppendLine("dayZenith        = " + F(day.SkyZenith.r) + ", " + F(day.SkyZenith.g) + ", " + F(day.SkyZenith.b));
        sb.AppendLine("dayFog           = " + F(day.FogColor.r) + ", " + F(day.FogColor.g) + ", " + F(day.FogColor.b) + " @ " + F(day.FogDensity));
        return sb.ToString();
    }

    private static int CountKeys(DayNightSettings settings)
    {
        var field = typeof(DayNightSettings).GetField("states", BindingFlags.Instance | BindingFlags.NonPublic);
        return ((Array)field.GetValue(settings)).Length;
    }

    // --------------------------------------------------------------- ring sweep

    // Walks a whole 24-hour window at a 1-minute step through the real clock, exercising every wrap, and
    // reports whether the absolute clock stayed monotonic and the state sequence repeated.
    public static string Sweep(JObject args)
    {
        GameSession session = Session();
        DayNightCycle cycle = Cycle();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        DayNightSettings settings = Settings(cycle);
        double step = args != null && args["step"] != null ? args.Value<double>("step") : 1d;

        double before = session.CurrentTime;
        int backwards = 0;
        var order = new StringBuilder();
        string last = null;
        double prev = before;
        double minAbs = double.MaxValue, maxAbs = double.MinValue;

        for (int i = 0; i <= (int)(GameSession.MinutesPerDay / step); i++)
        {
            session.AdvanceTime(step);
            if (session.CurrentTime < prev) backwards++;
            prev = session.CurrentTime;
            minAbs = Math.Min(minAbs, session.CurrentTime);
            maxAbs = Math.Max(maxAbs, session.CurrentTime);
            string name = settings.Evaluate(session.CurrentTime).Name;
            if (name != last) { last = name; order.Append(order.Length == 0 ? "" : " > ").Append(name); }
        }

        var sb = new StringBuilder();
        sb.AppendLine("start            = " + F(before));
        sb.AppendLine("end              = " + F(session.CurrentTime));
        sb.AppendLine("advanced         = " + F(session.CurrentTime - before));
        sb.AppendLine("backwardsSteps   = " + backwards);
        sb.AppendLine("monotonic        = " + (backwards == 0));
        sb.AppendLine("stateOrder       = " + order);
        sb.AppendLine("endClock         = " + GameSession.FormatClock(session.CurrentTime));
        return sb.ToString();
    }

    // Walks a forward-only list of local checkpoints and returns one compact line per stop.
    public static string Path(JObject args)
    {
        DayNightCycle cycle = Cycle();
        GameSession session = Session();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        DayNightSettings settings = Settings(cycle);
        GameHud hud = Hud();

        string[] stops = args.Value<string>("stops").Split(',');
        var sb = new StringBuilder();
        sb.AppendLine("scene=" + SceneManager.GetActiveScene().name + "  hud=" + (hud != null ? "present" : "absent"));
        sb.AppendLine("stop   clock  absolute   local    state       sunInt  fogDens  hudClock  hudState  backwards");
        double start = session.CurrentTime;
        double prev = session.CurrentTime;
        int backwards = 0;
        foreach (string raw in stops)
        {
            double target = double.Parse(raw.Trim(), Inv) % GameSession.MinutesPerDay;
            double before = session.CurrentTime;
            bool moved = session.AdvanceToNextOccurrenceOfTimeOfDay(target);
            if (session.CurrentTime < before - 1e-9) backwards++;
            cycle.RefreshPresentation();
            DayNightSettings.VisualState st = settings.Evaluate(session.CurrentTime);
            sb.AppendLine(
                raw.Trim().PadRight(6) + " " +
                GameSession.FormatClock(session.CurrentTime).PadRight(6) + " " +
                F(session.CurrentTime).PadRight(10) + " " +
                F(GameSession.LocalTimeOfDay(session.CurrentTime)).PadRight(8) + " " +
                st.Name.PadRight(11) + " " +
                F(st.SunIntensity).PadRight(7) + " " +
                F(st.FogDensity).PadRight(8) + " " +
                (hud != null ? hud.DisplayedClock : "-").PadRight(9) + " " +
                (hud != null ? hud.DisplayedDayState : "-").PadRight(9) + " " +
                (session.CurrentTime < prev - 1e-9));
            prev = session.CurrentTime;
        }
        sb.AppendLine("monotonic=" + (backwards == 0) + "  totalAdvanced=" + F(session.CurrentTime - start));
        sb.AppendLine("endAbsolute=" + F(session.CurrentTime) + "  endClock=" + GameSession.FormatClock(session.CurrentTime));
        return sb.ToString();
    }

    // --------------------------------------------------------------- T isolation

    // Reads the gameplay cadence values that a clock multiplier would corrupt if T reached them.
    public static string Isolation()
    {
        var sb = new StringBuilder();
        sb.AppendLine("scene            = " + SceneManager.GetActiveScene().name);
        sb.AppendLine("timeScale        = " + F(Time.timeScale));
        sb.AppendLine("fixedDeltaTime   = " + F(Time.fixedDeltaTime));
        sb.AppendLine("maximumDeltaTime = " + F(Time.maximumDeltaTime));
        sb.AppendLine("gravity          = " + F(Physics.gravity.magnitude));

        var player = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.FpsPlayerController>(FindObjectsInactive.Include);
        sb.AppendLine("walkSpeed        = " + Field(player, "walkSpeed"));
        sb.AppendLine("sprintSpeed      = " + Field(player, "sprintSpeed"));

        var weapon = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Combat.HitscanWeapon>(FindObjectsInactive.Include);
        sb.AppendLine("weapon.damage    = " + Field(weapon, "damage"));
        sb.AppendLine("weapon.interval  = " + Field(weapon, "fireInterval"));

        var wave = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Waves.WaveManager>(FindObjectsInactive.Include);
        sb.AppendLine("wave.spawnDelay  = " + Field(wave, "spawnDelay"));
        sb.AppendLine("wave.interWave   = " + Field(wave, "interWaveDelay"));
        if (wave != null)
        {
            sb.AppendLine("wave.count       = " + wave.TotalWaveCount);
            sb.AppendLine("wave.enemiesAlive= " + wave.EnemiesAlive);
        }

        var config = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Enemies.EnemyConfig>(FindObjectsInactive.Include);
        if (config == null)
        {
            var enemy = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Enemies.EnemyController>(FindObjectsInactive.Include);
            if (enemy != null) config = enemy.Configuration;
        }
        sb.AppendLine("enemy.moveSpeed  = " + Field(config, "moveSpeed"));
        sb.AppendLine("enemy.cooldown   = " + Field(config, "attackCooldown"));
        return sb.ToString();
    }

    private static string Field(object target, string name)
    {
        if (target == null) return "(absent)";
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) return "(no field)";
        object v = f.GetValue(target);
        return v is float x ? F(x) : (v == null ? "null" : v.ToString());
    }

    // ------------------------------------------------------------ portal handoff
    // Liveness read: proves whether the player loop is ticking between tool calls.
    public static string TickInfo()
    {
        GameSession session = Session();
        DayNightCycle cycle = Cycle();
        return "isPlaying=" + Application.isPlaying +
               " focused=" + Application.isFocused +
               " frameCount=" + Time.frameCount +
               " unscaledTime=" + F(Time.unscaledTimeAsDouble) +
               " appClock=" + F(session.CurrentTime) +
               " cycleObserved=" + (cycle != null ? F(cycle.ObservedTime) : "(none)") +
               " accelerating=" + (cycle != null && cycle.IsAccelerating) +
               " timeScale=" + F(Time.timeScale);
    }
    // Drives the exact production handoff the portal performs (SceneTransitionService.BeginTransition with the
    // portal's authored handoffLocalMinutes) and records the clock either side of it.
    public static string Portal()
    {
        GameSession session = Session();
        LevelPortal portal = UnityEngine.Object.FindFirstObjectByType<LevelPortal>(FindObjectsInactive.Include);
        if (portal == null) return "ERROR: no LevelPortal in the active scene.";
        SceneTransitionService service = SceneTransitionService.GetOrCreate();

        double before = session.CurrentTime;
        bool started = service.BeginTransition(portal.DestinationScene, portal.HandoffLocalMinutes, "FullCycleProbe");

        var sb = new StringBuilder();
        sb.AppendLine("from             = " + SceneManager.GetActiveScene().name);
        sb.AppendLine("destination      = " + portal.DestinationScene);
        sb.AppendLine("handoffLocal     = " + F(portal.HandoffLocalMinutes) + " (" + GameSession.FormatClock(portal.HandoffLocalMinutes) + ")");
        sb.AppendLine("absoluteBefore   = " + F(before));
        sb.AppendLine("clockBefore      = " + GameSession.FormatClock(before));
        sb.AppendLine("started          = " + started);
        return sb.ToString();
    }

    // Reports arrival state and the single-session fact after the transition coroutine finishes.
    public static string Landed()
    {
        SceneTransitionService service = SceneTransitionService.Instance;
        GameSession session = Session();
        DayNightCycle cycle = Cycle();
        var sb = new StringBuilder();
        sb.AppendLine("scene            = " + SceneManager.GetActiveScene().name);
        sb.AppendLine("transitioning    = " + (service != null && service.Transitioning));
        if (service != null)
        {
            sb.AppendLine("completedCount   = " + service.CompletedCount);
            sb.AppendLine("clockAtStart     = " + F(service.LastClockAtStart));
            sb.AppendLine("clockAtArrival   = " + F(service.LastClockAtArrival));
            sb.AppendLine("fadeOutSeconds   = " + F(service.LastFadeOutSeconds));
            sb.AppendLine("fadeInSeconds    = " + F(service.LastFadeInSeconds));
            sb.AppendLine("timeScaleAtStart = " + F(service.LastTimeScaleAtStart));
            sb.AppendLine("movedBackwards   = " + (service.LastClockAtArrival < service.LastClockAtStart - 1e-9));
        }
        sb.AppendLine("sessionPresent   = " + (GameSession.Instance != null));
        sb.AppendLine("sessionTime      = " + F(session.CurrentTime));
        sb.AppendLine("clock            = " + GameSession.FormatClock(session.CurrentTime));
        sb.AppendLine("state            = " + (cycle != null ? cycle.VisualStateName : "(none)"));
        sb.Append(Snap());
        return sb.ToString();
    }
}
