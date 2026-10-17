using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Brings the Editor (and its Game view) back to the foreground so an input-driven clock-acceleration
// measurement can run: DayNightCycle only accelerates while the application reports focus.
public static class FullCycleFocusEditor
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("before.appFocused = " + Application.isFocused);

        Type viewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if (viewType != null)
        {
            EditorWindow view = EditorWindow.GetWindow(viewType);
            view.Focus();
            view.Repaint();
            sb.AppendLine("GameView focused  = " + view.hasFocus);
        }

        EditorApplication.ExecuteMenuItem("Window/General/Game");
        sb.AppendLine("after.menuFocused = " + Application.isFocused);
        return sb.ToString();
    }
}
