using System.Runtime.InteropServices;

namespace GameSphere_desktop.RocketLeague;

/// <summary>Cuts the JSON objects, which come one after another, out of what the game sends.</summary>
public sealed class StatsStream
{
    public const int MaxMessage = 1024 * 1024;
    // How every message starts. Inside a text of JSON the quotes come with a backslash, so it is only found at a start.
    private static ReadOnlySpan<byte> Start => "{\"Event\""u8;
    private readonly List<byte> _message = [];
    private int _depth;
    private bool _inText;
    private bool _escaped;

    /// <returns>The objects that ended in these bytes. What is outside an object, or too long, is left out.</returns>
    public IReadOnlyList<byte[]> Add(ReadOnlySpan<byte> bytes)
    {
        var found = new List<byte[]>();
        foreach (var one in bytes)
        {
            if (_depth == 0 && one != '{')
            {
                continue;
            }

            _message.Add(one);
            // A new message inside one that did not end: what there was is garbage or was cut.
            if (one == '"' && _message.Count > Start.Length && CollectionsMarshal.AsSpan(_message).EndsWith(Start))
            {
                _message.RemoveRange(0, _message.Count - Start.Length);
                (_depth, _inText, _escaped) = (1, false, false);
                continue;
            }

            if (_inText)
            {
                _inText = _escaped || one != '"';
                _escaped = !_escaped && one == '\\';
            }
            else if (one == '"')
            {
                _inText = true;
            }
            else if (one == '{')
            {
                _depth++;
            }
            else if (one == '}' && --_depth == 0)
            {
                found.Add([.. _message]);
                _message.Clear();
            }

            if (_message.Count >= MaxMessage)
            {
                _message.Clear();
                (_depth, _inText, _escaped) = (0, false, false);
            }
        }

        return found;
    }
}
