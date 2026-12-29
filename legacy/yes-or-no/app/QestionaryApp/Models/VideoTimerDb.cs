using System;
using System.ComponentModel.DataAnnotations;

namespace QestionaryApp.Models
{
    public class VideoTimerDb
    {
        [Key]
        public int ID { get; set; }
        public DateTime LastVideoAdTime { get; set; }
    }
}
