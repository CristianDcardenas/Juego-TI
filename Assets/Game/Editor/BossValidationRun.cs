namespace JuegoTI.EditorTools
{
    // Automation shim: arms the boss acceptance harness and reads its verdict from outside the menu.
    public static class BossValidationRun
    {
        public static string Run()
        {
            return BossValidation.BeginValidation();
        }

        public static string Report()
        {
            return BossValidation.Result();
        }
    }
}
