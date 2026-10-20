using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Diagnostic: does a queued GamepadState button bit reach the device control and the cloned action?
public static class GamepadButtonProbe01
{
    private static Gamepad pad;
    private static InputAction sprintAll, jumpAll, attackAll;
    private static int tick;
    private static readonly StringBuilder log = new StringBuilder();

    public static void Execute()
    {
        InputActionAsset asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        if (asset == null) { Debug.LogError("[PBP] input asset not found"); return; }

        sprintAll = asset.FindAction("Player/Sprint", true).Clone();
        jumpAll = asset.FindAction("Player/Jump", true).Clone();
        attackAll = asset.FindAction("Player/Attack", true).Clone();
        sprintAll.Enable(); jumpAll.Enable(); attackAll.Enable();

        foreach (InputBinding b in sprintAll.bindings) log.AppendLine("Sprint binding '" + b.path + "' group='" + b.groups + "'");
        foreach (InputBinding b in jumpAll.bindings) log.AppendLine("Jump binding '" + b.path + "' group='" + b.groups + "'");
        foreach (InputBinding b in attackAll.bindings) log.AppendLine("Attack binding '" + b.path + "' group='" + b.groups + "'");

        foreach (InputDevice d in InputSystem.devices)
            if (d is Gamepad && string.IsNullOrEmpty(d.description.interfaceName)) InputSystem.RemoveDevice(d);

        pad = InputSystem.AddDevice<Gamepad>("AuraButtonProbe");
        log.AppendLine("enum: South=" + (uint)GamepadButton.South + " LeftStick=" + (uint)GamepadButton.LeftStick);
        log.AppendLine("control leftStickButton path='" + pad.leftStickButton.path + "' bit=" + pad.leftStickButton.stateBlock.bitOffset);
        log.AppendLine("control buttonSouth path='" + pad.buttonSouth.path + "' bit=" + pad.buttonSouth.stateBlock.bitOffset);

        tick = 0;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        tick++;
        if (tick == 1)
        {
            log.AppendLine("-- buttons=0, leftStick=(0,1)");
            InputSystem.QueueStateEvent(pad, new GamepadState { buttons = 0u, leftStick = new Vector2(0f, 1f) });
        }
        if (tick == 4)
        {
            log.AppendLine("stick -> leftStick=" + pad.leftStick.ReadValue() + " sprintIsPressed=" + sprintAll.IsPressed());
            InputSystem.QueueStateEvent(pad, new GamepadState { buttons = (uint)GamepadButton.LeftStick, leftStick = new Vector2(0f, 1f) });
            log.AppendLine("-- queued LeftStick press, buttons=" + (uint)GamepadButton.LeftStick);
        }
        if (tick == 7)
        {
            log.AppendLine("L3 -> leftStickButton=" + pad.leftStickButton.ReadValue() + " isPressed=" + pad.leftStickButton.isPressed +
                           " sprintIsPressed=" + sprintAll.IsPressed());
            InputSystem.QueueStateEvent(pad, new GamepadState { buttons = (uint)GamepadButton.South });
            log.AppendLine("-- queued South press, buttons=" + (uint)GamepadButton.South);
        }
        if (tick == 10)
        {
            log.AppendLine("South -> buttonSouth=" + pad.buttonSouth.ReadValue() + " isPressed=" + pad.buttonSouth.isPressed +
                           " jumpIsPressed=" + jumpAll.IsPressed());
            InputSystem.QueueStateEvent(pad, new GamepadState { buttons = 0u, rightTrigger = 1f });
            log.AppendLine("-- queued rightTrigger=1");
        }
        if (tick == 13)
            log.AppendLine("trigger -> rightTrigger=" + pad.rightTrigger.ReadValue() + " attackIsPressed=" + attackAll.IsPressed() +
                           " attackReadValue=" + attackAll.ReadValue<float>());
        if (tick >= 16)
        {
            EditorApplication.update -= Tick;
            InputSystem.RemoveDevice(pad);
            sprintAll.Disable(); jumpAll.Disable(); attackAll.Disable();
            Debug.Log("[PBP] " + log);
        }
    }
}
