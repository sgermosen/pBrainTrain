using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace QestionaryApp.Models
{
    public class PointsDb
    {
        [Key]
        public int ID { get; set; }
        public int CurrentPoints { get; set; }
    }
}
