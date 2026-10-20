using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class GPProbe02
{
    private static Gamepad pad;
    private static InputAction sprint, jump, attack;
    private static int frames;
    private static StringBuilder log;

    public static void Execute()
    {
        if (!Application.isPlaying) { Debug.LogError("[P2] need play mode"); return; }
        var input = UnityEngine.Object.FindFirstObjectByType<JuegoTI.Player.FpsInput>();
        if (input == null) { Debug.LogError("[P2] no FpsInput"); return; }
        System.Type t = typeof(JuegoTI.Player.FpsInput);
        const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
        sprint = (InputAction)t.GetField("sprint", F).GetValue(input);
        jump = (InputAction)t.GetField("jump", F).GetValue(input);
        attack = (InputAction)t.GetField("attack", F).GetValue(input);
        InputAction moveA = (InputAction)t.GetField("move", F).GetValue(input);

        log = new StringBuilder();
        Dump(log, "move", moveA);
        Dump(log, "sprint", sprint);
        Dump(log, "jump", jump);
        Dump(log, "attack", attack);

        foreach (InputDevice d in InputSystem.devices)
            log.AppendLine("device '" + d.displayName + "' layout=" + d.layout + " iface='" + d.description.interfaceName + "' enabled=" + d.enabled);

        pad = null;
        foreach (InputDevice d in InputSystem.devices)
            if (d is Gamepad && string.IsNullOrEmpty(d.description.interfaceName)) pad = (Gamepad)d;
        if (pad == null) pad = InputSystem.AddDevice<Gamepad>("AuraVirtualGamepad");
        log.AppendLine("using pad " + pad.displayName + " enabled=" + pad.enabled);

        var state = new GamepadState
        {
            buttons = (uint)(GamepadButton.South | GamepadButton.LeftStick),
            leftStick = new Vector2(0f, 1f),
            rightStick = Vector2.zero,
            leftTrigger = 0f,
            rightTrigger = 1f
        };
        InputSystem.QueueStateEvent(pad, state);
        log.AppendLine("queued buttons=0x" + state.buttons.ToString("X") + " (South=" + (int)GamepadButton.South +
                       " LeftStick=" + (int)GamepadButton.LeftStick + ")");

        frames = 0;
        EditorApplication.update -= Pump;
        EditorApplication.update += Pump;
    }

    private static void Pump()
    {
        frames++;
        if (frames < 8) return;
        EditorApplication.update -= Pump;
        log.AppendLine("--- after " + frames + " editor frames ---");
        log.AppendLine("pad.buttonSouth val=" + pad.buttonSouth.ReadValue() + " pressed=" + pad.buttonSouth.isPressed);
        log.AppendLine("pad.leftStickPress val=" + pad.leftStickButton.ReadValue() + " pressed=" + pad.leftStickButton.isPressed);
        log.AppendLine("pad.rightTrigger val=" + pad.rightTrigger.ReadValue());
        log.AppendLine("pad.leftStick val=" + pad.leftStick.ReadValue());
        log.AppendLine("sprint enabled=" + sprint.enabled + " pressed=" + sprint.IsPressed() + " val=" + sprint.ReadValue<float>());
        log.AppendLine("jump   enabled=" + jump.enabled + " pressed=" + jump.IsPressed() + " val=" + jump.ReadValue<float>());
        log.AppendLine("attack enabled=" + attack.enabled + " pressed=" + attack.IsPressed() + " val=" + attack.ReadValue<float>());
        Debug.Log("[P2]\n" + log);
        Debug.Log("[P2] DONE");
    }

    private static void Dump(StringBuilder sb, string label, InputAction a)
    {
        if (a == null) { sb.AppendLine(label + " = NULL"); return; }
        sb.AppendLine(label + ": type=" + a.type + " enabled=" + a.enabled + " mask=" +
                      (a.bindingMask.HasValue ? a.bindingMask.Value.groups : "NONE"));
        foreach (InputBinding b in a.bindings)
            sb.AppendLine("   path='" + b.path + "' groups='" + b.groups + "' interactions='" + b.interactions +
                          "' processors='" + b.processors + "'");
    }
}
