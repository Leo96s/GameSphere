namespace GameSphere_desktop;

/// <summary>Where the app notes what failed. Never receives keys, codes or the text of an exception.</summary>
public interface IErrorLog
{
    void Write(string where, Exception error);
}
