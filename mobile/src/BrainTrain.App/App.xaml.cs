using BrainTrain.App.Core;

namespace BrainTrain.App;

public partial class App : Application
{
    private readonly ApiClient _api;
    private readonly PurchaseRedeemer _purchases;

    public App(ApiClient api, PurchaseRedeemer purchases)
    {
        InitializeComponent();
        _api = api;
        _purchases = purchases;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new AppShell(_api, _purchases));
    }
}
