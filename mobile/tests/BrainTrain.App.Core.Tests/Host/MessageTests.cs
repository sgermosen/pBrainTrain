using System.Text.Json;
using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Core.Tests.Host;

public class PageMessageTests
{
    [Fact]
    public void Reads_every_message_of_the_contract()
    {
        Assert.IsType<PageMessage.Hello>(PageMessage.Parse("""{"t":"hello"}"""));
        Assert.IsType<PageMessage.Drawn>(PageMessage.Parse("""{"t":"drawn"}"""));
        Assert.IsType<PageMessage.Exit>(PageMessage.Parse("""{"t":"exit"}"""));
        Assert.Equal(new PageMessage.Save("{}"), PageMessage.Parse("""{"t":"save","data":"{}"}"""));
        Assert.Equal(new PageMessage.Share("¡Mira!\nMañana"), PageMessage.Parse("""{"t":"share","text":"¡Mira!\nMañana"}"""));
        Assert.Equal(new PageMessage.Open("a_newer_place"), PageMessage.Parse("""{"t":"open","what":"a_newer_place"}"""));
        Assert.Equal(new PageMessage.Open("privacy"), PageMessage.Parse("""{"t":"open","what":"privacy"}"""));
        Assert.Equal(new PageMessage.Keep("""{"saves":3}"""), PageMessage.Parse("""{"t":"keep","data":"{\"saves\":3}"}"""));
        Assert.IsType<PageMessage.Pick>(PageMessage.Parse("""{"t":"pick"}"""));
    }

    [Fact]
    public void Reads_what_is_about_money()
    {
        var stock = Assert.IsType<PageMessage.Stock>(PageMessage.Parse("""{"t":"stock","once":["golden_ticket"],"many":["coins_300","coins_1000"]}"""));
        Assert.Equal(["golden_ticket"], stock.Once);
        Assert.Equal(["coins_300", "coins_1000"], stock.Many);
        Assert.Equal(new PageMessage.Age(AdAudience.Teen), PageMessage.Parse("""{"t":"age","band":"teen"}"""));
        Assert.Equal(new PageMessage.Age(AdAudience.Adult), PageMessage.Parse("""{"t":"age","band":"adult"}"""));
        Assert.IsType<PageMessage.Video>(PageMessage.Parse("""{"t":"video"}"""));
        Assert.IsType<PageMessage.Drop>(PageMessage.Parse("""{"t":"drop"}"""));
        Assert.Equal(new PageMessage.Buy("coins_300"), PageMessage.Parse("""{"t":"buy","product":"coins_300"}"""));
        Assert.IsType<PageMessage.Restore>(PageMessage.Parse("""{"t":"restore"}"""));
        Assert.Equal(new PageMessage.Granted("GPA.3312-0000-1111-22222"), PageMessage.Parse("""{"t":"granted","receipt":"GPA.3312-0000-1111-22222"}"""));
    }

    [Theory]
    [InlineData("""{"t":"stock"}""")]
    [InlineData("""{"t":"stock","once":["golden_ticket"]}""")]
    [InlineData("""{"t":"stock","once":"golden_ticket","many":[]}""")]
    [InlineData("""{"t":"stock","once":[],"many":[300]}""")]
    [InlineData("""{"t":"stock","once":[],"many":["coins_300",null]}""")]
    [InlineData("""{"t":"stock","once":[],"many":["coins_300",""]}""")]
    [InlineData("""{"t":"stock","once":[],"many":["coins 300"]}""")]
    [InlineData("""{"t":"stock","once":[],"many":["coins_300\n"]}""")]
    [InlineData("""{"t":"stock","once":[],"many":["\ud83d"]}""")]
    [InlineData("""{"t":"age"}""")]
    [InlineData("""{"t":"age","band":"child"}""")]            // it must never come, and nothing may start with it
    [InlineData("""{"t":"age","band":"unknown"}""")]
    [InlineData("""{"t":"age","band":17}""")]
    [InlineData("""{"t":"buy"}""")]
    [InlineData("""{"t":"buy","product":""}""")]
    [InlineData("""{"t":"buy","product":["coins_300"]}""")]
    [InlineData("""{"t":"buy","product":"moneda_ñ"}""")]
    [InlineData("""{"t":"granted"}""")]
    [InlineData("""{"t":"granted","receipt":""}""")]
    [InlineData("""{"t":"granted","receipt":7}""")]
    public void Ignores_what_is_about_money_and_is_not_right(string json) => Assert.Null(PageMessage.Parse(json));

    [Fact]
    public void Products_and_receipts_have_a_limit()
    {
        static PageMessage? Buy(int length) => PageMessage.Parse($$"""{"t":"buy","product":"{{new string('a', length)}}"}""");
        Assert.NotNull(Buy(PageMessage.LongestProduct));
        Assert.Null(Buy(PageMessage.LongestProduct + 1));

        static PageMessage? Granted(int length) => PageMessage.Parse($$"""{"t":"granted","receipt":"{{new string('a', length)}}"}""");
        Assert.NotNull(Granted(PageMessage.LongestReceipt));
        Assert.Null(Granted(PageMessage.LongestReceipt + 1));

        static PageMessage? Stock(int once, int many) => PageMessage.Parse(
            JsonSerializer.Serialize(new { t = "stock", once = Enumerable.Repeat("a", once), many = Enumerable.Repeat("b", many) }));
        Assert.NotNull(Stock(1, PageMessage.MostProducts - 1));
        Assert.Null(Stock(1, PageMessage.MostProducts));
        Assert.Null(Stock(PageMessage.MostProducts + 1, 0));
    }

    [Theory]
    [InlineData("light", Buzz.Light)]
    [InlineData("success", Buzz.Success)]
    [InlineData("error", Buzz.Error)]
    public void Reads_every_kind_of_vibration(string kind, Buzz expected) =>
        Assert.Equal(new PageMessage.Haptic(expected), PageMessage.Parse($$"""{"t":"haptic","kind":"{{kind}}"}"""));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("\"hello\"")]
    [InlineData("{")]
    [InlineData("""{"t":"save","data":"{}" """)]              // cut in half
    [InlineData("""{"t":"hello"}{"t":"exit"}""")]             // two at once
    [InlineData("""{"data":"{}"}""")]
    [InlineData("""{"t":null}""")]
    [InlineData("""{"t":7}""")]
    [InlineData("""{"t":"HELLO"}""")]
    [InlineData("""{"t":"dance"}""")]                         // a newer page
    [InlineData("""{"t":"save"}""")]
    [InlineData("""{"t":"save","data":""}""")]
    [InlineData("""{"t":"save","data":{"coins":1}}""")]       // the progress travels as text
    [InlineData("""{"t":"haptic"}""")]
    [InlineData("""{"t":"haptic","kind":"earthquake"}""")]
    [InlineData("""{"t":"share","text":["a"]}""")]
    [InlineData("""{"t":"open","what":""}""")]
    [InlineData("""{"t":"keep"}""")]
    [InlineData("""{"t":"keep","data":""}""")]
    [InlineData("""{"t":"keep","data":{"saves":3}}""")]
    [InlineData("""{"t":"share","text":"\ud83d"}""")]         // half an emoji
    public void Ignores_what_it_does_not_understand(string? json) => Assert.Null(PageMessage.Parse(json));

    [Fact]
    public void Ignores_text_that_is_not_text() =>
        Assert.Null(PageMessage.Parse("{\"t\":\"share\",\"text\":\"" + (char)0xD83D + "\"}"));

    [Fact]
    public void Ignores_what_is_nested_too_deep() =>
        Assert.Null(PageMessage.Parse(new string('[', 100_000) + new string(']', 100_000)));

    [Fact]
    public void Takes_a_huge_progress()
    {
        var data = $$"""{"saves":1,"facts":"{{new string('ñ', 3_000_000)}}"}""";
        var message = JsonSerializer.Serialize(new Dictionary<string, string> { ["t"] = "save", ["data"] = data });
        Assert.Equal(data, Assert.IsType<PageMessage.Save>(PageMessage.Parse(message)).Data);
    }

    [Fact]
    public void Does_not_share_what_would_break_the_share_sheet()
    {
        static string Message(int length) => $$"""{"t":"share","text":"{{new string('a', length)}}"}""";
        Assert.NotNull(PageMessage.Parse(Message(PageMessage.LongestShare)));
        Assert.Null(PageMessage.Parse(Message(PageMessage.LongestShare + 1)));
    }
}

public class HostMessageTests
{
    [Fact]
    public void Host_carries_the_progress_untouched()
    {
        const string progress = """{"saves":3,"teaser":"¿Cuál es el río más largo de «Ñandubay»?","note":"a\\b \"c\"\n😀"}""";
        var message = JsonDocument.Parse(HostMessage.Host(progress, new Edges(31.27272, 24), "android", "1.0.0", default, false, false, false)).RootElement;

        Assert.Equal("host", message.GetProperty("t").GetString());
        Assert.Equal(progress, message.GetProperty("save").GetString());
        Assert.Equal(31.27, message.GetProperty("top").GetDouble());
        Assert.Equal(24, message.GetProperty("bottom").GetDouble());
        Assert.Equal("android", message.GetProperty("platform").GetString());
        Assert.Equal("1.0.0", message.GetProperty("version").GetString());
    }

    [Fact]
    public void Host_says_when_there_is_no_progress() =>
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(HostMessage.Host(null, default, "ios", "1", default, false, false, false)).RootElement.GetProperty("save").ValueKind);

    [Fact]
    public void Host_says_what_the_app_lives_on_and_which_pages_it_can_open()
    {
        Assert.EndsWith("""
            "ads":false,"shop":false,"policy":false,"contribute":false,"source":false}
            """, HostMessage.Host(null, default, "ios", "1", default, false, false, false));
        Assert.EndsWith("""
            "ads":true,"shop":false,"policy":false,"contribute":true,"source":false}
            """, HostMessage.Host(null, default, "ios", "1", new Funding(Ads: true, Shop: false), false, true, false));
        Assert.EndsWith("""
            "ads":false,"shop":true,"policy":true,"contribute":false,"source":true}
            """, HostMessage.Host(null, default, "ios", "1", new Funding(Ads: false, Shop: true), true, false, true));
    }

    [Fact]
    public void Numbers_do_not_follow_the_language_of_the_phone()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("es-ES");
        try { Assert.Contains("\"top\":31.5", HostMessage.Host(null, new Edges(31.5, 0), "android", "1", default, false, false, false)); }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }

    [Fact]
    public void The_small_ones_are_what_the_page_expects()
    {
        Assert.Equal("""{"t":"back"}""", HostMessage.Back);
        Assert.Equal("""{"t":"sleep","on":true}""", HostMessage.Sleep(true));
        Assert.Equal("""{"t":"sleep","on":false}""", HostMessage.Sleep(false));
    }

    [Fact]
    public void What_is_about_money_is_what_the_page_expects()
    {
        Assert.Equal("""{"t":"booth","videos":true,"products":[{"id":"coins_300","price":"US$0.99"},{"id":"golden_ticket","price":"RD$ 180.00"}]}""",
            HostMessage.Booth(true, [("coins_300", "US$0.99"), ("golden_ticket", "RD$ 180.00")]));
        Assert.Equal("""{"t":"booth","videos":false,"products":[]}""", HostMessage.Booth(false, []));
        Assert.Equal("""{"t":"video","seen":true,"why":"seen"}""", HostMessage.Video("seen"));
        Assert.Equal("""{"t":"video","seen":false,"why":"closed"}""", HostMessage.Video("closed"));
        Assert.Equal("""{"t":"video","seen":false,"why":"none"}""", HostMessage.Video("none"));
        Assert.Equal("""{"t":"bought","product":"coins_300","receipt":"r\"1"}""", HostMessage.Bought("coins_300", "r\"1"));
        Assert.Equal("""{"t":"sold","product":"coins_300","why":"pending"}""", HostMessage.Sold("coins_300", "pending"));
        Assert.Equal("""{"t":"restored","found":2}""", HostMessage.Restored(2));
        Assert.Equal("""{"t":"restored","found":null}""", HostMessage.Restored(null));
    }
}
