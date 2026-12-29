using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace QestionaryApp.Models
{
    public class QuestionCategoryDb
    {
        [Key]
        public int CategoryID { get; set; }
        public string imageToDisplayOnMainPageOpen { get; set; }
        public string imageToDisplayOnMainPageClosed { get; set; }
        public string imageToDisplayOnMainPagePassed { get; set; }
        public string nameLabel { get; set; }
        public int questionsCount { get; set; }
        public int requiredcorrectAnswerToPass { get; set; }
        public string imageToDisplay { get; set; }
        public List<QuestionsDb> Questions { get; set; }
    }
}
