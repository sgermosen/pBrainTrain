using Acr.UserDialogs;
using QestionaryApp.Models;
using QestionaryApp.Views;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Xamarin.Forms;

namespace QestionaryApp.ViewModels
{
    public class MainViewModel : BaseViewModel
    {
        #region CTOR
        public MainViewModel(INavigation navigation) : base(navigation)
        {
        }
        #endregion

        #region Command
        public ICommand CategoryTapCommand => new Command<MainModel>(ExecuteOnCategoryTap);
        public ICommand MorePointsCommand => new Command(ExecuteOnMorePoints);
        #endregion

        #region Properties
        private ObservableCollection<MainModel> _categoryList;
        public ObservableCollection<MainModel> CategoryList
        {
            get { return _categoryList; }
            set { _categoryList = value; OnPropertyChanged(); }
        }

        private int _currentPoints;
        public int CurrentPoints
        {
            get { return _currentPoints; }
            set { _currentPoints = value; OnPropertyChanged(); }
        }
        #endregion

        #region Methods
        public async Task Initialize()
        {
            CurrentPoints = App.DatabaseContext.PointsDb.ToList().FirstOrDefault().CurrentPoints;
            CategoryList = await FillMainScreenItems();
        }
        private async Task<ObservableCollection<MainModel>> FillMainScreenItems()
        {
            var list = new ObservableCollection<MainModel>();
            try
            {
                var questions = App.DatabaseContext.CategoryDb.ToList();

                foreach (var q in questions)
                {
                    ImageSource img = ImageSource.FromFile("");
                    if (q.imageToDisplay == null && q.CategoryID == 1)
                        img = ImageSource.FromFile(q.imageToDisplayOnMainPageOpen);
                    else if (q.imageToDisplay == "passed")
                        img = ImageSource.FromFile(q.imageToDisplayOnMainPagePassed);
                    else if (q.imageToDisplay == "open")
                        img = ImageSource.FromFile(q.imageToDisplayOnMainPageOpen);
                    else
                        img = ImageSource.FromFile(q.imageToDisplayOnMainPageClosed);

                    list.Add(new MainModel
                    {
                        ID = q.CategoryID,
                        CategoryTitle = q.nameLabel,
                        imageToDisplay = q.imageToDisplay,
                        CategoryImage = img
                    });
                }
            }
            catch (Exception ex)
            {
            }
            return list;
        }
        public async void ExecuteOnCategoryTap(MainModel mainModel)
        {
            if (await WaitForFiveMin())
            {
                if (mainModel.ID == 1 && string.IsNullOrWhiteSpace(mainModel.imageToDisplay))
                    await _navigation.PushAsync(new QuestionPage(mainModel));
                else if (mainModel.ID == 1 && !string.IsNullOrWhiteSpace(mainModel.imageToDisplay))
                    await _navigation.PushAsync(new QuestionPage(mainModel));
                else if (mainModel.ID != 1 && !string.IsNullOrWhiteSpace(mainModel.imageToDisplay))
                    await _navigation.PushAsync(new QuestionPage(mainModel));
                else
                    await UserDialogs.Instance.AlertAsync("Please pass test first.", "", "OK");
            }
            else
                await UserDialogs.Instance.AlertAsync("Please wait for sometime.", "", "OK");
        }

        private async Task<bool> WaitForFiveMin()
        {
            var LastPlay = App.DatabaseContext.LastPlayTimeDb.ToList().FirstOrDefault();
            if (LastPlay == null)
                return true;
            else
            {
                var diffMinutes = (DateTime.Now - LastPlay.LastPlayTime).Minutes;
                if (diffMinutes > 5)
                    return true;
                else
                {
                    if (App.DatabaseContext.PointsDb.ToList().FirstOrDefault().CurrentPoints != 0)
                    {
                        var status = await UserDialogs.Instance.ConfirmAsync("Are you want to waste 10 points?", "", "Yes", "No");
                        if (status)
                        {
                            var points = App.DatabaseContext.PointsDb.ToList().FirstOrDefault();
                            App.DatabaseContext.PointsDb.Remove(points);
                            var p = points.CurrentPoints - 10;
                            App.DatabaseContext.PointsDb.Add(new PointsDb { CurrentPoints = p });
                            await App.DatabaseContext.SaveChangesAsync();
                            return true;
                        }
                        else
                            return false;
                    }
                    else
                        return false;
                }
            }
        }

        public async void ExecuteOnMorePoints()
        {
            await _navigation.PushAsync(new MorePointsPage());
        }
        #endregion
    }
}
