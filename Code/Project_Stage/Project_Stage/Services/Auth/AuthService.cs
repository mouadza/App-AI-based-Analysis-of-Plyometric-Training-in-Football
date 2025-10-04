using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Project_Stage.DataSet;
using Project_Stage.Models;

namespace Project_Stage.Services.Auth
{
    public class AuthService
    {
        private readonly TrainingContext _db;

        public AuthService(TrainingContext db)
        {
            _db = db;
        }

        public async Task<Coach?> LoginAsync(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                return null;

            var coach = await _db.Coaches
                                 .AsNoTracking()
                                 .FirstOrDefaultAsync(c => c.Username == username);
            if (coach == null) return null;

            return PasswordHasher.Verify(password, coach.PasswordHash) ? coach : null;
        }
    }
}
