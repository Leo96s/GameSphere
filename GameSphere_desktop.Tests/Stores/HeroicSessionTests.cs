using GameSphere_desktop.Stores;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Stores;

public sealed class HeroicSessionTests : IDisposable
{
    private readonly FakeHeroic _heroic = new();
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly MemoryLog _log = new();

    private HeroicSession Session => new(_heroic.Home, _clock, _log);

    private DateTimeOffset Tomorrow => _clock.GetUtcNow().AddDays(1);

    public void Dispose() => _heroic.Dispose();

    [Theory]
    [InlineData(FakeHeroic.Native)]
    [InlineData(FakeHeroic.Flatpak)]
    public void The_session_of_each_install_is_read(string install)
    {
        Assert.False(Session.Exists());
        Assert.Equal(HeroicSessionState.Missing, Session.Read().State);

        _heroic.SignIn(Tomorrow, install);

        Assert.True(Session.Exists());
        var read = Session.Read();
        Assert.Equal(HeroicSessionState.Found, read.State);
        Assert.Equal((FakeHeroic.Account, FakeHeroic.Token), (read.Login!.AccountId, read.Login.Token));
        Assert.DoesNotContain(FakeHeroic.Token, read.ToString());
        Assert.DoesNotContain(FakeHeroic.Account, read.Login.ToString());
    }

    [Fact]
    public void A_session_that_ran_out_is_expired_and_the_newest_one_wins()
    {
        _heroic.SignIn(_clock.GetUtcNow());
        Assert.Equal(new HeroicSessionRead(HeroicSessionState.Expired), Session.Read());

        _heroic.SignIn(Tomorrow, FakeHeroic.Flatpak, "another-token");

        Assert.Equal("another-token", Session.Read().Login!.Token);
    }

    [Theory]
    [InlineData("with space", FakeHeroic.Account)]
    [InlineData("accentuated-é", FakeHeroic.Account)]
    [InlineData("line\nbreak", FakeHeroic.Account)]
    [InlineData("", FakeHeroic.Account)]
    [InlineData(FakeHeroic.Token, "aaaaaaaaaaaaaaaa")]
    [InlineData(FakeHeroic.Token, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaag")]
    [InlineData(FakeHeroic.Token, "../../aaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Values_that_cannot_be_right_are_not_a_session(string token, string account)
    {
        _heroic.SignIn(Tomorrow, token: token, account: account);

        Assert.Equal(HeroicSessionState.Missing, Session.Read().State);
    }

    [Fact]
    public void A_token_larger_than_8_kb_is_not_a_session()
    {
        _heroic.SignIn(Tomorrow, token: new string('a', 8 * 1024 + 1));

        Assert.Equal(HeroicSessionState.Missing, Session.Read().State);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"access_token":"fictional-token-0123456789" oops}""")]
    public void A_broken_file_is_no_session_and_leaves_nothing_of_it_in_the_log(string text)
    {
        _heroic.Write(FakeHeroic.Native + "legendaryConfig/legendary/user.json", text);

        Assert.Equal(HeroicSessionState.Missing, Session.Read().State);
        Assert.DoesNotContain(_log.Entries, entry => entry.Error.ToString().Contains("fictional"));
    }

    [Theory]
    [InlineData("2.22.4", true)]
    [InlineData("1.0.0", true)]
    [InlineData("3.0.0", false)]
    [InlineData("12.1.0", false)]
    [InlineData(null, false)]
    public void Only_a_heroic_known_to_be_older_than_3_has_time_that_epic_does_not_have(string? version, bool isAdded)
    {
        _heroic.Played(FakeHeroic.Native, ("Sugar", 90), ("Zero", 0));
        if (version is not null)
        {
            _heroic.Version(version);
        }

        var times = Session.Times();

        Assert.Equal(new Dictionary<string, int> { ["Sugar"] = 90 }, times.All);
        Assert.Equal(isAdded ? 1 : 0, times.NotSentToEpic.Count);
    }

    [Fact]
    public void Two_installs_do_not_add_up_and_each_has_its_own_version()
    {
        _heroic.Played(FakeHeroic.Native, ("Sugar", 90));
        _heroic.Version("3.0.0");
        _heroic.Played(FakeHeroic.Flatpak, ("Sugar", 60), ("Other", 5));
        _heroic.Version("2.22.4", FakeHeroic.Flatpak);

        var times = Session.Times();

        Assert.Equal((90, 5), (times.All["Sugar"], times.All["Other"]));
        Assert.Equal(60, times.NotSentToEpic["Sugar"]);
    }

    [Fact]
    public void Only_games_with_a_name_that_are_not_extra_content_are_listed()
    {
        _heroic.Library(("Sugar", "Rocket League", false), ("Extra", "An extra", true), ("Blank", "  ", false));

        var names = Session.EpicNames();

        Assert.Equal(new Dictionary<string, string> { ["Sugar"] = "Rocket League" }, names.Titles);
        Assert.Equal(["Extra"], names.Extras);
    }

    [Fact]
    public void Nothing_in_the_folder_of_heroic_is_changed()
    {
        _heroic.SignIn(Tomorrow);
        _heroic.Played(FakeHeroic.Native, ("Sugar", 90));
        var before = Directory.GetFiles(_heroic.Home, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, file => (File.ReadAllText(file), File.GetLastWriteTimeUtc(file)));

        _ = (Session.Read(), Session.Times(), Session.EpicNames(), Session.Exists());

        Assert.Equal(before, Directory.GetFiles(_heroic.Home, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, file => (File.ReadAllText(file), File.GetLastWriteTimeUtc(file))));
    }
}
