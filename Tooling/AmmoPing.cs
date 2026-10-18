public static class AmmoPing
{
    public static string Execute()
    {
        return "ok " + UnityEngine.Time.unscaledTimeAsDouble.ToString("F2");
    }
}
