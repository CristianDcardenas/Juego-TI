using System.IO;

namespace JuegoTI.EditorTools
{
    /// <summary>Execution shim so the audio harness can be armed from an automation entry point.</summary>
    public static class AudioValidationRun
    {
        public static string Run() { return AudioValidationTools.Run(); }

        public static string Report()
        {
            const string dir = ".Aura/Automation/Audio";
            if (!Directory.Exists(dir)) return "<no reports yet>";
            string[] files = Directory.GetFiles(dir, "AudioRunReport_*.txt");
            if (files.Length == 0) return "<no reports yet>";
            var text = new System.Text.StringBuilder();
            foreach (string file in files) text.AppendLine(file.Replace('/', '\\'));
            return text.ToString();
        }
    }
}
