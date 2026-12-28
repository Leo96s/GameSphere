using System.Text.Json;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

public sealed class SiteSourceNameTests
{
    [Theory]
    [InlineData("epic", SitePlayTimeSource.Epic)]
    [InlineData("steam", SitePlayTimeSource.Steam)]
    [InlineData("gog", SitePlayTimeSource.Other)]
    [InlineData("3", SitePlayTimeSource.Other)]
    public void A_source_of_the_site_that_the_app_does_not_know_does_not_break_the_reading(string name, SitePlayTimeSource source)
    {
        var hours = JsonSerializer.Deserialize<SiteGameHours>(
            $$"""{"minutes":1,"selectedSource":"{{name}}","sources":[]}""", JsonSerializerOptions.Web);

        Assert.Equal(source, hours!.SelectedSource);
    }
}
