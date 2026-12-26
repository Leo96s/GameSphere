using System.Net;
using System.Net.Sockets;
using System.Text;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The real connections, against a small server of the test in a free port of this PC.</summary>
public sealed class HttpHandlersTests
{
    [Fact]
    public async Task Redirects_are_not_followed_and_cookies_are_not_kept()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var requests = new List<string>();
        var serving = ServeAsync();
        Assert.True(ServerAddress.TryParse($"http://127.0.0.1:{port}", out var address));
        using var handler = HttpHandlers.ForServer(address);
        var api = new GameSphereApi(handler, address, () => "gsd_key", TimeProvider.System);

        await Assert.ThrowsAsync<ApiException>(() => api.CheckAsync(cancellationToken));
        await Assert.ThrowsAsync<ApiException>(() => api.CheckAsync(cancellationToken));
        listener.Stop();
        await serving;

        Assert.Equal(2, requests.Count);
        Assert.All(requests, request =>
        {
            Assert.StartsWith("GET /api/devices/current ", request);
            Assert.Contains("Authorization: Device gsd_key", request);
            Assert.DoesNotContain("Cookie:", request);
        });

        async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await listener.AcceptTcpClientAsync(cancellationToken);
                    var stream = client.GetStream();
                    using var reader = new StreamReader(stream, leaveOpen: true);
                    var request = new StringBuilder();
                    while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 } line)
                    {
                        request.AppendLine(line);
                    }

                    requests.Add(request.ToString());
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{port}/stolen\r\nSet-Cookie: a=b; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"),
                        cancellationToken);
                }
            }
            catch (Exception exception) when (exception is SocketException or InvalidOperationException)
            {
                // The test ended, while waiting for a request or just before.
            }
        }
    }

    [Fact]
    public void A_proxy_never_sees_a_request_without_https()
    {
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var site));
        using var local = Assert.IsType<SocketsHttpHandler>(HttpHandlers.ForServer(ServerAddress.Default));
        using var remote = Assert.IsType<SocketsHttpHandler>(HttpHandlers.ForServer(site));
        using var covers = Assert.IsType<SocketsHttpHandler>(HttpHandlers.ForCovers());

        Assert.False(local.UseProxy);
        Assert.All([local, remote, covers], handler => Assert.False(handler.AllowAutoRedirect || handler.UseCookies));
    }
}
