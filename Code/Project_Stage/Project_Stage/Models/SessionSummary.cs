using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Project_Stage.Models
{
    public class SessionSummary
    {
        public int SessionSummaryId { get; set; }
        public int SessionId { get; set; }

        // agrégats communs
        public int TotalReps { get; set; }
        public double AvgFlightMs { get; set; }
        public double AvgGctMs { get; set; }

        

        // Squat/Jump
       
        public double? AvgJumpHeightCm { get; set; }
        public double? AvgLateralCm { get; set; }

        public Session Session { get; set; }
    }
}
