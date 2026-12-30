namespace BrainTrain.App.Core.Host;

/// <summary>How the saving of a copy ended.</summary>
public enum CopyEnd { Done, Cancelled, Failed }

/// <summary>The phone, as the game needs it. Everything here is called on the UI thread.</summary>
public interface IGameShell
{
    Edges Edges { get; }

    /// <summary>The app was built with the address of its privacy policy (PrivacyUrl).</summary>
    bool HasPolicy { get; }

    /// <summary>The app was built with the page that says how to help the game (ContributeUrl).</summary>
    bool CanContribute { get; }

    /// <summary>The app was built with the address of its source code (SourceUrl).</summary>
    bool HasSource { get; }

    /// <summary>Hands a message to the page.</summary>
    void Post(string message);

    /// <summary>The page has a screen that can be seen. It comes again when the page has to load again.</summary>
    void Shown();

    void Vibrate(Buzz kind);
    void Share(string text);

    /// <summary>The privacy policy, in the browser of the phone.</summary>
    void OpenPolicy();

    /// <summary>The page that says how to help the game, in the browser of the phone.</summary>
    void OpenContribute();

    /// <summary>The source code of the game, in the browser of the phone.</summary>
    void OpenSource();

    /// <summary>Writes a copy of the progress wherever the player says. It never throws.</summary>
    Task<CopyEnd> KeepCopyAsync(string progress);

    /// <summary>Reads the file that the player chooses. It never throws.</summary>
    /// <returns>null if they choose none, empty if it cannot be read.</returns>
    Task<string?> PickCopyAsync();

    /// <summary>Leaves the game without closing it.</summary>
    void Leave();
}

/// <summary>
/// The conversation between the app and one page of the game. A page that has to be built again gets a new bridge, and
/// whatever the old one still had to say is lost with it.
/// </summary>
/// <param name="onUi">Runs an action on the UI thread, later. Page messages come on a thread of the web view that must not wait.</param>
/// <param name="booth">The money of the game. Without it whatever the page says about money is ignored.</param>
public sealed class GameBridge(
    IGameShell shell, ProgressKeeper progress, Action<Action> onUi, string platform, string version, GameBooth? booth = null)
{
    // The UI thread owns all of this.
    private bool _listening;
    private bool _drawn;
    private bool _asleep;
    private Edges _told;
    private Action<PageMessage>? _tellBooth;

    /// <summary>A message from the page, on any thread. Returns at once and never throws: on Android either would take the app down.</summary>
    public void Receive(string? json)
    {
        switch (PageMessage.Parse(json))
        {
            case PageMessage.Save save:
                progress.Save(save.Data);
                if (booth is not null)
                    onUi(() => Do(save));
                break;
            case PageMessage.Hello:
                if (booth is not null)
                    onUi(() => _tellBooth = booth.Enter(message => onUi(() => shell.Post(message))));
                progress.LoadAsync().ContinueWith(save => onUi(() => Greet(save.Result)), TaskScheduler.Default);
                break;
            case { } message:
                onUi(() => Do(message));
                break;
        }
    }

    /// <summary>The back button: the page decides what it closes, unless there is no screen yet.</summary>
    public void Back()
    {
        if (_drawn)
            shell.Post(HostMessage.Back);
        else
            shell.Leave();
    }

    /// <summary>The app went to the background, or came back.</summary>
    public void Pause(bool on)
    {
        if (_asleep == on)
            return;
        _asleep = on;
        if (_listening)
            shell.Post(HostMessage.Sleep(on));
    }

    /// <summary>The clock or the navigation bar may cover something else now: a rotation, another way of navigating.</summary>
    public void EdgesChanged()
    {
        if (_listening && shell.Edges != _told)
            TellHost(null);
    }

    private void Greet(string? save)
    {
        _listening = true;
        _drawn = false; // the page may have loaded itself again
        TellHost(save);
        if (_asleep)
            shell.Post(HostMessage.Sleep(true));
    }

    private void TellHost(string? save)
    {
        _told = shell.Edges;
        shell.Post(HostMessage.Host(save, _told, platform, version, booth?.Funding ?? default, shell.HasPolicy, shell.CanContribute, shell.HasSource));
    }

    /// <summary>The player takes their time in another screen: the answer goes to the page whenever it comes.</summary>
    private async void Tell<T>(Task<T> answer, Func<T, string> say)
    {
        var said = say(await answer.ConfigureAwait(false));
        onUi(() => shell.Post(said));
    }

    private void Do(PageMessage message)
    {
        switch (message)
        {
            case PageMessage.Drawn:
                _drawn = true;
                shell.Shown();
                break;
            case PageMessage.Haptic haptic:
                shell.Vibrate(haptic.Kind);
                break;
            case PageMessage.Share share:
                shell.Share(share.Text);
                break;
            case PageMessage.Open { What: "privacy" }:
                shell.OpenPolicy();
                break;
            case PageMessage.Open { What: "contribute" }:
                shell.OpenContribute();
                break;
            case PageMessage.Open { What: "source" }:
                shell.OpenSource();
                break;
            case PageMessage.Keep copy:
                Tell(shell.KeepCopyAsync(copy.Data), HostMessage.Kept);
                break;
            case PageMessage.Pick:
                Tell(shell.PickCopyAsync(), HostMessage.Picked);
                break;
            case PageMessage.Exit:
                shell.Leave();
                break;
            case PageMessage.Money or PageMessage.Save:
                _tellBooth?.Invoke(message);
                break;
        }
    }
}
