using GameSphere_backend.Data;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Catalog;

/// <summary>Reads how long games take and keeps it with games that are already in our catalogue.</summary>
public sealed class GameLengthReader(AppDbContext context, IgdbClient client, TimeProvider clock)
{
    public async Task ReadAsync(IReadOnlyCollection<CatalogGameDetails> games, CancellationToken cancellationToken)
    {
        var ids = games.Select(game => game.Id).Concat(games.SelectMany(game => game.AddOns).Select(addOn => addOn.Id)).Distinct().ToList();
        var times = await client.FindTimesAsync(ids, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var game in games)
        {
            var own = times.GetValueOrDefault(game.Id);
            var addOns = game.AddOns
                .Where(addOn => times.GetValueOrDefault(addOn.Id)?.Longest is not null)
                .Select(addOn => new CatalogAddOn(addOn.Name, times[addOn.Id].Longest!.Value))
                .ToList();
            await context.CatalogGames.Where(known => known.Id == game.Id).ExecuteUpdateAsync(
                set => set
                    .SetProperty(known => known.StoryMinutes, own == null ? null : own.Story)
                    .SetProperty(known => known.NormalMinutes, own == null ? null : own.Normal)
                    .SetProperty(known => known.CompleteMinutes, own == null ? null : own.Complete)
                    .SetProperty(known => known.IsEndless, game.IsEndless)
                    .SetProperty(known => known.AddOns, addOns)
                    .SetProperty(known => known.LengthReadAt, now),
                cancellationToken);
        }
    }
}
