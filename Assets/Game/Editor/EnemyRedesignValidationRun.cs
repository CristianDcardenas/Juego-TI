namespace JuegoTI.EditorTools
{
    // Automation shim: arms the redesign acceptance harness from outside the menu.
    public static class EnemyRedesignValidationRun
    {
        public static string Run()
        {
            return EnemyRedesignValidation.BeginValidation();
        }
    }
}
