using QestionaryApp.DataBase;
using QestionaryApp.Views;
using System;
using Xamarin.Forms;
using Xamarin.Forms.Xaml;

[assembly: XamlCompilation(XamlCompilationOptions.Compile)]
namespace QestionaryApp
{
    public partial class App : Application
    {
        public static DatabaseContext DatabaseContext;

        public App()
        {
            InitializeComponent();

            DatabaseContext = new DatabaseContext();

            MainPage = new NavigationPage(new MainPage());
        }

        protected override void OnStart()
        {
            // Handle when your app starts
        }

        protected override void OnSleep()
        {
            // Handle when your app sleeps
        }

        protected override void OnResume()
        {
            // Handle when your app resumes
        }
    }
}
