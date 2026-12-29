using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;

namespace QestionaryApp.Models
{
    public class QuestionsDb
    {
        [Key]
        public int QuestionID { get; set; }
        public string questionTitle { get; set; }
        public string centerImage { get; set; }
        public string displaySound { get; set; }
        public string yesOption { get; set; }
        public string noOption { get; set; }
        public bool correctAnswer { get; set; }
        public int Count { get { return App.DatabaseContext.PointsDb.ToList().FirstOrDefault().CurrentPoints; } }

        [ForeignKey("QuestionCategoryDb")]
        public int CategoryID { get; set; }
    }
}
