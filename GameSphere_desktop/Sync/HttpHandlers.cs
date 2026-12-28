namespace GameSphere_desktop.Sync;

/// <summary>The real connections. None follows redirects or keeps cookies, so a key or a request cannot end up somewhere else.</summary>
public static class HttpHandlers
{
    public static HttpMessageHandler ForServer(ServerAddress address) => Create(
        // Without https, a proxy would see the key outside this PC.
        useProxy: address.Uri.Scheme == Uri.UriSchemeHttps);

    public static HttpMessageHandler ForCovers() => Create(useProxy: true);

    public static HttpMessageHandler ForEpic() => Create(useProxy: true);

    private static SocketsHttpHandler Create(bool useProxy) => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = useProxy,
        // Otherwise an app open for days never notices that the address of the site changed.
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };
}
