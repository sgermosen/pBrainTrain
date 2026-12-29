using Android.OS;
using QestionaryApp.Droid.Dependency_Injections;
using QestionaryApp.Interface;

[assembly: Xamarin.Forms.Dependency(typeof(AndroidMethods))]
namespace QestionaryApp.Droid.Dependency_Injections
{
    public class AndroidMethods : IAppClosed
    {
        public void CloseApp()
        {
            Process.KillProcess(Process.MyPid());
        }
    }
}