using BrainTrain.App.Core;
using BrainTrain.App.Core.Host;
using BrainTrain.App.Core.ViewModels;
using BrainTrain.App.Services;

namespace BrainTrain.App.Pages;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _vm;

    public HomePage(HomeViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync();
        if (_vm.Profile is not null)
            AvatarButton.Text = Avatars.Emoji(_vm.Profile.AvatarCode);
        UpdateBanner();
    }

    /// <summary>iOS has no back button, and there the swipe from the edge is easy to miss.</summary>
    private async void BackToGame(object? sender, EventArgs e) => await Shell.Current.GoToAsync(ClassicRoutes.Game);

    /// <summary>
    /// El banner existe solo mientras el usuario ve anuncios: si se hace Premium se retira
    /// (y deja de pedir anuncios); sin AdMob compilado nunca se crea.
    /// </summary>
    private void UpdateBanner()
    {
        if (_vm.ShowBanner)
            BannerSlot.Content ??= AdBanner.Create();
        else
            BannerSlot.Content = null;
    }
}
