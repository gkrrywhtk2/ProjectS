public static class TutorialText
{
    public const string Table = "Tutorial";
    public static string Get(string key) => ProjectSLocalization.Get(Table, key);
}
