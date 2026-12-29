using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Xamarin.Forms;

namespace QestionaryApp.ViewModels
{
    public class BaseViewModel : INotifyPropertyChanged
    {
        public INavigation _navigation;

        #region CTOR
        public BaseViewModel(INavigation navigation)
        {
            _navigation = navigation;
        }
        #endregion

        #region Methods
        public async void GoBack()
        {
            await _navigation.PopAsync();
        }
        #endregion

        #region INotifyPropertyChanged Implemented
        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        } 
        #endregion
    }
}
