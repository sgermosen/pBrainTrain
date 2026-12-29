using Acr.UserDialogs;
using QestionaryApp.Interface;
using QestionaryApp.Models;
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
	public partial class MorePointsPage : ContentPage
	{
        IAdInterstitial adInterstitial;

        public MorePointsPage ()
		{
			InitializeComponent ();
            adInterstitial = DependencyService.Get<IAdInterstitial>();
        }

        private async void Button_Clicked(object sender, EventArgs e)
        {
            try
            {
                var lastVideoAdTime = App.DatabaseContext.VideoTimerDb.ToList().FirstOrDefault();
                if (lastVideoAdTime == null)
                {
                    adInterstitial.ShowAd();
                    App.DatabaseContext.VideoTimerDb.Add(new VideoTimerDb { LastVideoAdTime = DateTime.Now });
                    await App.DatabaseContext.SaveChangesAsync();
                }
                else
                {
                    var diffHour = (DateTime.Now - lastVideoAdTime.LastVideoAdTime).Hours;
                    if (diffHour >= 1)
                    {
                        adInterstitial.ShowAd();
                        var points = App.DatabaseContext.PointsDb.ToList().FirstOrDefault();
                        App.DatabaseContext.PointsDb.Remove(points);
                        var p = points.CurrentPoints + 10;
                        App.DatabaseContext.PointsDb.Add(new PointsDb { CurrentPoints = p });
                        App.DatabaseContext.VideoTimerDb.Remove(lastVideoAdTime);
                        App.DatabaseContext.VideoTimerDb.Add(new VideoTimerDb { LastVideoAdTime = DateTime.Now });
                        await App.DatabaseContext.SaveChangesAsync();
                        await Navigation.PushAsync(new MainPage());
                    }
                    else
                        await UserDialogs.Instance.AlertAsync("Please wait some time.", "", "Okay");
                }
            }
            catch (Exception ex)
            {
            }
        }
    }
}