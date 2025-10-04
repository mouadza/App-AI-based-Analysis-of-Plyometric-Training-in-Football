using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Project_Stage.Models
{
    public class Player
    {
        public int PlayerId { get; set; }
        public string Username { get; set; } = "";
        public string FullName { get; set; } = "";
        public DateTime? BirthDate { get; set; }

        // Nouveau
        public string Position { get; set; } = "";

        public Coach? Coach { get; set; }
        public ICollection<Session> Sessions { get; set; } = new List<Session>();
    }
}
