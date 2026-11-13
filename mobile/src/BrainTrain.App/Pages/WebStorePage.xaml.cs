using BrainTrain.App.Core.ViewModels;

namespace BrainTrain.App.Pages;

public partial class WebStorePage : ContentPage
{
    private readonly WebStoreViewModel _vm;

    public WebStorePage(WebStoreViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    /// <summary>Cada vez que se abre (o se vuelve del navegador) pide un código nuevo si el anterior venció.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync();
    }
}
