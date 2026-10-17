using UnityEngine;

public static class Level02Smoke
{
    public static string Execute()
    {
        return "smoke ok " + UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path;
    }
}
