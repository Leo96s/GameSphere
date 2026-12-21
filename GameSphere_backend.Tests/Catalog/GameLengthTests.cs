#nullable enable

using GameSphere_backend.Features.Catalog;
using Xunit;

namespace GameSphere_backend.Tests.Catalog;

public sealed class GameLengthTests
{
    [Fact]
    public void Add_ons_with_times_are_a_length_even_without_times_of_the_game()
    {
        var length = GameLengthDto.From(new CatalogGame { Id = 1, AddOns = [new CatalogAddOn("In the Jungle", 60)] });

        Assert.NotNull(length);
        Assert.Equal("In the Jungle", Assert.Single(length.AddOns).Name);
    }

    [Fact]
    public void Nothing_known_is_no_length()
    {
        Assert.Null(GameLengthDto.From(new CatalogGame { Id = 1 }));
        Assert.Null(GameLengthDto.From(null));
    }
}
