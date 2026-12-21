using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Medals;

/// <summary>
/// Works the medals out from the library on each read, so there is nothing stored that could
/// disagree with it. They give no XP, because the same feat would count twice.
/// </summary>
public sealed class MedalService(AppDbContext context, AchievementService achievements)
{
    public async Task<IReadOnlyList<MedalDto>> ListAsync(int userId, CancellationToken cancellationToken)
    {
        var games = await context.LibraryEntries.AsNoTracking()
            .Where(entry => entry.UserId == userId)
            .Select(entry => new
            {
                entry.Genres,
                Minutes = entry.PlayTimes.Where(record => record.Source == entry.SelectedPlayTimeSource).Sum(record => (long)record.Minutes),
            })
            .ToListAsync(cancellationToken);
        var completed = await achievements.CountByDifficultyAsync(userId, cancellationToken);

        return Medal.All.Select(medal => MedalDto.From(medal, medal.Family switch
        {
            MedalFamily.Games => games.Count,
            MedalFamily.Hours => games.Sum(game => game.Minutes) / 60,
            MedalFamily.Achievements => completed.Values.Sum(),
            MedalFamily.HardAchievements => completed.GetValueOrDefault(AchievementDifficulty.Hard) + completed.GetValueOrDefault(AchievementDifficulty.Epic),
            MedalFamily.Genre => games.Count(game => game.Genres.Contains(medal.Id)),
            _ => throw new InvalidOperationException($"The medal family {medal.Family} has no rule."),
        })).ToList();
    }
}
