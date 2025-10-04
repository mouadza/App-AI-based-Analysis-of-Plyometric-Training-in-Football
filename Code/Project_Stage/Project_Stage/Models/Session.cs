using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Project_Stage.Models
{
    public class Session
    {
        public int SessionId { get; set; }
        public int PlayerId { get; set; }
        public int? CoachId { get; set; }                 
        public string ExerciseName { get; set; } = "";
        public DateTime StartedAtUtc { get; set; }
        public DateTime EndedAtUtc { get; set; }
        
        

        public Player Player { get; set; }
        public Coach? Coach { get; set; }
        public SessionSummary? Summary { get; set; }
        public ICollection<Rep> Reps { get; set; } = new List<Rep>();
    }
}
