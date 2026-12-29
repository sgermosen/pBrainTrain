using Android.Media;
using QestionaryApp.Droid.Dependency_Injections;
using QestionaryApp.Interface;
using System;
using Xamarin.Forms;

[assembly: Dependency(typeof(AudioService))]
namespace QestionaryApp.Droid.Dependency_Injections
{
    public class AudioService : IAudio
    {
        public AudioService() { }

        private MediaPlayer _mediaPlayer;

        public bool PlayMp3File(string fileName)
        {
            //if (fileName.Equals("BombExploding"))
            //    _mediaPlayer = MediaPlayer.Create(global::Android.App.Application.Context, Resource.Raw.BombExploding);
            //else if (fileName.Equals("FireBurning"))
            //    _mediaPlayer = MediaPlayer.Create(global::Android.App.Application.Context, Resource.Raw.FireBurning);
            //else
            //    _mediaPlayer = MediaPlayer.Create(global::Android.App.Application.Context, Resource.Raw.Kid);

            //_mediaPlayer.Start();
            return true;
        }

        public bool PlayWavFile(string fileName)
        {
            if(_mediaPlayer != null)
                _mediaPlayer.Stop();

            if (fileName.Equals("BombExploding.wav"))
                _mediaPlayer = MediaPlayer.Create(global::Android.App.Application.Context, Resource.Raw.BombExploding);
            else if (fileName.Equals("FireBurning.wav"))
                _mediaPlayer = MediaPlayer.Create(global::Android.App.Application.Context, Resource.Raw.FireBurning);
            else
                _mediaPlayer = MediaPlayer.Create(global::Android.App.Application.Context, Resource.Raw.Kid);

            _mediaPlayer.Start();
            return true;
        }

        public bool StopWavFile()
        {
            if (_mediaPlayer != null)
                _mediaPlayer.Stop();

            return true;
        }
    }
}