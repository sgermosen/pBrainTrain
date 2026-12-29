using QestionaryApp.Interface;
using QestionaryApp.Models;
using QestionaryApp.ViewModels;
using System.Threading.Tasks;
using Xamarin.Forms;
using Xamarin.Forms.Xaml;

namespace QestionaryApp.Views
{
    [XamlCompilation(XamlCompilationOptions.Compile)]
    public partial class QuestionPage : ContentPage
    {
        QuestionViewModel questionViewModel;
        public QuestionPage(MainModel mainModel)
        {
            InitializeComponent();

            BindingContext = questionViewModel = new QuestionViewModel(Navigation);
            questionViewModel.Initialize(mainModel);
        }

        protected override bool OnBackButtonPressed()
        {
            Device.BeginInvokeOnMainThread(async () =>
            {
                var result = await DisplayAlert("Alert!", "Do you really want to quit test?", "Yes", "No");
                if (result)
                {
                    DependencyService.Get<IAudio>().StopWavFile();
                    await Navigation.PushAsync(new MainPage());
                }
            });
            return true;
        }
    }
}