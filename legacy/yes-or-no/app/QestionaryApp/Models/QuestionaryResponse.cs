using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace QestionaryApp
{
    public class QuestionaryResponse
    {
        public Data[] Data { get; set; }
    }

    public class Data
    {
        public string imageToDisplayOnMainPageOpen { get; set; }
        public string imageToDisplayOnMainPageClosed { get; set; }
        public string imageToDisplayOnMainPagePassed { get; set; }
        public string nameLabel { get; set; }
        public int questionsCount { get; set; }
        public int requiredcorrectAnswerToPass { get; set; }
        public Question[] Questions { get; set; }
    }

    public class Question
    {
        public string questionTitle { get; set; }
        public string centerImage { get; set; }
        public string displaySound { get; set; }
        public string yesOption { get; set; }
        public string noOption { get; set; }
        public bool correctAnswer { get; set; }
    }
}
