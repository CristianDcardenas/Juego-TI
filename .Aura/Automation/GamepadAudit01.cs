using System.Text;
using JuegoTI.Combat;
using JuegoTI.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static class GamepadAudit01
{
    public static void Execute()
    {
        var sb = new StringBuilder();

        sb.AppendLine("=== CONNECTED INPUT DEVICES ===");
        int index = 0;
        foreach (InputDevice d in InputSystem.devices)
        {
            sb.AppendLine($"[{index++}] display='{d.displayName}' layout='{d.layout}' interface='{d.description.interfaceName}' enabled={d.enabled}");
        }
        sb.AppendLine($"Generic Gamepad.all.Count = {Gamepad.all.Count}");
        sb.AppendLine($"Keyboard.current = {(Keyboard.current == null ? "null" : Keyboard.current.displayName)}");
        sb.AppendLine($"Mouse.current = {(Mouse.current == null ? "null" : Mouse.current.displayName)}");

        sb.AppendLine();
        sb.AppendLine("=== ACTION BINDINGS (Player map) ===");
        var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        if (asset == null) { sb.AppendLine("!! asset not found"); Debug.Log(sb.ToString()); return; }
        InputActionMap map = asset.FindActionMap("Player");
        foreach (string name in new[] { "Move", "Look", "Attack", "Sprint", "Jump", "AccelerateTime", "Restart" })
        {
            InputAction a = map.FindAction(name);
            if (a == null) { sb.AppendLine($"[{name}] MISSING"); continue; }
            sb.AppendLine($"[{name}] type={a.type} expected={a.expectedControlType}");
            foreach (InputBinding b in a.bindings)
            {
                if (b.path == null) continue;
                sb.AppendLine($"    path='{b.path}' effective='{b.effectivePath}' groups='{b.groups}' processors='{b.processors}' composite={b.isComposite} part={b.isPartOfComposite}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("=== PLAYER PREFAB ===");
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Player/Player.prefab");
        if (player == null) { sb.AppendLine("!! prefab not found"); }
        else
        {
            var controller = player.GetComponent<FpsPlayerController>();
            var input = player.GetComponent<FpsInput>();
            var weapon = player.GetComponent<HitscanWeapon>();
            var soC = controller != null ? new SerializedObject(controller) : null;
            var soI = input != null ? new SerializedObject(input) : null;
            var soW = weapon != null ? new SerializedObject(weapon) : null;
            if (soC != null)
            {
                sb.AppendLine($"walkSpeed        = {soC.FindProperty("walkSpeed").floatValue}");
                sb.AppendLine($"sprintSpeed      = {soC.FindProperty("sprintSpeed").floatValue}");
                sb.AppendLine($"jumpHeight       = {soC.FindProperty("jumpHeight").floatValue}");
                sb.AppendLine($"mouseSensitivity = {soC.FindProperty("mouseSensitivity").floatValue}");
                SerializedProperty stick = soC.FindProperty("stickSensitivity");
                sb.AppendLine($"stickSensitivity = {(stick == null ? "<absent>" : stick.floatValue.ToString())}");
                sb.AppendLine($"pitchLimit       = {soC.FindProperty("pitchLimit").floatValue}");
            }
            if (soI != null)
            {
                SerializedProperty ia = soI.FindProperty("inputActions");
                sb.AppendLine($"FpsInput.inputActions = {(ia.objectReferenceValue == null ? "NULL" : ia.objectReferenceValue.name)}");
                SerializedProperty cl = soI.FindProperty("clock");
                sb.AppendLine($"FpsInput.clock         = {(cl.objectReferenceValue == null ? "NULL (scene-resolved at Start)" : cl.objectReferenceValue.name)}");
            }
            if (soW != null)
            {
                sb.AppendLine($"damage        = {soW.FindProperty("damage").floatValue}");
                sb.AppendLine($"fireInterval  = {soW.FindProperty("fireInterval").floatValue}");
                sb.AppendLine($"range         = {soW.FindProperty("range").floatValue}");
                sb.AppendLine($"hitMask       = {soW.FindProperty("hitMask").intValue}");
                SerializedProperty mf = soW.FindProperty("muzzleFlash");
                sb.AppendLine($"muzzleFlash   = {(mf.objectReferenceValue == null ? "NULL" : mf.objectReferenceValue.name)}");
                SerializedProperty im = soW.FindProperty("impactMaterial");
                sb.AppendLine($"impactMaterial= {(im.objectReferenceValue == null ? "NULL" : im.objectReferenceValue.name)}");
                SerializedProperty mag = soW.FindProperty("magazineSize");
                SerializedProperty res = soW.FindProperty("startingReserveAmmo");
                sb.AppendLine($"magazineSize={mag.floatValue} startingReserve={res.floatValue} autoReload={soW.FindProperty("autoReloadWhenEmpty").boolValue}");
            }
        }

        Debug.Log(sb.ToString());
    }
}
