using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Core.Tests.Host;

public class WebEngineTests
{
    private const string Android13 = "Mozilla/5.0 (Linux; Android 13; sdk_gphone_x86_64 Build/TE1A.220922.034; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/103.0.5060.71 Mobile Safari/537.36";

    [Theory]
    [InlineData(Android13, 103)]
    [InlineData("Mozilla/5.0 (Linux; Android 7.0) Version/4.0 Chrome/51.0.2704.91 Mobile Safari/537.36", 51)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 26_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148", null)]
    [InlineData("HeadlessChrome/99.0", null)]
    [InlineData("Chrome/99999999999999999999.0", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Reads_the_version(string? userAgent, int? version) => Assert.Equal(version, WebEngine.VersionOf(userAgent));

    [Fact]
    public void Only_turns_down_the_ones_that_are_surely_too_old()
    {
        Assert.False(WebEngine.CanPlay($"Chrome/{WebEngine.Oldest - 1}.0.0.0"));
        Assert.True(WebEngine.CanPlay($"Chrome/{WebEngine.Oldest}.0.0.0"));
        Assert.True(WebEngine.CanPlay("something else"));
    }
}

public class PageOriginTests
{
    [Theory]
    [InlineData("https://0.0.0.1/")]
    [InlineData("https://0.0.0.1/js/main.js?x=1#esta-0abc")]
    [InlineData("app://0.0.0.1/index.html")]
    public void The_files_of_the_app_are_ours(string address)
    {
        Assert.True(PageOrigin.Allows(address));
        Assert.True(PageOrigin.CanGoTo(address));
    }

    [Theory]
    [InlineData("data:image/svg+xml,%3Csvg%3E")]
    [InlineData("blob:https://0.0.0.1/6f9f")]
    public void The_page_may_draw_but_not_go_to_what_it_makes(string address)
    {
        Assert.True(PageOrigin.Allows(address));
        Assert.False(PageOrigin.CanGoTo(address));
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("http://0.0.0.1/")]
    [InlineData("https://0.0.0.1:8443/")]
    [InlineData("https://0.0.0.1.example.com/")]
    [InlineData("https://0.0.0.1@example.com/")]
    [InlineData("https://user@0.0.0.1/")]
    [InlineData("file:///data/data/com.sgrysoft.braintrain/files/progress/progress.json")]
    [InlineData("content://com.sgrysoft.braintrain/x")]
    [InlineData("intent://duel/#Intent;scheme=braintrain;end")]
    [InlineData("market://details?id=x")]
    [InlineData("javascript:alert(1)")]
    [InlineData("about:blank")]
    [InlineData("js/main.js")]
    [InlineData("")]
    [InlineData(null)]
    public void Nothing_else_is(string? address)
    {
        Assert.False(PageOrigin.Allows(address));
        Assert.False(PageOrigin.CanGoTo(address));
    }
}

public class RestartGuardTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Gives_up_after_a_few_in_a_row_until_the_player_asks()
    {
        var guard = new RestartGuard(new Clock());
        for (var i = 0; i < RestartGuard.Most; i++) Assert.True(guard.MayRestart());
        Assert.False(guard.MayRestart());
        guard.Reset();
        Assert.True(guard.MayRestart());
    }

    [Fact]
    public void Now_and_then_is_normal()
    {
        var clock = new Clock();
        var guard = new RestartGuard(clock);
        for (var i = 0; i < 20; i++)
        {
            Assert.True(guard.MayRestart());
            clock.Now += RestartGuard.Within / 2;
        }
    }
}

public class ClassicRoutesTests
{
    [Theory]
    [InlineData("//home", ClassicRoutes.Home)]
    [InlineData("//onboarding", ClassicRoutes.Welcome)]
    [InlineData("//home/duels", "//game/home/duels")]
    [InlineData("//game", "//game")]
    [InlineData("//game/home", "//game/home")]
    [InlineData("quiz", "quiz")]
    [InlineData("auth?mode=upgrade", "auth?mode=upgrade")]
    [InlineData("..", "..")]
    public void The_old_roots_go_over_the_game(string asked, string route) => Assert.Equal(route, ClassicRoutes.OverTheGame(asked));
}
