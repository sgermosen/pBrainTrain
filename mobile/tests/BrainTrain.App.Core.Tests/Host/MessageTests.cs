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
        Assert.Equal(new PageMessage.Open("classic"), PageMessage.Parse("""{"t":"open","what":"classic"}"""));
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
        var message = JsonDocument.Parse(HostMessage.Host(progress, new Edges(31.27272, 24), "android", "1.0.0")).RootElement;

        Assert.Equal("host", message.GetProperty("t").GetString());
        Assert.Equal(progress, message.GetProperty("save").GetString());
        Assert.Equal(31.27, message.GetProperty("top").GetDouble());
        Assert.Equal(24, message.GetProperty("bottom").GetDouble());
        Assert.Equal("android", message.GetProperty("platform").GetString());
        Assert.Equal("1.0.0", message.GetProperty("version").GetString());
    }

    [Fact]
    public void Host_says_when_there_is_no_progress() =>
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(HostMessage.Host(null, default, "ios", "1")).RootElement.GetProperty("save").ValueKind);

    [Fact]
    public void Numbers_do_not_follow_the_language_of_the_phone()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("es-ES");
        try { Assert.Contains("\"top\":31.5", HostMessage.Host(null, new Edges(31.5, 0), "android", "1")); }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }

    [Fact]
    public void The_small_ones_are_what_the_page_expects()
    {
        Assert.Equal("""{"t":"back"}""", HostMessage.Back);
        Assert.Equal("""{"t":"sleep","on":true}""", HostMessage.Sleep(true));
        Assert.Equal("""{"t":"sleep","on":false}""", HostMessage.Sleep(false));
        Assert.Equal("""{"t":"link","hash":"#esta=0abc"}""", HostMessage.Link("#esta=0abc"));
        Assert.Equal("""{"t":"link","hash":"#\"}//"}""", HostMessage.Link("#\"}//"));
    }
}
