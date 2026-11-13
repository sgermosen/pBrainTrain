using BrainTrain.App.Core;

namespace BrainTrain.App;

public partial class App : Application
{
    private readonly ApiClient _api;
    private readonly PurchaseRedeemer _purchases;
    private readonly DuelInviteInbox _invites;

    public App(ApiClient api, PurchaseRedeemer purchases, DuelInviteInbox invites)
    {
        InitializeComponent();
        _api = api;
        _purchases = purchases;
        _invites = invites;
        // La sesión guardada ya no sirve (refresh revocado): el Shell vuelve a la entrada con un aviso.
        _api.SessionExpired += (_, _) =>
            MainThread.BeginInvokeOnMainThread(() => (Shell.Current as AppShell)?.OnSessionExpired());
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new AppShell(_api, _purchases, _invites));
    }
}
