using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class GamepadButtonProbe03
{
    private static Gamepad pad;
    private static int tick, seenTotal, seenPad;
    private static readonly StringBuilder log = new StringBuilder();

    private static void OnEvent(InputEventPtr e, InputDevice d)
    {
        seenTotal++;
        if (d == pad || e.deviceId == pad.deviceId) seenPad++;
    }

    public static void Execute()
    {
        foreach (InputDevice d in InputSystem.devices)
            if (d is Gamepad && string.IsNullOrEmpty(d.description.interfaceName)) InputSystem.RemoveDevice(d);
        pad = InputSystem.AddDevice<Gamepad>("AuraProbe3");
        InputSystem.onEvent += OnEvent;
        tick = 0; seenTotal = 0; seenPad = 0;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        tick++;
        if (tick == 1)
        {
            using (StateEvent.From(pad, out InputEventPtr eventPtr))
            {
                pad.leftStick.WriteValueIntoEvent(new Vector2(0f, 1f), eventPtr);
                pad.buttonSouth.WriteValueIntoEvent(1f, eventPtr);
                pad.rightTrigger.WriteValueIntoEvent(1f, eventPtr);
                InputSystem.QueueEvent(eventPtr);
            }
            log.AppendLine("A) queued StateEvent.From (stick fwd + South + RTrigger)");
        }
        if (tick == 4)
            log.AppendLine("A) seenTotal=" + seenTotal + " seenPad=" + seenPad + " leftStick=" + pad.leftStick.ReadValue() +
                           " south=" + pad.buttonSouth.ReadValue() + " rTrig=" + pad.rightTrigger.ReadValue() +
                           " southPressed=" + pad.buttonSouth.isPressed);
        if (tick == 6)
        {
            InputState.Change(pad.leftStick, new Vector2(1f, 0f));
            InputState.Change(pad.buttonSouth, 1f);
            log.AppendLine("B) InputState.Change written");
        }
        if (tick == 9)
        {
            log.AppendLine("B) leftStick=" + pad.leftStick.ReadValue() + " south=" + pad.buttonSouth.ReadValue() +
                           " southPressed=" + pad.buttonSouth.isPressed);
            using (StateEvent.From(pad, out InputEventPtr e2))
            {
                pad.buttonNorth.WriteValueIntoEvent(1f, e2);
                InputSystem.QueueEvent(e2);
            }
            InputSystem.Update();
            log.AppendLine("C) north after same-tick QueueEvent + InputSystem.Update(): " + pad.buttonNorth.ReadValue());
        }
        if (tick == 12)
        {
            log.AppendLine("C) north next frames=" + pad.buttonNorth.ReadValue() + " south=" + pad.buttonSouth.ReadValue() +
                           " seenTotal=" + seenTotal + " seenPad=" + seenPad);
            EditorApplication.update -= Tick;
            InputSystem.onEvent -= OnEvent;
            InputSystem.RemoveDevice(pad);
            Debug.Log("[PBP3] " + log);
        }
    }
}
