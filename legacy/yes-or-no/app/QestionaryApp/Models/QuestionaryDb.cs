using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace QestionaryApp.Models
{
    public class QuestionaryDb
    {
        [Key]
        public int ID { get; set; }
        public string imageToDisplayOnMainPageOpen { get; set; }
        public string imageToDisplayOnMainPageClosed { get; set; }
        public string imageToDisplayOnMainPagePassed { get; set; }
        public string nameLabel { get; set; }
        public int questionsCount { get; set; }
        public int requiredcorrectAnswerToPass { get; set; }
        public ICollection<Question> Questions { get; set; }
    }


}
