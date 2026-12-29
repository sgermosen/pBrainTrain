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
	public partial class ResultPage : ContentPage
	{
        ResultViewModel resultViewModel;
        public ResultPage (List<QuestionsDb> questionsDbs, List<string> results, MainModel mainModel)
		{
			InitializeComponent ();
            BindingContext = resultViewModel = new ResultViewModel(Navigation);
            resultViewModel.Initialize(questionsDbs, results, mainModel);
        }

        protected override bool OnBackButtonPressed()
        {
            return true;
        }
    }
}