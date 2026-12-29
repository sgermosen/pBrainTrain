using System;
using System.Linq;
using System.Windows.Input;
using System.Collections.Generic;

using Xamarin.Forms;
using Acr.UserDialogs;

using QestionaryApp.Views;
using QestionaryApp.Models;
using QestionaryApp.Interface;

namespace QestionaryApp.ViewModels
{
    public class ResultViewModel : BaseViewModel
    {
        #region Data Members
        IAdInterstitial adInterstitial;
        private MainModel _mainModel; 
        #endregion

        #region CTOR
        public ResultViewModel(INavigation navigation) : base(navigation)
        {
        }
        #endregion

        #region Commands
        public ICommand MainPageCommand => new Command<string>(ExecuteOnMainPage);
        public ICommand WastePointCommand => new Command(ExecuteOnWastePoint);
        public ICommand SeeVideoCommand => new Command(ExecuteOnSeeVideo);
        #endregion

        #region Properties
        private int _questionsCount;
        public int QuestionsCount
        {
            get { return _questionsCount; }
            set { _questionsCount = value; OnPropertyChanged(); }
        }

        private int _requiredcorrectAnswerToPass;
        public int RequiredcorrectAnswerToPass
        {
            get { return _requiredcorrectAnswerToPass; }
            set { _requiredcorrectAnswerToPass = value; OnPropertyChanged(); }
        }

        private int _yourScores;
        public int YourScores
        {
            get { return _yourScores; }
            set { _yourScores = value; OnPropertyChanged(); }
        }

        private string _resultStatus;
        public string ResultStatus
        {
            get { return _resultStatus; }
            set { _resultStatus = value; OnPropertyChanged(); }
        }

        private Color _resultColor;
        public Color ResultColor
        {
            get { return _resultColor; }
            set { _resultColor = value; OnPropertyChanged(); }
        }

        private bool _isResultFailed = false;
        public bool IsResultFailed
        {
            get { return _isResultFailed; }
            set { _isResultFailed = value; OnPropertyChanged(); }
        }

        private bool _isResultPassed = false;
        public bool IsResultPassed
        {
            get { return _isResultPassed; }
            set { _isResultPassed = value; OnPropertyChanged(); }
        }
        #endregion

        #region Methods
        public void Initialize(List<QuestionsDb> questionsDbs, List<string> results, MainModel mainModel)
        {
            _mainModel = mainModel;
            var categories = App.DatabaseContext.CategoryDb.ToList();
            var category = categories.Find(c => c.CategoryID == questionsDbs[0].CategoryID);

            QuestionsCount = category.questionsCount;
            RequiredcorrectAnswerToPass = category.requiredcorrectAnswerToPass;

            YourScores = results.FindAll(f => f == "correct").Count();

            if (YourScores >= RequiredcorrectAnswerToPass)
            {
                DependencyService.Get<IAudio>().PlayWavFile("Kid.wav");

                ResultStatus = "PASSED";
                ResultColor = Color.Green;

                IsResultFailed = false;
                IsResultPassed = true;

                var points = App.DatabaseContext.PointsDb.ToList().FirstOrDefault();
                App.DatabaseContext.PointsDb.Remove(points);
                var p = points.CurrentPoints + 10;
                App.DatabaseContext.PointsDb.Add(new PointsDb { CurrentPoints = p });
                App.DatabaseContext.SaveChangesAsync();

                category.imageToDisplay = "passed";
                App.DatabaseContext.Update(category);
                App.DatabaseContext.SaveChangesAsync();

                var nextId = category.CategoryID + 1;
                var nextCategory = categories.Find(c => c.CategoryID == nextId);
                if (nextCategory != null)
                {
                    nextCategory.imageToDisplay = "open";
                    App.DatabaseContext.Update(nextCategory);
                    App.DatabaseContext.SaveChangesAsync();
                }
            }
            else
            {
                DependencyService.Get<IAudio>().PlayWavFile("BombExploding.wav");
                ResultStatus = "FAILED";
                ResultColor = Color.Red;
                IsResultPassed = false;
                IsResultFailed = true;
            }

            adInterstitial = DependencyService.Get<IAdInterstitial>();
        }
        public async void ExecuteOnMainPage(string para)
        {
            if (para.Equals("Pass"))
            {
                var LastPlay = App.DatabaseContext.LastPlayTimeDb.ToList().FirstOrDefault();
                App.DatabaseContext.LastPlayTimeDb.Remove(LastPlay);
                await App.DatabaseContext.SaveChangesAsync();
            }
            await _navigation.PushAsync(new MainPage());
        }
        public async void ExecuteOnWastePoint()
        {
            if (App.DatabaseContext.PointsDb.ToList().FirstOrDefault().CurrentPoints != 0)
            {
                var points = App.DatabaseContext.PointsDb.ToList().FirstOrDefault();
                App.DatabaseContext.PointsDb.Remove(points);
                var p = points.CurrentPoints - 10;
                App.DatabaseContext.PointsDb.Add(new PointsDb { CurrentPoints = p });
                await App.DatabaseContext.SaveChangesAsync();
                await _navigation.PushAsync(new QuestionPage(_mainModel));
                //await _navigation.PushAsync(new MainPage());
            }
            else
                await UserDialogs.Instance.AlertAsync("", "You have insufficient points.", "Ok");
        }
        public async void ExecuteOnSeeVideo()
        {
            var lastVideoAdTime = App.DatabaseContext.VideoTimerDb.ToList().FirstOrDefault();
            if (lastVideoAdTime == null)
            {
                adInterstitial.ShowAd();
                var points = App.DatabaseContext.PointsDb.ToList().FirstOrDefault();
                App.DatabaseContext.PointsDb.Remove(points);
                var p = points.CurrentPoints + 10;
                App.DatabaseContext.PointsDb.Add(new PointsDb { CurrentPoints = p });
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
                    await _navigation.PushAsync(new MainPage());
                }
                else
                    await UserDialogs.Instance.AlertAsync("Please wait some time.", "", "Okay");
            }
        }
        #endregion
    }
}