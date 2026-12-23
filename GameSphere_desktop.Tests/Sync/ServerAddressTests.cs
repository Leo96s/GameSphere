using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Criterion 106 and risk A2: outside this PC, only <c>https</c>.</summary>
public sealed class ServerAddressTests
{
    [Theory]
    [InlineData("https://games.example.com", "https://games.example.com")]
    [InlineData("https://games.example.com/", "https://games.example.com")]
    [InlineData("https://games.example.com:8443", "https://games.example.com:8443")]
    [InlineData("https://games.example.com:443", "https://games.example.com")]
    [InlineData("  https://games.example.com  ", "https://games.example.com")]
    [InlineData("HTTPS://Games.Example.COM", "https://games.example.com")]
    [InlineData("https://192.168.1.20", "https://192.168.1.20")]
    [InlineData("https://[2001:db8::1]:8443", "https://[2001:db8::1]:8443")]
    [InlineData("http://localhost", "http://localhost")]
    [InlineData("http://localhost:8080", "http://localhost:8080")]
    [InlineData("HTTP://LOCALHOST:8080/", "http://localhost:8080")]
    [InlineData("http://127.0.0.1:5000", "http://127.0.0.1:5000")]
    [InlineData("http://[::1]:8080", "http://[::1]:8080")]
    public void Allowed_addresses_are_read(string text, string expected)
    {
        Assert.True(ServerAddress.TryParse(text, out var address));
        Assert.Equal(expected, address.ToString());
        Assert.Equal(new Uri(expected), address.Uri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("games.example.com")]
    [InlineData("/profile")]
    [InlineData("//games.example.com")]
    [InlineData("https://")]
    // Not encrypted, and not this PC.
    [InlineData("http://games.example.com")]
    [InlineData("http://192.168.1.20:8080")]
    [InlineData("http://0.0.0.0:8080")]
    [InlineData("http://127.0.0.2")]
    [InlineData("http://127.0.0.1.exemplo.com")]
    [InlineData("http://localhost.exemplo.com")]
    [InlineData("http://exemplolocalhost")]
    [InlineData("http://localhost.")]
    [InlineData("http://[::2]:8080")]
    [InlineData("http://[2001:db8::1]")]
    [InlineData("http://[::ffff:192.168.1.20]")]
    // Users, which hide where the address goes.
    [InlineData("https://someone@games.example.com")]
    [InlineData("https://someone:secret@games.example.com")]
    [InlineData("https://@games.example.com")]
    [InlineData("http://localhost@evil.example.com")]
    [InlineData("http://localhost:8080@evil.example.com")]
    [InlineData("http://evil.example.com\\@localhost")]
    // Paths, queries and fragments.
    [InlineData("https://games.example.com/site")]
    [InlineData("https://games.example.com?a=1")]
    [InlineData("https://games.example.com/?")]
    [InlineData("https://games.example.com#code")]
    [InlineData("https://games.example.com/#")]
    // Other schemes, and what is not an address.
    [InlineData("ftp://games.example.com")]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ws://localhost")]
    [InlineData("https://games example.com")]
    [InlineData("https://games.example.com:99999")]
    public void Other_addresses_are_refused(string? text)
    {
        Assert.False(ServerAddress.TryParse(text, out var address));
        Assert.Null(address);
    }

    [Fact]
    public void The_default_is_this_pc() => Assert.Equal("http://localhost:8080", ServerAddress.Default.ToString());

    [Fact]
    public void The_same_address_written_in_two_ways_is_equal()
    {
        Assert.True(ServerAddress.TryParse("HTTPS://Games.example.com:443/", out var one));
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var other));
        Assert.True(ServerAddress.TryParse("https://games.example.com:444", out var another));

        Assert.Equal(one, other);
        Assert.Equal(one.GetHashCode(), other.GetHashCode());
        Assert.NotEqual(one, another);
    }
}
