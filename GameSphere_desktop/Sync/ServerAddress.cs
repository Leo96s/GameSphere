using System.Diagnostics.CodeAnalysis;

namespace GameSphere_desktop.Sync;

/// <summary>Where the site is. Outside this PC it is always <c>https</c>.</summary>
public sealed class ServerAddress : IEquatable<ServerAddress>
{
    private ServerAddress(Uri uri) => Uri = uri;

    public static ServerAddress Default { get; } = new(new Uri("http://localhost:8080"));

    public Uri Uri { get; }

    public static bool TryParse(string? text, [NotNullWhen(true)] out ServerAddress? address)
    {
        address = null;
        var typed = text?.Trim();
        // An empty user, query or fragment disappears when the address is read.
        if (typed is null || typed.AsSpan().ContainsAny("@?#\\")
            || !Uri.TryCreate(typed, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/")
        {
            return false;
        }

        var isAllowed = uri.Scheme == Uri.UriSchemeHttps
            || (uri.Scheme == Uri.UriSchemeHttp && uri.Host is ("localhost" or "127.0.0.1" or "[::1]"));
        if (!isAllowed)
        {
            return false;
        }

        address = new ServerAddress(new Uri(uri.GetLeftPart(UriPartial.Authority)));
        return true;
    }

    public bool Equals(ServerAddress? other) => other is not null && ToString() == other.ToString();

    public override bool Equals(object? obj) => Equals(obj as ServerAddress);

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);

    /// <summary>Without a slash at the end.</summary>
    public override string ToString() => Uri.GetLeftPart(UriPartial.Authority);
}
