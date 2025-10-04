using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Project_Stage.Models;

namespace Project_Stage.DataSet
{
    public class TrainingContext : DbContext
    {
        public TrainingContext() { }  // default
        public TrainingContext(DbContextOptions<TrainingContext> options) : base(options) { }

        public DbSet<Coach> Coaches => Set<Coach>();
        public DbSet<Player> Players => Set<Player>();
        public DbSet<Session> Sessions => Set<Session>();
        public DbSet<Rep> Reps => Set<Rep>();
        public DbSet<SessionSummary> SessionSummaries => Set<SessionSummary>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (optionsBuilder.IsConfigured) return; // <-- important when using InMemory

            var cs = App.Configuration?.GetConnectionString("MySql")
                     ?? "Server=localhost;Database=plyometric_db;User=root;Password=;SslMode=None";

            optionsBuilder.UseMySql(cs, ServerVersion.AutoDetect(cs),
                o => o.EnableRetryOnFailure());
        }

        protected override void OnModelCreating(ModelBuilder mb)
        {
            mb.Entity<Coach>().HasIndex(c => c.Username).IsUnique();
            mb.Entity<Session>()
              .HasOne(s => s.Summary)
              .WithOne(ss => ss.Session)
              .HasForeignKey<SessionSummary>(ss => ss.SessionId)
              .OnDelete(DeleteBehavior.Cascade);

            mb.Entity<Rep>()
              .HasOne(r => r.Session)
              .WithMany(s => s.Reps)
              .HasForeignKey(r => r.SessionId)
              .OnDelete(DeleteBehavior.Cascade);

            mb.Entity<Session>().Property(p => p.ExerciseName).HasMaxLength(40);
        }
    }
}
