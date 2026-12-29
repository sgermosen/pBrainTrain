using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using QestionaryApp.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace QestionaryApp.DataBase
{
    public class DatabaseContext : DbContext
    {
        public DbSet<QuestionCategoryDb> CategoryDb { get; set; }
        public DbSet<QuestionsDb> QuestionsDb { get; set; }
        public DbSet<PointsDb> PointsDb { get; set; }
        public DbSet<VideoTimerDb> VideoTimerDb{ get; set; }
        public DbSet<LastPlayTimeDb> LastPlayTimeDb { get; set; }

        public DatabaseContext()
        {
            Database.EnsureCreated();

            if (!this.CategoryDb.ToList().Any())
            {
                string jsonFileName = "document.json";
                var assembly = typeof(DatabaseContext).GetTypeInfo().Assembly;
                Stream stream = assembly.GetManifestResourceStream($"{assembly.GetName().Name}.{jsonFileName}");
                using (var reader = new StreamReader(stream))
                {
                    var jsonString = reader.ReadToEnd();  
                    var ObjContactList = JsonConvert.DeserializeObject<QuestionaryResponse>(jsonString);

                    foreach(var c in ObjContactList.Data)
                    {
                        var questionsList = GetQuestionsList(c);
                        this.Add(new QuestionCategoryDb {
                            imageToDisplayOnMainPageOpen = c.imageToDisplayOnMainPageOpen,
                            imageToDisplayOnMainPageClosed = c.imageToDisplayOnMainPageClosed,
                            imageToDisplayOnMainPagePassed = c.imageToDisplayOnMainPagePassed,
                            nameLabel = c.nameLabel,
                            questionsCount = c.questionsCount,
                            requiredcorrectAnswerToPass = c.requiredcorrectAnswerToPass,
                            imageToDisplay = String.Empty,
                            Questions = questionsList
                        });
                        //this.SaveChangesAsync();
                    }

                    var categories = this.CategoryDb.ToList();
                    foreach (var q in categories)
                    {
                        foreach(var q2 in q.Questions)
                        {
                            this.Add(q2);
                            //this.SaveChangesAsync();
                        }
                    }
                }

                this.Add(new PointsDb { CurrentPoints = 0 });
                this.SaveChangesAsync();

                var cat = this.CategoryDb.ToList();
                var ques = this.QuestionsDb.ToList();
                var point = this.PointsDb.ToList();
            }
        }
        public List<QuestionsDb> GetQuestionsList(Data data)
        {
            var list = new List<QuestionsDb>();
            foreach(var q in data.Questions)
            {
                list.Add(new Models.QuestionsDb {
                    questionTitle = q.questionTitle,
                    centerImage = q.centerImage,
                    displaySound = q.displaySound,
                    yesOption = q.yesOption,
                    noOption = q.noOption,
                    correctAnswer = q.correctAnswer
                });
            }
            
            return list;
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);

            string fileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Questionary.db");
            optionsBuilder.UseSqlite($"Filename={fileName}");
        }
    }
}
