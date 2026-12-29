using QestionaryApp.Interface;
using QestionaryApp.Models;
using QestionaryApp.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Xamarin.Forms;
using Xamarin.Forms.Xaml;

namespace QestionaryApp.Views
{
    [XamlCompilation(XamlCompilationOptions.Compile)]
    public partial class MainPage : ContentPage
    {
        MainViewModel _mainViewModel;
        public MainPage()
        {
            InitializeComponent();
            BindingContext = _mainViewModel = new MainViewModel(Navigation);
        }
        protected async override void OnAppearing()
        {
            base.OnAppearing();
            await _mainViewModel.Initialize();
        }

        protected override bool OnBackButtonPressed()
        {
            Device.BeginInvokeOnMainThread(async () =>
            {
                var result = await DisplayAlert("Alert!", "Do you really want to exit?", "Yes", "No");
                if (result)
                {
                    DependencyService.Get<IAudio>().StopWavFile();
                    DependencyService.Get<IAppClosed>().CloseApp();
                }
            });
            return true;
        }
    }
}