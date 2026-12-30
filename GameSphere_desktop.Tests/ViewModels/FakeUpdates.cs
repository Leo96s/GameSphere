using GameSphere_desktop.Startup;
using GameSphere_desktop.Updates;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Not installed until a test says otherwise, so that nothing is looked for.</summary>
internal sealed class FakeUpdater : IUpdater
{
    public bool IsInstalled { get; set; }

    public string Version { get; set; } = "0.1.0";

    /// <summary>What the next looks find.</summary>
    public NewVersion? Found { get; set; }

    public Func<Task<NewVersion?>>? Check { get; set; }

    public int Checks { get; private set; }

    public Func<Action<int>, CancellationToken, Task> Download { get; set; } = (progress, _) =>
    {
        progress(100);
        return Task.CompletedTask;
    };

    public int Downloads { get; private set; }

    public bool IsWritable { get; set; } = true;

    public Exception? OnApply { get; set; }

    /// <summary>The restart arguments of each installation.</summary>
    public List<IReadOnlyList<string>> Applied { get; } = [];

    public Task<NewVersion?> CheckAsync(CancellationToken cancellationToken)
    {
        Checks++;
        return Check is null ? Task.FromResult(Found) : Check();
    }

    public Task DownloadAsync(NewVersion version, Action<int> progress, CancellationToken cancellationToken)
    {
        Downloads++;
        return Download(progress, cancellationToken);
    }

    public bool CanReplace() => IsWritable;

    public void ApplyOnExit(NewVersion version, IReadOnlyList<string> restartArguments)
    {
        if (OnApply is not null)
        {
            throw OnApply;
        }

        Applied.Add(restartArguments);
    }
}

internal sealed class FakeAutostart : IAutostart
{
    public AutostartState State { get; set; } = AutostartState.NotInstalled;

    /// <summary>The system does not let it change.</summary>
    public bool Refuses { get; set; }

    public int Repairs { get; private set; }

    public AutostartState Read() => State;

    public void TurnOn() => Change(AutostartState.On);

    public void TurnOff() => Change(AutostartState.Off);

    public void Repair() => Repairs++;

    private void Change(AutostartState state) =>
        State = Refuses ? throw new UnauthorizedAccessException("Refused.") : state;
}
