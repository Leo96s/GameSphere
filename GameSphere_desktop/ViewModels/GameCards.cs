using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>Keeps one <see cref="GameViewModel"/> for each game, so that a change in one does not redraw the others.</summary>
public sealed class GameCards
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private Dictionary<object, GameViewModel> _known = [];

    public GameCards(AppSession session, Texts texts)
    {
        (_session, _texts) = (session, texts);
        texts.PropertyChanged += (_, _) =>
        {
            foreach (var game in _known.Values)
            {
                game.RefreshTexts();
            }
        };
    }

    public IReadOnlyList<GameViewModel> Of(IEnumerable<LocalGame> games) =>
        Keep(games, game => new GameViewModel(_session, _texts, game));

    public IReadOnlyList<GameViewModel> Of(IEnumerable<FoundGame> games) =>
        Keep(games, game => new GameViewModel(_session, _texts, game));

    private List<GameViewModel> Keep<T>(IEnumerable<T> games, Func<T, GameViewModel> create)
        where T : class
    {
        var used = new Dictionary<object, GameViewModel>();
        var cards = new List<GameViewModel>();
        foreach (var game in games)
        {
            var card = _known.GetValueOrDefault(game) ?? create(game);
            used[game] = card;
            cards.Add(card);
        }

        _known = used;
        return cards;
    }
}
