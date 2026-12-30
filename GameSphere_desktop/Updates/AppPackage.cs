namespace GameSphere_desktop.Updates;

/// <summary>What the packages of the app are called.</summary>
public static class AppPackage
{
    /// <summary>
    /// Never <c>GameSphere</c>: uninstalling on Windows deletes <c>%LocalAppData%\&lt;id&gt;</c>, and the data of the app is
    /// in <c>%LocalAppData%\GameSphere</c>.
    /// </summary>
    public const string Id = "GameSphereApp";

    public const string Title = "GameSphere";
}
