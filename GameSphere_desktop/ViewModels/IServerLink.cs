using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>Everything the app does with the site of one address.</summary>
public interface IServerLink : IDisposable
{
    /// <summary>Whether this PC has a key for this address.</summary>
    /// <exception cref="KeyStoreException">The system did not give the key.</exception>
    Task<bool> LoadKeyAsync();

    /// <summary>What is read of the account, with the key of this PC.</summary>
    ILibrarySite Library { get; }

    /// <summary>The changes to the library, with the key of this PC.</summary>
    IEditSite Edit { get; }

    /// <summary>The catalogue, Steam, the contact and the PCs, with the key of this PC.</summary>
    IAccountSite Account { get; }

    /// <summary>The hours of the stores, with the key of this PC.</summary>
    IStoreSite Stores { get; }

    /// <exception cref="ApiException">The code could not be asked for.</exception>
    Task<PairingOutcome> PairAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken);

    /// <exception cref="ApiException">The site did not say if this PC is still linked.</exception>
    Task CheckAsync(CancellationToken cancellationToken);

    Task<ImportSummary> ImportAsync(CancellationToken cancellationToken);

    Task<ImportSummary> ConfirmAsync(IReadOnlyList<Choice> choices, CancellationToken cancellationToken);

    /// <summary>Sends the sessions and saves that wait.</summary>
    Task<SendSummary> SendQueueAsync(CancellationToken cancellationToken);

    /// <exception cref="ApiException">The PC is still linked.</exception>
    Task UnlinkAsync(CancellationToken cancellationToken);

    /// <exception cref="KeyStoreException">The key is not used any more, but the system still has it.</exception>
    Task ForgetKeyAsync();
}

/// <summary>The real one.</summary>
public sealed class ServerLink : IServerLink
{
    private readonly HttpMessageHandler _handler;
    private readonly DeviceKey _key;
    private readonly GameSphereApi _api;
    private readonly Pairing _pairing;
    private readonly LibraryImporter _importer;
    private readonly OutboxSender _sender;

    public ServerLink(
        ServerAddress address, HttpMessageHandler handler, IKeyStore store, LocalState state, Outbox outbox,
        Func<Uri, Task> openBrowser, TimeProvider clock, IErrorLog log,
        ServerWake? wake = null)
    {
        _handler = handler;
        _key = new DeviceKey(store, address, log);
        _api = new GameSphereApi(handler, address, () => _key.Current, clock, wake);
        _pairing = new Pairing(_api, _key, state, openBrowser, clock, log);
        _importer = new LibraryImporter(_api, state, _key, log);
        _sender = new OutboxSender(_api, state, outbox, _key, log);
    }

    public ILibrarySite Library => _api;

    public IStoreSite Stores => _api;

    public IEditSite Edit => _api;

    public IAccountSite Account => _api;

    public async Task<bool> LoadKeyAsync() => await _key.LoadAsync() is not null;

    public Task<PairingOutcome> PairAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken) =>
        _pairing.RunAsync(pcName, show, cancellationToken);

    public Task CheckAsync(CancellationToken cancellationToken) => _api.CheckAsync(cancellationToken);

    public Task<ImportSummary> ImportAsync(CancellationToken cancellationToken) => _importer.RunAsync(cancellationToken);

    public Task<ImportSummary> ConfirmAsync(IReadOnlyList<Choice> choices, CancellationToken cancellationToken) =>
        _importer.ConfirmAsync(choices, cancellationToken);

    public Task<SendSummary> SendQueueAsync(CancellationToken cancellationToken) => _sender.RunAsync(cancellationToken);

    public Task UnlinkAsync(CancellationToken cancellationToken) => _api.UnlinkAsync(cancellationToken);

    public Task ForgetKeyAsync() => _key.DeleteAsync();

    public void Dispose() => _handler.Dispose();
}
