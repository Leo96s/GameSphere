using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Views;

public partial class LibraryView : UserControl
{
    private LibraryViewModel? _model;
    // Where the focus was in the pages, to give it back when a question closes.
    private Control? _last;
    private LibraryCardViewModel? _lastCard;
    private Control? _shown;
    private LibraryPage _page;
    // What opened the copies, to give it the focus back.
    private Control? _opener;

    public LibraryView()
    {
        InitializeComponent();
        pages.AddHandler(
            GotFocusEvent,
            (_, e) =>
            {
                _last = e.Source as Control;
                if (_last is Button { DataContext: LibraryCardViewModel card } button && button.Classes.Contains("gameCard"))
                {
                    _lastCard = card;
                }
            },
            RoutingStrategies.Bubble);
        DataContextChanged += (_, _) => Follow();
    }

    private void Follow()
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnChanged;
            _model.FocusWanted -= GiveBack;
        }

        _model = DataContext as LibraryViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnChanged;
            _model.FocusWanted += GiveBack;
            (_shown, _page) = (Sub(), _model.Page);
        }
    }

    // Back from a page over the library, which is shown again with no focus.
    private void GiveBack() => Dispatcher.UIThread.Post(
        () => (Sub() ?? Before())?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);

    private Control? Sub() => _model is { ShowsRocketQuestion: true } ? askingRocket
        : _model is { IsAsking: true } ? asking
        : _model is { IsAskingPlayer: true } ? askingPlayer
        : _model is { ShowsHeld: true } ? held
        : null;

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        var sub = Sub();
        var page = _model!.Page;
        var isNewQuestion = (e.PropertyName == nameof(LibraryViewModel.Question) && sub == asking)
            || (e.PropertyName == nameof(LibraryViewModel.PlayerAsked) && sub == askingPlayer);
        var isNewPage = sub is null && _shown is null && page != _page;
        if (sub == _shown && !isNewQuestion && !isNewPage)
        {
            return;
        }

        if (isNewPage && page == LibraryPage.Copies)
        {
            _opener = _last;
        }

        var back = isNewPage && page == LibraryPage.ThisPc && _page == LibraryPage.Copies ? _opener : null;
        (_shown, _page) = (sub, page);
        // After the layout, so that what takes the focus is already there.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_shown == sub && _page == page)
                {
                    var next = back is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && back.IsAttachedToVisualTree()
                        ? back
                        : isNewPage ? First(page) : Before();
                    (sub ?? next)?.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Loaded);
    }

    private Control? Before() => _last is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } last && last.IsAttachedToVisualTree()
        ? last
        : First(_page);

    // The way back of a page, or the card that was opened.
    private Control? First(LibraryPage page) => page switch
    {
        LibraryPage.Cards => Shown(cards).FirstOrDefault(button => button.DataContext == _lastCard && button.Classes.Contains("gameCard"))
            // The game of that card can have been removed.
            ?? Shown(cards).FirstOrDefault(button => button.Classes.Contains("gameCard")),
        LibraryPage.Game => Shown(sheet).FirstOrDefault(button => button.Name is "back" or "backBlocked"),
        LibraryPage.Copies => Shown(copies).FirstOrDefault(button => button.Name == "back"),
        _ => Shown(pc).Concat(Shown(minecraft)).FirstOrDefault(button => button.Name is "back" or "backToLibrary"),
    };

    private static IEnumerable<Button> Shown(Control page) =>
        page.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible);
}
