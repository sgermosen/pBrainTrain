using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;
using BrainTrain.App.Host;

namespace BrainTrain.App;

public partial class App : Application
{
    private readonly ApiClient _api;
    private readonly PurchaseRedeemer _purchases;
    private readonly DuelInviteInbox _invites;
    private readonly ProgressKeeper _progress;
    private readonly IServiceProvider _services;

    public App(ApiClient api, PurchaseRedeemer purchases, DuelInviteInbox invites, ProgressKeeper progress, IServiceProvider services)
    {
        InitializeComponent();
        _api = api;
        _purchases = purchases;
        _invites = invites;
        _progress = progress;
        _services = services;
        // The stored session is no longer good (a revoked refresh token): the old pages go back to their entrance.
        _api.SessionExpired += (_, _) =>
            MainThread.BeginInvokeOnMainThread(() => (Shell.Current as AppShell)?.OnSessionExpired());
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var game = _services.GetRequiredService<GamePage>();
        var window = new Window(new AppShell(game, _api, _purchases, _invites));
        window.Activated += (_, _) => game.Pause(false);
        window.Deactivated += (_, _) => game.Pause(true);
        // From here on the system may end the process without a word. The page sent its last save when it was paused.
        window.Stopped += (_, _) => _progress.Flush(TimeSpan.FromSeconds(1));
        window.Destroying += (_, _) => game.Close();
        return window;
    }
}
