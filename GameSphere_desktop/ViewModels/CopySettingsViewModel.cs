using GameSphere_desktop.Copies;
using GameSphere_desktop.Localization;

namespace GameSphere_desktop.ViewModels;

/// <summary>In the preferences: how much the copies can take, how many are kept and where they go.</summary>
public sealed class CopySettingsViewModel : ObservableObject
{
    private const long Gigabyte = 1024L * 1024 * 1024;
    private static readonly int[] Sizes = [5, 10, 25, 50, 100];
    private static readonly int[] Numbers = [1, 2, 3, 5, 10];

    private readonly AppSession _session;
    private readonly Texts _texts;
    private readonly IDesktop _desktop;
    private readonly Announcer _announcer;
    private readonly Dictionary<int, FilterOption> _sizes = [];
    private readonly Dictionary<int, FilterOption> _numbers = [];
    private Func<Task<long>> _measure;
    private long? _used;
    private int _measuring;
    private TextKey? _error;

    internal CopySettingsViewModel(AppSession session, Texts texts, IDesktop desktop, Announcer announcer)
    {
        (_session, _texts, _desktop, _announcer) = (session, texts, desktop, announcer);
        _measure = () => Task.Run(() => session.Copies.UsedBytes);
        ChangeCommand = new AsyncCommand(ChangeAsync);
        RetryCommand = new AsyncCommand(RetryAsync);
        OpenCommand = new AsyncCommand(OpenAsync);
        session.Copies.Changed += Refresh;
        session.Changed += Refresh;
        texts.PropertyChanged += (_, _) =>
        {
            foreach (var option in _sizes.Values.Concat(_numbers.Values))
            {
                option.Refresh();
            }

            Refresh();
        };
        Refresh();
    }

    /// <summary>Adds up the space of the copies. Another one only to hold the screen while it works.</summary>
    public Func<Task<long>> Measure
    {
        get => _measure;
        set
        {
            (_measure, _used) = (value, null);
            Refresh();
        }
    }

    public AsyncCommand ChangeCommand { get; }

    public AsyncCommand RetryCommand { get; }

    public AsyncCommand OpenCommand { get; }

    public bool IsMeasuring => _used is null;

    public bool IsMeasured => _used is not null;

    public string Used => _texts.With(
        TextKey.SpaceOf, _used is null or 0 ? "0 GB" : _texts.Size(_used.Value), Gigabytes(_session.Copies.MaxGb));

    public double Ratio => Math.Min(1, (_used ?? 0) / (double)(_session.Copies.MaxGb * Gigabyte));

    public bool IsFull { get; private set; }

    public IReadOnlyList<FilterOption> SizeOptions { get; private set; } = [];

    public IReadOnlyList<FilterOption> NumberOptions { get; private set; } = [];

    public FilterOption? Size
    {
        get => _sizes.GetValueOrDefault(_session.Copies.MaxGb);
        set
        {
            // A list forgets what was selected while it is drawn again.
            if (value is not null && int.Parse(value.Value, System.Globalization.CultureInfo.InvariantCulture) is var size
                && size != _session.Copies.MaxGb)
            {
                _ = KeepAsync(_session.Copies.PerItem, size, TextKey.LimitSaved);
            }
        }
    }

    public FilterOption? Number
    {
        get => _numbers.GetValueOrDefault(_session.Copies.PerItem);
        set
        {
            if (value is not null && int.Parse(value.Value, System.Globalization.CultureInfo.InvariantCulture) is var number
                && number != _session.Copies.PerItem)
            {
                _ = KeepAsync(number, _session.Copies.MaxGb, TextKey.KeepSaved);
            }
        }
    }

    public string Folder => _session.Copies.Folder;

    public bool IsGone => _session.Copies.IsFolderMissing;

    public bool IsThere => !IsGone;

    public bool CanOpen { get; private set; }

    public string? Error => _error is { } error ? _texts[error] : null;

    public bool HasError => _error is not null;

    private string Gigabytes(int number) => $"{number.ToString("N0", _texts.Culture)} GB";

    /// <summary>Looks again, as when the page is shown: a disk can have been plugged or unplugged.</summary>
    internal void Refresh()
    {
        IsFull = _session.Copies.Subjects.Any(subject => subject.Waiting == CopyWait.NoSpace);
        CanOpen = Directory.Exists(_session.Copies.Folder);
        SizeOptions = Options(_sizes, SizeOptions, Sizes, _session.Copies.MaxGb, Gigabytes);
        NumberOptions = Options(
            _numbers, NumberOptions, Numbers, _session.Copies.PerItem, number => number.ToString(_texts.Culture));
        RaiseAll();
        _ = MeasureAsync();
    }

    // What was chosen by hand in the file of the settings is offered too.
    private static IReadOnlyList<FilterOption> Options(
        Dictionary<int, FilterOption> known, IReadOnlyList<FilterOption> shown, int[] usual, int current, Func<int, string> text)
    {
        var wanted = usual.Append(current).Distinct().Order().Select(number =>
        {
            if (!known.TryGetValue(number, out var option))
            {
                known[number] = option = new FilterOption(
                    number.ToString(System.Globalization.CultureInfo.InvariantCulture), () => text(number));
            }

            return option;
        }).ToList();
        return wanted.SequenceEqual(shown) ? shown : wanted;
    }

    private async Task MeasureAsync()
    {
        var measuring = ++_measuring;
        var used = await _measure();
        if (measuring == _measuring)
        {
            _used = used;
            RaiseAll();
        }
    }

    private async Task KeepAsync(int perItem, int maxGb, TextKey said)
    {
        await _session.SetCopyLimitsAsync(perItem, maxGb);
        _announcer.Say(_texts[said]);
        Refresh();
    }

    private async Task ChangeAsync()
    {
        if (await _desktop.PickFolderAsync(_texts[TextKey.ChooseFolder]) is not { } folder)
        {
            return;
        }

        _error = await _session.SetCopiesFolderAsync(folder) switch
        {
            CopyFolderAnswer.Refused => TextKey.CopiesFolderRefused,
            CopyFolderAnswer.Missing => TextKey.CopiesFolderAbsent,
            _ => null,
        };
        Refresh();
    }

    private async Task RetryAsync()
    {
        var work = _session.Copies.Retry();
        Refresh();
        await work;
        Refresh();
    }

    private async Task OpenAsync()
    {
        try
        {
            await _desktop.OpenFolderAsync(_session.Copies.Folder);
        }
        catch (IOException)
        {
            _announcer.Say(_texts[TextKey.LooseFolderFailed]);
        }
    }
}
