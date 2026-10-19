using JuegoTI.EditorTools;

namespace JuegoTI.EditorTools
{
    // Automation shim: lets the redesign install run from outside the menu without touching the tools file.
    public static class EnemyRedesignRun
    {
        public static string Run()
        {
            return EnemyRedesignTools.Install();
        }
    }
}
