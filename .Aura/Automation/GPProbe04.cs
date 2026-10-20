using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class GPProbe04
{
    private static Gamepad pad;
    private static int frame;
    private static readonly StringBuilder Log = new StringBuilder();

    private static uint Btn(GamepadButton button) { return 1u << (int)button; }

    public static void Execute()
    {
        if (!Application.isPlaying) { Debug.LogError("[P4] need play mode"); return; }
        pad = null;
        foreach (InputDevice d in InputSystem.devices)
            if (d is Gamepad && string.IsNullOrEmpty(d.description.interfaceName)) pad = (Gamepad)d;
        if (pad == null) pad = InputSystem.AddDevice<Gamepad>("AuraVirtualGamepad");
        Log.AppendLine("[P4] updateMode=" + InputSystem.settings.updateMode + " padEnabled=" + pad.enabled);
        frame = 0;
        EditorApplication.update -= Pump;
        EditorApplication.update += Pump;
    }

    private static void Pump()
    {
        frame++;
        if (frame == 2)
        {
            var state = new GamepadState
            {
                buttons = Btn(GamepadButton.South),
                leftStick = new Vector2(0f, 1f),
                rightStick = Vector2.zero,
                leftTrigger = 0f,
                rightTrigger = 1f
            };
            Log.AppendLine("f2 queued buttons=0x" + state.buttons.ToString("X") + " rightTrigger=" + state.rightTrigger);
            InputSystem.QueueStateEvent(pad, state);
        }
        if (frame >= 3 && frame <= 8)
            Log.AppendLine("f" + frame + " leftStick=" + pad.leftStick.ReadValue() +
                           " south=" + pad.buttonSouth.ReadValue() +
                           " leftStickBtn=" + pad.leftStickButton.ReadValue() +
                           " rTrig=" + pad.rightTrigger.ReadValue());
        if (frame >= 9)
        {
            EditorApplication.update -= Pump;
            Debug.Log(Log.ToString());
            Debug.Log("[P4] DONE");
        }
    }
}
