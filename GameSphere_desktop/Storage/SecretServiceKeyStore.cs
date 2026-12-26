using System.Text;
using Tmds.DBus.Protocol;

namespace GameSphere_desktop.Storage;

/// <summary>
/// The keyring of the Linux desktop, by the Secret Service specification of freedesktop.org. The session is
/// "plain" because the bus of the user is already private to them.
/// </summary>
public sealed class SecretServiceKeyStore(string application = "gamesphere-desktop") : IKeyStore
{
    private const string Service = "org.freedesktop.secrets";
    private const string ServicePath = "/org/freedesktop/secrets";
    private const string ServiceInterface = "org.freedesktop.Secret.Service";
    private const string CollectionInterface = "org.freedesktop.Secret.Collection";
    private const string ItemInterface = "org.freedesktop.Secret.Item";
    private const string PromptInterface = "org.freedesktop.Secret.Prompt";
    /// <summary>What the service answers instead of an object that does not exist, or of a prompt that is not needed.</summary>
    private const string NoObject = "/";
    private static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(15);
    // The person may have to find and type a password.
    private static readonly TimeSpan PromptLimit = TimeSpan.FromMinutes(5);

    public Task<string?> ReadAsync() => WithServiceAsync(async bus =>
    {
        if ((await FindUnlockedAsync(bus)).FirstOrDefault() is not { } item)
        {
            return null;
        }

        var session = await OpenSessionAsync(bus);
        var secret = await CallAsync(bus, item, ItemInterface, "GetSecret", "o",
            (ref MessageWriter writer) => writer.WriteObjectPath(session),
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.AlignStruct();
                reader.ReadObjectPath();
                reader.ReadArrayOfByte();
                return reader.ReadArrayOfByte();
            });
        return Encoding.UTF8.GetString(secret);
    });

    /// <summary>
    /// A text of one line only. A keyring without a password is a text file, and gnome-keyring writes a line break
    /// there as it is: at the next start it refuses the whole file, with the passwords of every other program.
    /// </summary>
    public Task SaveAsync(string key) => key.Any(char.IsControl)
        ? Task.FromException(new KeyStoreException("The secret service only takes a text of one line."))
        : SaveLineAsync(key);

    private Task SaveLineAsync(string key) => WithServiceAsync(async bus =>
    {
        var collection = await CallAsync(bus, ServicePath, ServiceInterface, "ReadAlias", "s",
            (ref MessageWriter writer) => writer.WriteString("default"),
            static (message, _) => message.GetBodyReader().ReadObjectPathAsString());
        if (collection == NoObject)
        {
            throw new KeyStoreException("The secret service has no default collection.");
        }

        await UnlockAsync(bus, [collection]);
        var session = await OpenSessionAsync(bus);
        var prompt = await CallAsync(bus, collection, CollectionInterface, "CreateItem", "a{sv}(oayays)b",
            (ref MessageWriter writer) =>
            {
                var properties = writer.WriteDictionaryStart();
                writer.WriteDictionaryEntryStart();
                writer.WriteString(ItemInterface + ".Label");
                writer.WriteVariantString("GameSphere");
                writer.WriteDictionaryEntryStart();
                writer.WriteString(ItemInterface + ".Attributes");
                writer.WriteSignature("a{ss}");
                WriteAttributes(ref writer);
                writer.WriteDictionaryEnd(properties);
                writer.WriteStructureStart();
                writer.WriteObjectPath(session);
                writer.WriteArray(Array.Empty<byte>());
                writer.WriteArray(Encoding.UTF8.GetBytes(key));
                writer.WriteString("text/plain");
                writer.WriteBool(true);
            },
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.ReadObjectPath();
                return reader.ReadObjectPathAsString();
            });
        await PromptAsync(bus, prompt);
        return true;
    });

    public Task DeleteAsync() => WithServiceAsync(async bus =>
    {
        foreach (var item in await FindUnlockedAsync(bus))
        {
            await PromptAsync(bus, await CallAsync(bus, item, ItemInterface, "Delete", null, null,
                static (message, _) => message.GetBodyReader().ReadObjectPathAsString()));
        }

        return true;
    });

    private static async Task<T> WithServiceAsync<T>(Func<DBusConnection, Task<T>> work)
    {
        if (DBusAddress.Session is not { } address)
        {
            throw new SecretServiceMissingException();
        }

        try
        {
            using var bus = new DBusConnection(address);
            await bus.ConnectAsync().AsTask().WaitAsync(CallLimit);
            if (!(await bus.ListServicesAsync().WaitAsync(CallLimit)).Contains(Service)
                && !(await bus.ListActivatableServicesAsync().WaitAsync(CallLimit)).Contains(Service))
            {
                throw new SecretServiceMissingException();
            }

            return await work(bus);
        }
        catch (DBusErrorReplyException exception) when (exception.ErrorName == "org.freedesktop.DBus.Error.ServiceUnknown")
        {
            throw new SecretServiceMissingException(exception);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or TimeoutException or IOException)
        {
            throw new KeyStoreException("The secret service failed.", exception);
        }
    }

    private async Task<IReadOnlyList<string>> FindUnlockedAsync(DBusConnection bus)
    {
        var (unlocked, locked) = await CallAsync(bus, ServicePath, ServiceInterface, "SearchItems", "a{ss}", WriteAttributes,
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (ReadPaths(ref reader), ReadPaths(ref reader));
            });
        if (locked.Length > 0)
        {
            await UnlockAsync(bus, locked);
        }

        return [.. unlocked, .. locked];
    }

    private static async Task UnlockAsync(DBusConnection bus, string[] objects) =>
        await PromptAsync(bus, await CallAsync(bus, ServicePath, ServiceInterface, "Unlock", "ao",
            (ref MessageWriter writer) => writer.WriteArray(objects.Select(path => new ObjectPath(path)).ToArray()),
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                ReadPaths(ref reader);
                return reader.ReadObjectPathAsString();
            }));

    private static Task<string> OpenSessionAsync(DBusConnection bus) =>
        CallAsync(bus, ServicePath, ServiceInterface, "OpenSession", "sv",
            static (ref MessageWriter writer) =>
            {
                writer.WriteString("plain");
                writer.WriteVariantString(string.Empty);
            },
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.ReadVariantValue();
                return reader.ReadObjectPathAsString();
            });

    /// <summary>Lets the service ask the person, when it has to, and waits for the answer.</summary>
    private static async Task PromptAsync(DBusConnection bus, string prompt)
    {
        if (prompt == NoObject)
        {
            return;
        }

        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Watched before it is shown, so that a quick answer is not missed.
        using var watch = await bus.WatchSignalAsync(Service, prompt, PromptInterface, "Completed",
            static (message, _) => message.GetBodyReader().ReadBool(),
            (Notification<bool> completed) =>
            {
                if (completed.HasValue)
                {
                    answer.TrySetResult(completed.Value);
                }
                else
                {
                    answer.TrySetException(new KeyStoreException("The secret service stopped answering.", completed.Exception));
                }
            },
            ObserverFlags.EmitOnOwnerChanged | ObserverFlags.EmitOnConnectionFailed, emitOnCapturedContext: false);
        await CallAsync(bus, prompt, PromptInterface, "Prompt", "s",
            static (ref MessageWriter writer) => writer.WriteString(string.Empty), static (_, _) => true);
        if (await answer.Task.WaitAsync(PromptLimit))
        {
            throw new KeyStoreException("The person refused to unlock the secret service.");
        }
    }

    private void WriteAttributes(ref MessageWriter writer)
    {
        var attributes = writer.WriteDictionaryStart();
        writer.WriteDictionaryEntryStart();
        writer.WriteString("application");
        writer.WriteString(application);
        writer.WriteDictionaryEntryStart();
        writer.WriteString("kind");
        writer.WriteString("device-key");
        writer.WriteDictionaryEnd(attributes);
    }

    private static string[] ReadPaths(ref Reader reader) => [.. reader.ReadArrayOfObjectPath().Select(path => path.ToString())];

    private delegate void WriteBody(ref MessageWriter writer);

    private static Task<T> CallAsync<T>(
        DBusConnection bus, string path, string @interface, string member, string? signature, WriteBody? write, MessageValueReader<T> read)
    {
        return bus.CallMethodAsync(Create(), read).WaitAsync(CallLimit);

        MessageBuffer Create()
        {
            var writer = bus.GetMessageWriter();
            try
            {
                writer.WriteMethodCallHeader(Service, path, @interface, member, signature);
                write?.Invoke(ref writer);
                return writer.CreateMessage();
            }
            finally
            {
                writer.Dispose();
            }
        }
    }
}
