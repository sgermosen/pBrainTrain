using System;
using System.ComponentModel.DataAnnotations;

namespace QestionaryApp.Models
{
    public class LastPlayTimeDb
    {
        [Key]
        public int ID { get; set; }
        public DateTime LastPlayTime { get; set; }
    }
}
