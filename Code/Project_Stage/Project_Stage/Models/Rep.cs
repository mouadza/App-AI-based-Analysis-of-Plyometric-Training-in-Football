using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Project_Stage.Models
{
    public class Rep
    {
        public int RepId { get; set; }
        public int SessionId { get; set; }
        public int Index { get; set; }         
        

     
        
        public double? JumpHeightCm { get; set; }

        public double? LateralCm { get; set; }
        public double? FlightMs { get; set; }
        public double? GctMs { get; set; }

        public Session Session { get; set; }
    }
}
