using Acr.UserDialogs;
using QestionaryApp.Interface;
using QestionaryApp.Models;
using QestionaryApp.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Xamarin.Forms;

namespace QestionaryApp.ViewModels
{
    public class QuestionViewModel : BaseViewModel
    {
        #region Data Members
        private List<string> _resultList = new List<string>();
        private MainModel _mainModel; 
        #endregion

        #region CTOR
        public QuestionViewModel(INavigation navigation) : base(navigation)
        {
        }
        #endregion

        #region Properties
        private ObservableCollection<QuestionsDb> _categoryList;
        public ObservableCollection<QuestionsDb> CategoryList
        {
            get { return _categoryList; }
            set { _categoryList = value; OnPropertyChanged(); }
        }

        private int _questionPosition = 0;
        public int QuestionPosition
        {
            get { return _questionPosition; }
            set { _questionPosition = value; OnPropertyChanged(); }
        }
        #endregion

        #region Commands
        public ICommand YesCommand => new Command<string>(OnYes);
        #endregion

        #region Methods
        public async void Initialize(MainModel mainModel)
        {
            UserDialogs.Instance.ShowLoading("Loading...", MaskType.Black);
            _mainModel = mainModel;
            CategoryList = await GetQuestionList(mainModel);
            await Task.Delay(5000);
            UserDialogs.Instance.HideLoading();
            DependencyService.Get<IAudio>().PlayWavFile(CategoryList[0].displaySound);
            await AddLastPlayTime();
        }
        private async Task AddLastPlayTime()
        {
            var LastPlay = App.DatabaseContext.LastPlayTimeDb.ToList().FirstOrDefault();
            if (LastPlay == null)
            {
                App.DatabaseContext.LastPlayTimeDb.Add(new LastPlayTimeDb { LastPlayTime = DateTime.Now });
                await App.DatabaseContext.SaveChangesAsync();
            }
            else
            {
                App.DatabaseContext.LastPlayTimeDb.Remove(LastPlay);
                App.DatabaseContext.LastPlayTimeDb.Add(new LastPlayTimeDb { LastPlayTime = DateTime.Now });
                await App.DatabaseContext.SaveChangesAsync();
            }
        }
        private async Task<ObservableCollection<QuestionsDb>> GetQuestionList(MainModel mainModel)
        {
            var list = new ObservableCollection<QuestionsDb>();
            try
            {
                var questions = App.DatabaseContext.QuestionsDb.ToList();
                foreach (var v in questions)
                {
                    if (mainModel.ID == v.CategoryID)
                        list.Add(v);
                }
            }
            catch (Exception ex)
            {
            }
            return list;
        }
        public async void OnYes(string result)
        {
            var question = CategoryList[QuestionPosition];

            if (question.correctAnswer == Convert.ToBoolean(result))
                _resultList.Add("correct");
            else
                _resultList.Add("incorrect");

            var q = QuestionPosition + 1;
            if (CategoryList.Count() == q)
                await _navigation.PushAsync(new ResultPage(CategoryList.ToList(), _resultList, _mainModel));
            else
            {
                QuestionPosition += 1;
                DependencyService.Get<IAudio>().PlayWavFile(CategoryList[QuestionPosition].displaySound);
            }
        }
        #endregion
    }
}