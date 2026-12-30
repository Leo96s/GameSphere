using System.Runtime.CompilerServices;
using GameSphere_desktop.Updates;

namespace GameSphere_desktop.Tests.Updates;

/// <summary>Contract A1, A3 and A8.</summary>
public sealed class AppPackageTests
{
    [Fact]
    public void Uninstalling_never_reaches_the_data_of_the_app()
    {
        // What Windows does: both are folders of %LocalAppData%, and uninstalling deletes that of the package.
        var data = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "GameSphere");
        var package = Path.Combine(Path.GetDirectoryName(data)!, AppPackage.Id);

        Assert.NotEqual(data, package, StringComparer.OrdinalIgnoreCase);
        Assert.False((package + Path.DirectorySeparatorChar).StartsWith(data + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        Assert.False((data + Path.DirectorySeparatorChar).StartsWith(package + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_packages_are_made_with_that_name()
    {
        var workflow = File.ReadAllText(Path.Combine(Root(), ".github", "workflows", "desktop-packages.yml"));

        Assert.Contains($"PACK_ID: {AppPackage.Id}\n", workflow.ReplaceLineEndings("\n"));
        Assert.Contains("--packId \"$PACK_ID\"", workflow);
    }

    [Fact]
    public void The_tags_of_the_app_are_not_taken_for_those_of_the_site()
    {
        var workflow = File.ReadAllText(Path.Combine(Root(), ".github", "workflows", "versioning.yml"));

        Assert.Contains("git describe --tags --abbrev=0 --match 'v[0-9]*'", workflow);
    }

    private static string Root([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", ".."));
}
