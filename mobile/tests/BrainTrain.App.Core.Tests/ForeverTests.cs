using System.Reflection;
using System.Text;
using System.Xml.Linq;
using BrainTrain.App.Core.Host;
using BrainTrain.App.Core.Tests.Host;
using Microsoft.Maui.Handlers;

namespace BrainTrain.App.Core.Tests;

/// <summary>
/// What can never change once somebody has the app: an update has to find what the version before it left. It is all
/// written out here, and not taken from the code, so that whoever changes it there hears of it. The id of the app and the
/// name of its activity are checked where they are put together (BtCheckManifest, in BrainTrain.App.csproj).
/// </summary>
public class ForeverTests : ProgressFolder
{
    /// <summary>What the page of version 1.0.0 hands over, cut short.</summary>
    private const string Version1 = """{"coins":120,"paint":"uva","levels":{"1":{"stars":3}},"days":["2026-12-28"],"wanted":{"text":"¿Cuál es el río más largo de «América»?"},"saves":41}""";

    /// <summary>The private folder of the app is <see cref="ProgressFolder.Folder"/> here.</summary>
    private readonly ProgressFiles _files;
    private readonly string _progress;

    public ForeverTests()
    {
        _files = new ProgressFiles(Path.Combine(Folder, ProgressFiles.Folder));
        _progress = Path.Combine(Folder, "progress");
    }

    [Theory]
    [InlineData("progress.json")]
    [InlineData("progress.old.json")]
    [InlineData("progress.new.json")]
    public void An_update_finds_the_progress_that_version_1_left(string file)
    {
        Directory.CreateDirectory(_progress);
        File.WriteAllBytes(Path.Combine(_progress, file), Encoding.UTF8.GetBytes(Version1));
        Assert.Equal(Version1, _files.Read());
        Assert.Equal(41, ProgressFiles.SavesIn(Version1));
    }

    [Fact]
    public void And_the_next_one_will_find_what_this_one_leaves()
    {
        _files.Write(Version1);
        _files.Write(Version1);
        Assert.Equal(["progress.json", "progress.old.json"], Directory.GetFiles(_progress).Select(Path.GetFileName).Order());
        Assert.Equal(Encoding.UTF8.GetBytes(Version1), File.ReadAllBytes(Path.Combine(_progress, "progress.json")));
    }

    [Fact]
    public void A_new_phone_gets_back_the_progress_and_nothing_else()
    {
        XNamespace android = "http://schemas.android.com/apk/res/android";
        var app = Android("AndroidManifest.xml").Element("application")!;
        Assert.Equal("true", app.Attribute(android + "allowBackup")!.Value);
        Assert.Equal("@xml/backup_rules", app.Attribute(android + "fullBackupContent")!.Value);
        Assert.Equal("@xml/data_extraction_rules", app.Attribute(android + "dataExtractionRules")!.Value);

        Assert.Equal(["full-backup-content: include file progress/"], Rules("backup_rules.xml"));
        Assert.Equal(["cloud-backup: include file progress/", "device-transfer: include file progress/"], Rules("data_extraction_rules.xml"));

        static XElement Android(string file) => XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Android", file)).Root!;
        static IEnumerable<string> Rules(string file) => Android(file).Descendants().Where(rule => !rule.HasElements)
            .Select(rule => $"{rule.Parent!.Name}: {rule.Name} {rule.Attribute("domain")?.Value} {rule.Attribute("path")?.Value}");
    }

    /// <summary>MAUI chooses the address, so a new version of MAUI could move the page: PageOrigin tells what would be lost.</summary>
    [Fact]
    public void The_page_of_the_game_stays_at_its_address()
    {
        var address = typeof(HybridWebViewHandler).GetField("AppOrigin", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        Assert.Equal("https://0.0.0.1/", address);
        Assert.True(PageOrigin.CanGoTo("https://0.0.0.1/"));
    }
}
