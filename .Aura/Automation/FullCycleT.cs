using System;
using System.Globalization;
using System.Text;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Holds the real T key through the Input System, so the production chain is exercised end to end:
// Keyboard T -> Player/AccelerateTime -> FpsInput -> DayNightCycle.SetAccelerationHeld -> IsAccelerating.
public static class FullCycleT
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const string Marker = ".Aura/Automation/Phase7THoldMarker.txt";

    private static string F(double v) => v.ToString("F4", Inv);

    public static string Hold()
    {
        DayNightCycle cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        GameSession session = GameSession.GetOrCreate();
        if (cycle == null) return "ERROR: no DayNightCycle.";
        if (Keyboard.current == null) return "ERROR: no Keyboard device.";

        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.T));
        string payload = session.CurrentTime.ToString("R", Inv) + " " + Time.unscaledTimeAsDouble.ToString("R", Inv);
        System.IO.File.WriteAllText(Marker, payload);
        return "T queued; marker = " + payload;
    }

    public static string Release()
    {        DayNightCycle cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        GameSession session = GameSession.GetOrCreate();
        if (cycle == null) return "ERROR: no DayNightCycle.";

        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        var sb = new StringBuilder();
        if (!System.IO.File.Exists(Marker)) return "ERROR: no marker.";
        string[] parts = System.IO.File.ReadAllText(Marker).Split(' ');
        double clock0 = double.Parse(parts[0], Inv);
        double unscaled0 = double.Parse(parts[1], Inv);
        double clock1 = session.CurrentTime;
        double unscaled1 = Time.unscaledTimeAsDouble;
        double seconds = unscaled1 - unscaled0;
        sb.AppendLine("clockStart       = " + F(clock0));
        sb.AppendLine("clockEnd         = " + F(clock1));
        sb.AppendLine("realSeconds      = " + F(seconds));
        sb.AppendLine("observedRate     = " + F(seconds > 0d ? (clock1 - clock0) / seconds : 0d) + " game-min/real-s");
        sb.AppendLine("expectedAccel    = " + F(cycle.MinutesPerRealSecond * cycle.AccelerationMultiplier));
        sb.AppendLine("accelerating     = " + cycle.IsAccelerating);
        sb.AppendLine("gameTimeScale    = " + F(Time.timeScale));
        System.IO.File.Delete(Marker);
        return sb.ToString();
    }

    // Why an input-driven hold may not engage: the player input is gated on capture and window focus.
    public static string InputGate()
    {
        var input = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.FpsInput>(FindObjectsInactive.Include);
        var cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        var t = typeof(JuegoTI.Player.FpsInput);
        var c = typeof(DayNightCycle);
        if (input == null || cycle == null) return "absent";
        return "appFocused=" + Application.isFocused +
               " captured=" + t.GetProperty("CursorCaptured").GetValue(input) +
               " canControl=" + t.GetProperty("CanControl").GetValue(input) +
               " tPressed=" + (Keyboard.current != null && Keyboard.current.tKey.isPressed) +
               " cycleHasFocus=" + c.GetField("hasFocus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(cycle) +
               " cycleSuspended=" + c.GetField("suspended", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(cycle) +
               " cycleAccel=" + cycle.IsAccelerating;
    }

    // Mirrors the player clicking into the game view, so the input path is live for the measurement.
    // The focus field is refreshed first: it latches false while the Editor window is unfocused, and the
    // OnApplicationFocus callback is not re-raised when focus is restored by a script.
    public static string Capture()
    {
        var input = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.FpsInput>(FindObjectsInactive.Include);
        if (input == null) return "no FpsInput";
        typeof(JuegoTI.Player.FpsInput)
            .GetField("hasFocus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(input, true);
        input.SetCursorCaptured(true);
        return "captured=" + input.CursorCaptured + " canControl=" + input.CanControl + " appFocused=" + Application.isFocused;
    }

    // Read-only liveness: how fast the visible clock is advancing right now, sampled across frames.
    public static string Status()
    {
        DayNightCycle cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        GameSession session = GameSession.GetOrCreate();
        if (cycle == null) return "no cycle";
        var player = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.PlayerHealth>(FindObjectsInactive.Include);
        double clock = session.CurrentTime;
        double unscaled = Time.unscaledTimeAsDouble;
        return "clock=" + F(clock) + " unscaled=" + F(unscaled) + " accelerating=" + cycle.IsAccelerating +
               " clockText=" + GameSession.FormatClock(clock) + " state=" + cycle.VisualStateName +
               " timeScale=" + F(Time.timeScale) + " playerDead=" + (player != null && player.IsDead) +
               " suspended=" + typeof(DayNightCycle).GetField("suspended", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(cycle);
    }

    // Keeps the idle player alive through a timing window; validation-only, nothing is persisted.
    public static string Pacify()
    {
        int n = 0;
        foreach (var enemy in UnityEngine.Object.FindObjectsByType<JuegoTI.Enemies.EnemyController>(FindObjectsInactive.Include))
        {
            enemy.enabled = false;
            var agent = enemy.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) agent.isStopped = true;
            n++;
        }
        var player = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.PlayerHealth>(FindObjectsInactive.Include);
        return "enemies disabled = " + n + "; playerDead=" + (player != null && player.IsDead);
    }

    // Resumes a clock that a death screen had frozen, without touching the authoritative time.
    public static string Resume()
    {
        DayNightCycle cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        if (cycle == null) return "no cycle";
        cycle.SetClockSuspended(false);
        return "resumed; clock=" + F(GameSession.GetOrCreate().CurrentTime);
    }
}
