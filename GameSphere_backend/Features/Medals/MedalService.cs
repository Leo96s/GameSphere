namespace GameSphere_backend.Features.Medals;

/// <summary>
/// Works the medals out from the library on each read, so there is nothing stored that could
/// disagree with it. They give no XP, because the same feat would count twice.
/// </summary>
public sealed class MedalService(MedalFacts facts)
{
    public async Task<IReadOnlyList<MedalDto>> ListAsync(int userId, CancellationToken cancellationToken)
    {
        var library = await facts.ReadAsync(userId, cancellationToken);
        return Medal.All.Select(medal => MedalDto.From(medal, medal.Value(library))).ToList();
    }
}
