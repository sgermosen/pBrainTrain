using BrainTrain.App.Core.Host;

namespace BrainTrain.App.Core.Tests.Host;

public abstract class ProgressFolder : IDisposable
{
    protected static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    protected string Folder { get; } = Path.Combine(Path.GetTempPath(), $"bt-progress-{Guid.NewGuid():N}");

    protected string Fresh => Path.Combine(Folder, "progress.new.json");
    protected string Current => Path.Combine(Folder, "progress.json");
    protected string Previous => Path.Combine(Folder, "progress.old.json");

    protected static string Progress(int saves, string text = "mañana") => $$"""{"coins":{{saves}},"saves":{{saves}},"text":"{{text}}"}""";

    protected void Put(string file, string content)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(file, content);
    }

    public virtual void Dispose()
    {
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
        GC.SuppressFinalize(this);
    }
}

public class ProgressFilesTests : ProgressFolder
{
    private ProgressFiles Files => new(Folder);

    [Fact]
    public void A_new_player_has_nothing() => Assert.Null(Files.Read());

    [Fact]
    public void Gives_back_exactly_what_was_written()
    {
        var progress = Progress(1, "ñ á ¿? «» 😀 \\u00f1");
        Files.Write(progress);
        Assert.Equal(progress, Files.Read());
        Assert.False(File.Exists(Fresh));
    }

    [Fact]
    public void Keeps_the_one_before_as_a_backup()
    {
        Files.Write(Progress(1));
        Files.Write(Progress(2));
        Files.Write(Progress(3));
        Assert.Equal(Progress(3), File.ReadAllText(Current));
        Assert.Equal(Progress(2), File.ReadAllText(Previous));
    }

    /// <summary>The phone dies while the third save is being written, after any number of bytes.</summary>
    [Fact]
    public void A_save_cut_in_half_leaves_the_one_before()
    {
        Files.Write(Progress(1));
        Files.Write(Progress(2));
        var third = Progress(3);
        for (var bytes = 0; bytes < third.Length; bytes++)
        {
            Put(Fresh, third[..bytes]);
            Assert.Equal(Progress(2), Files.Read());
        }
    }

    [Fact]
    public void A_save_that_was_written_but_not_renamed_counts()
    {
        Files.Write(Progress(1));
        Files.Write(Progress(2));
        Put(Fresh, Progress(3));
        Assert.Equal(Progress(3), Files.Read());
    }

    [Fact]
    public void A_cut_between_the_two_renames_loses_nothing()
    {
        Files.Write(Progress(1));
        Put(Fresh, Progress(2));
        File.Move(Current, Previous);
        Assert.Equal(Progress(2), Files.Read());

        Files.Write(Progress(3));
        Assert.Equal(Progress(3), Files.Read());
        Assert.False(File.Exists(Fresh));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0\0\0\0\0")]                       // what some file systems leave after a power cut
    [InlineData("""{"coins":2,"saves":2,"text":"ma""")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("esto no es nada")]
    public void An_unreadable_file_gives_way_to_the_backup(string broken)
    {
        Files.Write(Progress(1));
        Files.Write(Progress(2));
        Put(Current, broken);
        Assert.Equal(Progress(1), Files.Read());
    }

    [Fact]
    public void A_broken_file_does_not_push_out_the_good_backup()
    {
        Files.Write(Progress(1));
        Files.Write(Progress(2));
        Put(Current, "{");
        Files.Write(Progress(3));
        Assert.Equal(Progress(3), File.ReadAllText(Current));
        Assert.Equal(Progress(1), File.ReadAllText(Previous));
    }

    [Fact]
    public void When_nothing_can_be_read_the_next_save_starts_again()
    {
        Put(Fresh, "{");
        Put(Current, "");
        Put(Previous, "x");
        Assert.Null(Files.Read());
        Files.Write(Progress(1));
        Assert.Equal(Progress(1), Files.Read());
    }

    [Fact]
    public void A_file_that_cannot_be_opened_gives_way_to_the_backup()
    {
        Files.Write(Progress(1));
        File.Move(Current, Previous);
        Directory.CreateDirectory(Current); // reading a folder fails on every system
        Assert.Equal(Progress(1), Files.Read());
    }

    [Theory]
    [InlineData("""{"saves":12}""", 12L)]
    [InlineData("""{"coins":3}""", -1L)]
    [InlineData("""{"saves":"12"}""", -1L)]
    [InlineData("""{"saves":1.5}""", -1L)]
    [InlineData("{}", -1L)]
    [InlineData("[]", null)]
    [InlineData("{", null)]
    public void Reads_how_many_times_the_page_saved(string progress, long? saves) => Assert.Equal(saves, ProgressFiles.SavesIn(progress));
}

public class ProgressKeeperTests : ProgressFolder
{
    private ProgressKeeper Keeper(Action<Exception>? onError = null) => new(new ProgressFiles(Folder), onError);

    [Fact]
    public async Task Gives_the_next_session_what_this_one_saved()
    {
        var keeper = Keeper();
        Assert.Null(await keeper.LoadAsync());
        keeper.Save(Progress(1));
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(1), await Keeper().LoadAsync());
    }

    [Fact]
    public async Task Two_saves_in_a_row_keep_their_order()
    {
        var keeper = Keeper();
        keeper.Save(Progress(1));
        keeper.Save(Progress(2));
        Assert.Equal(Progress(2), await keeper.LoadAsync());
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(2), File.ReadAllText(Current));
    }

    [Fact]
    public async Task Many_saves_leave_the_last_one_and_a_whole_backup()
    {
        var keeper = Keeper();
        for (var i = 1; i <= 400; i++) keeper.Save(Progress(i));
        Assert.Equal(Progress(400), await keeper.LoadAsync());
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(400), File.ReadAllText(Current));
        if (File.Exists(Previous)) Assert.NotNull(ProgressFiles.SavesIn(File.ReadAllText(Previous)));
    }

    [Fact]
    public async Task What_is_waiting_to_be_written_is_already_the_answer()
    {
        var keeper = Keeper();
        keeper.Save(Progress(7));
        Assert.Equal(Progress(7), await keeper.LoadAsync());
    }

    /// <summary>The worst that can happen: a page that began without its progress saves a brand new game over it.</summary>
    [Fact]
    public async Task A_page_that_never_saw_the_progress_cannot_erase_it()
    {
        new ProgressFiles(Folder).Write(Progress(500));
        var keeper = Keeper();
        keeper.Save(Progress(1));
        keeper.Save(Progress(2));
        Assert.Equal(Progress(500), await keeper.LoadAsync());
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(500), File.ReadAllText(Current));

        keeper.Save(Progress(501));
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(501), File.ReadAllText(Current));
        Assert.Equal(Progress(500), File.ReadAllText(Previous));
    }

    [Fact]
    public async Task A_late_message_of_a_dead_page_cannot_go_back()
    {
        var keeper = Keeper();
        keeper.Save(Progress(9));
        keeper.Save(Progress(8));
        Assert.Equal(Progress(9), await keeper.LoadAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("undefined")]
    [InlineData("[]")]
    [InlineData("""{"saves":99,"coi""")]
    public async Task What_is_not_a_progress_is_not_saved(string garbage)
    {
        var keeper = Keeper();
        keeper.Save(Progress(5));
        keeper.Save(garbage);
        Assert.Equal(Progress(5), await keeper.LoadAsync());
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(5), File.ReadAllText(Current));
    }

    [Fact]
    public async Task An_unreadable_file_answers_with_the_backup_and_lets_the_game_go_on()
    {
        new ProgressFiles(Folder).Write(Progress(4));
        new ProgressFiles(Folder).Write(Progress(5));
        Put(Current, "\0\0\0");
        var keeper = Keeper();
        Assert.Equal(Progress(4), await keeper.LoadAsync());
        keeper.Save(Progress(6));
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(6), File.ReadAllText(Current));
        Assert.Equal(Progress(4), File.ReadAllText(Previous));
    }

    [Fact]
    public async Task A_full_disk_does_not_lose_the_save()
    {
        File.WriteAllText(Folder, ""); // a file where the folder should be: every write fails until it goes away
        var errors = new List<Exception>();
        var keeper = Keeper(errors.Add);

        keeper.Save(Progress(3));
        Assert.True(keeper.Flush(Patience));
        Assert.NotEmpty(errors);
        Assert.Equal(Progress(3), await keeper.LoadAsync());

        File.Delete(Folder);
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(3), File.ReadAllText(Current));
    }

    [Fact]
    public async Task Says_that_a_progress_is_safe_only_when_it_is_on_disk()
    {
        var keeper = Keeper();
        keeper.Save(Progress(3));
        Assert.True(await keeper.IsKeptAsync());
        Assert.Equal(Progress(3), File.ReadAllText(Current));
    }

    [Fact]
    public async Task A_progress_is_not_safe_while_the_disk_is_full()
    {
        File.WriteAllText(Folder, ""); // a file where the folder should be: every write fails until it goes away
        var keeper = Keeper();
        keeper.Save(Progress(3));
        Assert.False(await keeper.IsKeptAsync());

        File.Delete(Folder);
        Assert.True(await keeper.IsKeptAsync()); // it tries again by itself
        Assert.Equal(Progress(3), File.ReadAllText(Current));
    }

    [Fact]
    public async Task A_progress_that_was_turned_down_is_not_safe()
    {
        new ProgressFiles(Folder).Write(Progress(500));
        var keeper = Keeper();
        keeper.Save(Progress(1)); // a page that began without its progress
        Assert.False(await keeper.IsKeptAsync());
        keeper.Save("garbage");
        Assert.False(await keeper.IsKeptAsync());
        keeper.Save(Progress(501));
        Assert.True(await keeper.IsKeptAsync());
    }

    [Fact]
    public async Task A_huge_progress_is_kept_whole()
    {
        var huge = Progress(1, new string('ñ', 3_000_000));
        var keeper = Keeper();
        keeper.Save(huge);
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(huge, await Keeper().LoadAsync());
    }

    [Fact]
    public async Task Saves_from_several_threads_never_break_a_file()
    {
        var keeper = Keeper();
        await Parallel.ForAsync(1, 300, (i, _) => { keeper.Save(Progress(i)); return ValueTask.CompletedTask; });
        Assert.Equal(Progress(299), await keeper.LoadAsync());
        Assert.True(keeper.Flush(Patience));
        Assert.Equal(Progress(299), File.ReadAllText(Current));
    }
}
