using System.Text;

namespace GameSphere_desktop.Storage;

/// <summary>The file of the stores that need one.</summary>
internal sealed class KeyFile(DataFolder folder)
{
    public static readonly Encoding Text = Encoding.UTF8;
    private readonly string _path = folder.FilePath("device.key");

    public byte[]? Read()
    {
        try
        {
            return File.ReadAllBytes(_path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            throw new KeyStoreException("The key file could not be read.", exception);
        }
    }

    public void Write(ReadOnlySpan<byte> content)
    {
        try
        {
            AtomicFile.Write(_path, content);
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            throw new KeyStoreException("The key file could not be written.", exception);
        }
    }

    public void Delete()
    {
        try
        {
            File.Delete(_path);
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            throw new KeyStoreException("The key file could not be deleted.", exception);
        }
    }

    private static bool IsFileFailure(Exception exception) => exception is IOException or UnauthorizedAccessException;
}
