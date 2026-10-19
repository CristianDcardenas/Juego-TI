namespace JuegoTI.EditorTools
{
    // Automation shim: runs the one-shot portal vortex installer from outside the menu.
    public static class PortalVortexSetupRun
    {
        public static string Run()
        {
            return PortalVortexSetupTools.Install();
        }
    }
}
