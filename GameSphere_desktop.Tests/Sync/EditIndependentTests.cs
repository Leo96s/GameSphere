using System.Net;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>A8 of the contract: a downloaded save has its own size limit.</summary>
public sealed class EditIndependentTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task A_download_takes_at_most_50_MB(int over, bool isTaken)
    {
        var size = (int)SaveRules.MaxBytes + over;
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[size]) });
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        var api = new GameSphereApi(handler, address, () => FakeLibrary.Key, new ManualClock());

        var download = api.SaveContentAsync(1, 2, TestContext.Current.CancellationToken);

        if (isTaken)
        {
            Assert.Equal(size, (await download).Length);
        }
        else
        {
            await Assert.ThrowsAsync<ApiException>(() => download);
        }
    }
}
