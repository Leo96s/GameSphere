#nullable enable

using System.Linq;
using System.Text.Json;
using GameSphere_backend.Features.Catalog;
using Xunit;

namespace GameSphere_backend.Tests.Catalog;

/// <summary>What is kept from the IGDB answer for the medals.</summary>
public sealed class CatalogTraitsTests
{
    [Fact]
    public void Traits_come_from_genres_themes_modes_perspectives_series_developers_and_rating()
    {
        var traits = Read("""
            "genres":[{"slug":"shooter"},{"slug":"indie"}],"themes":[{"slug":"open-world"},{"slug":"indie"}],
            "game_modes":[{"slug":"single-player"}],"player_perspectives":[{"slug":"first-person"}],"collections":[7,8,7],
            "involved_companies":[{"id":1,"developer":true,"company":{"id":3,"country":620}},
              {"id":2,"developer":false,"company":{"id":4,"country":840}},
              {"id":3,"developer":true,"company":{"id":5}},{"id":4,"developer":true,"company":{"id":3,"country":620}}],
            "total_rating":89.96,"total_rating_count":12
            """);

        Assert.Equal(["shooter", "indie", "open-world", "single-player", "first-person"], traits.Tags);
        Assert.Equal([7, 8], traits.Collections);
        Assert.Equal([3, 5], traits.Developers);
        Assert.Equal([620], traits.Countries);
        Assert.Equal((89.96, 12), (traits.Rating, traits.Votes));
    }

    [Theory]
    [InlineData("")]
    [InlineData("""
        "genres":null,"themes":null,"game_modes":null,"player_perspectives":null,"collections":null,
        "involved_companies":null,"total_rating":null,"total_rating_count":null
        """)]
    [InlineData("""
        "genres":[null,{}],"themes":[null],"game_modes":[null],"player_perspectives":[null,{"slug":null}],"collections":[null],
        "involved_companies":[null,{},{"developer":true},{"developer":true,"company":null},{"developer":true,"company":{}}],
        "dlcs":[null],"expansions":[null]
        """)]
    public void Missing_parts_give_empty_traits(string fields)
    {
        var traits = Read(fields);

        Assert.Empty(traits.Tags);
        Assert.Empty(traits.Collections);
        Assert.Empty(traits.Developers);
        Assert.Empty(traits.Countries);
        Assert.Equal((null, 0), (traits.Rating, traits.Votes));
    }

    [Fact]
    public void Unsafe_values_are_left_out()
    {
        var traits = Read($$$"""
            "genres":[{"slug":"Shooter"},{"slug":"a b"},{"slug":"<script>"},{"slug":""},{"slug":"{{{new string('a', 65)}}}"},{"slug":"ok\n"},{"slug":"{{{new string('a', 64)}}}"}],
            "collections":[0,-1],
            "involved_companies":[{"developer":true,"company":{"id":-2,"country":620}},{"developer":true,"company":{"id":2,"country":-5}}],
            "total_rating":100.1,"total_rating_count":-1
            """);

        Assert.Equal([new string('a', 64)], traits.Tags);
        Assert.Empty(traits.Collections);
        Assert.Equal([2], traits.Developers);
        Assert.Empty(traits.Countries);
        Assert.Equal((null, 0), (traits.Rating, traits.Votes));
        Assert.Null(Read("\"total_rating\":-0.1").Rating);
        Assert.Null(Read("\"total_rating\":1e999").Rating);
    }

    [Fact]
    public void Long_lists_are_cut()
    {
        var numbers = Enumerable.Range(1, 500).ToList();
        var genres = string.Join(',', numbers.Select(number => "{\"slug\":\"tag-" + number + "\"}"));
        var companies = string.Join(',', numbers.Select(number => "{\"developer\":true,\"company\":{\"id\":" + number + ",\"country\":" + number + "}}"));
        var traits = Read($"\"genres\":[{genres}],\"collections\":[{string.Join(',', numbers)}],\"involved_companies\":[{companies}]");

        Assert.Equal((64, 32, 32, 32), (traits.Tags.Count, traits.Collections.Count, traits.Developers.Count, traits.Countries.Count));
    }

    [Fact]
    public void Stored_traits_with_missing_properties_have_empty_lists()
    {
        var traits = CatalogTraits.FromJson("{}");

        Assert.Empty(traits.Tags);
        Assert.Empty(traits.Collections);
        Assert.Empty(traits.Developers);
        Assert.Empty(traits.Countries);
    }

    private static CatalogTraits Read(string fields)
    {
        var json = $$"""{"id":1,"name":"Game"{{(fields.Length == 0 ? "" : ",")}}{{fields}}}""";
        var game = JsonSerializer.Deserialize<IgdbGame>(json, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
        return game!.ToDetails()!.Traits;
    }
}
