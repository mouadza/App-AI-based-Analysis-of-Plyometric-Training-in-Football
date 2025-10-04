using System;
using System.Collections.Generic;

namespace Project_Stage.Models
{
    public class Coach
    {
        public int CoachId { get; set; }

        // Authentication & profile
        public string FullName { get; set; } = "";       // e.g. "John Doe"
        public string Username { get; set; } = "";       // unique login
        public string PasswordHash { get; set; } = "";   // PBKDF2 hash

        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

        // Navigation
        public ICollection<Session> Sessions { get; set; } = new List<Session>();
    }
}
