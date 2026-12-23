using System.Collections.ObjectModel;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>
/// The games to confirm. There is a single one in the app, so that what was picked and not sent stays when the person
/// goes to another screen.
/// </summary>
public sealed class DoubtsViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly Announcer _announcer;
    private bool _isUpdating;

    public DoubtsViewModel(AppSession session, Texts texts, Announcer announcer)
    {
        (_session, _texts, _announcer) = (session, texts, announcer);
        PickFirstCommand = new Command(PickFirst);
        ConfirmCommand = new AsyncCommand(ConfirmAsync, () => Picked.Any());
        session.Changed += Refresh;
        texts.PropertyChanged += (_, _) => RefreshTexts();
        Refresh();
    }

    public ObservableCollection<DoubtViewModel> Items { get; } = [];

    public Command PickFirstCommand { get; }

    public AsyncCommand ConfirmCommand { get; }

    public int OpenCount => Items.Count(item => item.IsOpen);

    public bool HasItems => Items.Count > 0;

    public bool HasOpen => OpenCount > 0;

    /// <summary>There is still a first one to pick.</summary>
    public bool CanPickFirst => Items.Any(item => item is { IsOpen: true, HasCandidates: true });

    public string Title => HasOpen
        ? _texts.Count(OpenCount, TextKey.ToConfirmOne, TextKey.ToConfirmMany)
        : _texts[TextKey.AllConfirmed];

    public string ConfirmText
    {
        get
        {
            var added = Picked.Count(choice => choice.Kind != ChoiceKind.Skip);
            return added > 0 ? _texts.Count(added, TextKey.AddGamesOne, TextKey.AddGamesMany)
                : _texts[Picked.Any() ? TextKey.SaveChoices : TextKey.AddChosen];
        }
    }

    private IEnumerable<Choice> Picked => Items.Where(item => item.IsOpen).Select(item => item.Picked?.Choice).OfType<Choice>();

    /// <summary>Takes away the ones that were already answered.</summary>
    public void ForgetAnswered()
    {
        Items.SyncTo([.. Items.Where(item => item.IsOpen)]);
        RaiseTotals();
    }

    private void Refresh()
    {
        var known = Items.ToDictionary(item => item.Id);
        var wanted = new List<DoubtViewModel>();
        _isUpdating = true;
        foreach (var game in _session.Games)
        {
            var item = known.GetValueOrDefault(game.Id);
            if (game.Status != LocalGameStatus.ToConfirm && item?.IsAnswered != true)
            {
                continue;
            }

            item?.Update(game);
            wanted.Add(item ?? new DoubtViewModel(game, _texts, OnPicked));
        }

        _isUpdating = false;
        Items.SyncTo(wanted);
        RaiseTotals();
    }

    private void RefreshTexts()
    {
        foreach (var item in Items)
        {
            item.RefreshTexts();
        }

        RaiseTotals();
    }

    private void PickFirst()
    {
        _isUpdating = true;
        foreach (var item in Items.Where(item => item.IsOpen))
        {
            item.PickFirst();
        }

        _isUpdating = false;
        RaiseTotals();
    }

    private async Task ConfirmAsync()
    {
        var choices = Picked.ToList();
        foreach (var item in Items.Where(item => item is { IsOpen: true, Picked: not null }))
        {
            item.Answer();
        }

        RaiseTotals();
        await _session.ConfirmAsync(choices);
        foreach (var item in Items)
        {
            item.ReopenIfUnanswered();
        }

        RaiseTotals();
        if (_session.Failure is null && _session.Problem is null)
        {
            _announcer.Say(_texts[choices.Any(choice => choice.Kind != ChoiceKind.Skip) ? TextKey.GamesAdded : TextKey.ChoicesSaved]);
        }
    }

    private void OnPicked()
    {
        if (!_isUpdating)
        {
            RaiseTotals();
        }
    }

    private void RaiseTotals()
    {
        RaiseAll();
        ConfirmCommand.Refresh();
    }
}
