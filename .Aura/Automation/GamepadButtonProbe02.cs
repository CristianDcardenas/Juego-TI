using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class GamepadButtonProbe02
{
    private static Gamepad pad;
    private static int tick;
    private static readonly StringBuilder log = new StringBuilder();

    public static void Execute()
    {
        foreach (InputDevice d in InputSystem.devices)
            if (d is Gamepad && string.IsNullOrEmpty(d.description.interfaceName)) InputSystem.RemoveDevice(d);
        pad = InputSystem.AddDevice<Gamepad>("AuraProbe2");
        log.AppendLine("isPlaying=" + Application.isPlaying + " isPaused=" + EditorApplication.isPaused +
                       " updateMode=" + InputSystem.settings.updateMode + " padEnabled=" + pad.enabled + " padAdded=" + pad.added);
        log.AppendLine("start frame=" + Time.frameCount + " time=" + Time.time + " unscaled=" + Time.unscaledTime + " ts=" + Time.timeScale);
        tick = 0;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        tick++;
        if (tick == 1) InputSystem.QueueStateEvent(pad, new GamepadState { buttons = (uint)GamepadButton.South, leftStick = new Vector2(0f, 1f), rightTrigger = 1f });
        if (tick == 3)
        {
            log.AppendLine("f=" + Time.frameCount + " t=" + Time.time.ToString("F3") + " raw: leftStick=" + pad.leftStick.ReadValue() +
                           " south=" + pad.buttonSouth.ReadValue() + " rTrigger=" + pad.rightTrigger.ReadValue());
            InputSystem.Update();
            log.AppendLine("after manual InputSystem.Update(): leftStick=" + pad.leftStick.ReadValue() +
                           " south=" + pad.buttonSouth.ReadValue() + " rTrigger=" + pad.rightTrigger.ReadValue());
        }
        if (tick == 6)
        {
            log.AppendLine("f=" + Time.frameCount + " t=" + Time.time.ToString("F3") + " recheck: leftStick=" + pad.leftStick.ReadValue() +
                           " south=" + pad.buttonSouth.ReadValue() + " rTrigger=" + pad.rightTrigger.ReadValue());
        }
        if (tick >= 8)
        {
            EditorApplication.update -= Tick;
            InputSystem.RemoveDevice(pad);
            Debug.Log("[PBP2] " + log);
        }
    }
}
