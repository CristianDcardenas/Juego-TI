namespace JuegoTI.EditorTools
{
    // Automation shim: arms the portal vortex acceptance harness from outside the menu.
    public static class PortalVortexValidationRun
    {
        public static string Run()
        {
            return PortalVortexValidation.BeginValidation();
        }

        public static string Report()
        {
            return PortalVortexValidation.Result();
        }
    }
}
