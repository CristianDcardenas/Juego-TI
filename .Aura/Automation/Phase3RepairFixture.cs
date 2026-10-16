using System;
using UnityEditor;

public static class Phase3RepairFixture
{
    public static string Execute()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Repair in Edit Mode only.");
        const string source = "Assets/Game/Editor/Validation/Phase3ValidationTarget.cs";
        const string destination = "Assets/Game/Scripts/Validation/Phase3ValidationTarget.cs";
        string guid = AssetDatabase.AssetPathToGUID(source);
        if (string.IsNullOrEmpty(guid)) throw new InvalidOperationException("Source fixture missing.");
        if (!AssetDatabase.IsValidFolder("Assets/Game/Scripts/Validation"))
            AssetDatabase.CreateFolder("Assets/Game/Scripts", "Validation");
        string error = AssetDatabase.MoveAsset(source, destination);
        if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        if (AssetDatabase.AssetPathToGUID(destination) != guid) throw new InvalidOperationException("Fixture GUID changed.");
        AssetDatabase.Refresh();
        return "Moved editor-conditional Play Mode fixture to runtime assembly; GUID preserved. No prefab, scene or protected file modified.";
    }
}
