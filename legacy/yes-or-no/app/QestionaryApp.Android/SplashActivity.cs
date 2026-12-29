using Android.App;
using Android.OS;

namespace QestionaryApp.Droid
{
    [Activity(Label = "Questionary", Icon = "@mipmap/icon", Theme = "@style/Theme.Splash", MainLauncher = true, NoHistory = true)]
    public class SplashActivity : Activity
    {
        protected override void OnCreate(Bundle bundle)
        {
            base.OnCreate(bundle);
            System.Threading.Thread.Sleep(100); //Let's wait awhile...
            this.StartActivity(typeof(MainActivity));
        }
    }
}