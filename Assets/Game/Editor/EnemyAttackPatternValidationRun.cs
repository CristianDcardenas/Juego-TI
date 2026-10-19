namespace JuegoTI.EditorTools
{
    // Automation shim: arms the per-level attack-pattern acceptance harness from outside the menu.
    public static class EnemyAttackPatternValidationRun
    {
        public static string Run()
        {
            return EnemyAttackPatternValidation.BeginValidation();
        }
    }
}
