using System;
using System.Collections.Generic;
using System.Text;
using Xamarin.Forms;

namespace QestionaryApp.Models
{
    public class MainModel
    {
        public int ID { get; set; }
        public ImageSource CategoryImage { get; set; }
        public string CategoryTitle { get; set; }
        public string imageToDisplay { get; set; }
        public ICollection<Question> Questions { get; set; }
    }
}
