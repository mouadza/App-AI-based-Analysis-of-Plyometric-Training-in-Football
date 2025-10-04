using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using Microsoft.EntityFrameworkCore;
using Project_Stage.DataSet;
using Project_Stage.Models;

namespace Project_Stage.Views
{
    public partial class PlayerHistoryWindow : Window
    {
        private readonly TrainingContext _db;
        private readonly Coach _coach;

        // in-memory lists for filtering
        private List<Player> _players = new();
        private List<SessionVm> _allSessions = new();

        public PlayerHistoryWindow(TrainingContext db, Coach coach)
        {
            InitializeComponent();
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _coach = coach ?? throw new ArgumentNullException(nameof(coach));

            LoadPlayers();
        }

        private void LoadPlayers()
        {
            // players owned by this coach (adjust if you support cross-ownership)
            _players = _db.Players
                          .Where(p => p.Coach != null && p.Coach.CoachId == _coach.CoachId)
                          .OrderBy(p => p.FullName)
                          .ToList();

            PlayerCombo.ItemsSource = _players;
            if (_players.Count > 0)
                PlayerCombo.SelectedIndex = 0;

            // Build exercise list from sessions later in PlayerCombo_SelectionChanged
        }

        private void PlayerCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var player = PlayerCombo.SelectedItem as Player;
            if (player == null) return;

            // eager-load sessions with summary + reps
            var sessions = _db.Sessions
                  .AsNoTracking()
                  .Where(s => s.PlayerId == player.PlayerId)
                  .Include(s => s.Summary)
                  .Include(s => s.Reps)
                  .OrderByDescending(s => s.StartedAtUtc)
                  .ToList();


            _allSessions = sessions.Select(s => new SessionVm(s)).ToList();

            // fill exercise filter from these sessions
            var distinctExercises = _allSessions.Select(s => s.ExerciseName)
                                                .Distinct()
                                                .OrderBy(x => x)
                                                .ToList();
            ExerciseCombo.ItemsSource = new[] { "All" }.Concat(distinctExercises).ToList();
            ExerciseCombo.SelectedIndex = 0;

            ApplyFilters();
        }

        private void ExerciseCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            ApplyFilters();
        }

        private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            ApplyFilters();
        }

        private void ApplyFilters()
        {
            IEnumerable<SessionVm> filtered = _allSessions;

            // exercise filter
            var ex = ExerciseCombo.SelectedItem as string;
            if (!string.IsNullOrWhiteSpace(ex) && ex != "All")
            {
                filtered = filtered.Where(s => string.Equals(s.ExerciseName, ex, StringComparison.OrdinalIgnoreCase));
            }

            // bind
            SessionsGrid.ItemsSource = filtered.ToList();

            // update reps for the first row (optional)
            if (SessionsGrid.Items.Count > 0)
            {
                SessionsGrid.SelectedIndex = 0;
                var first = SessionsGrid.Items[0] as SessionVm;
                RepsGrid.ItemsSource = first?.Reps;
            }
            else
            {
                RepsGrid.ItemsSource = null;
            }
        }

        private void SessionsGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var vm = SessionsGrid.SelectedItem as SessionVm;
            RepsGrid.ItemsSource = vm?.Reps;
        }

        private void ExportCsv_Click(object sender, RoutedEventArgs e)
        {
            // export current filtered sessions to CSV (with summary)
            var sessions = SessionsGrid.Items.Cast<SessionVm>().ToList();
            if (sessions.Count == 0)
            {
                MessageBox.Show("Nothing to export.", "CSV", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var sfd = new SaveFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv",
                FileName = $"player_history_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
            };
            if (sfd.ShowDialog() != true) return;

            using var sw = new StreamWriter(sfd.FileName, false, new UTF8Encoding(true));
            sw.WriteLine("player,started_at_utc,ended_at_utc,exercise,total_reps,avg_flight_ms,avg_gct_ms,avg_jump_height_cm,avg_lateral_cm");

            var player = PlayerCombo.SelectedItem as Player;
            var playerName = player?.FullName ?? "";

            foreach (var s in sessions)
            {
                sw.WriteLine(string.Join(",",
                    Csv(playerName),
                    Csv(s.StartedAtUtc.ToString("o")),
                    Csv(s.EndedAtUtc.ToString("o")),
                    Csv(s.ExerciseName ?? ""),
                    s.Summary?.TotalReps.ToString(CultureInfo.InvariantCulture) ?? "0",
                    (s.Summary?.AvgFlightMs ?? 0).ToString("0.###", CultureInfo.InvariantCulture),
                    (s.Summary?.AvgGctMs ?? 0).ToString("0.###", CultureInfo.InvariantCulture),
                    (s.Summary?.AvgJumpHeightCm ?? 0).ToString("0.###", CultureInfo.InvariantCulture),
                    (s.Summary?.AvgLateralCm ?? 0).ToString("0.###", CultureInfo.InvariantCulture)
                ));
            }

            MessageBox.Show("CSV exported.", "CSV", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static string Csv(string s)
        {
            if (s == null) return "";
            bool need = s.Contains(',') || s.Contains('"') || s.Contains('\n');
            s = s.Replace("\"", "\"\"");
            return need ? $"\"{s}\"" : s;
        }

        // -------- view model to surface computed UI fields ----------
        private sealed class SessionVm
        {
            public int SessionId { get; }
            public string ExerciseName { get; }
            public DateTime StartedAtUtc { get; }
            public DateTime EndedAtUtc { get; }
            public string DurationText { get; }
            public SessionSummary? Summary { get; }
            public List<Rep> Reps { get; }

            public SessionVm(Session s)
            {
                SessionId = s.SessionId;
                ExerciseName = s.ExerciseName;
                StartedAtUtc = s.StartedAtUtc;
                EndedAtUtc = s.EndedAtUtc;
                Summary = s.Summary;
                Reps = s.Reps?.OrderBy(r => r.Index).ToList() ?? new List<Rep>();

                var dur = (s.EndedAtUtc - s.StartedAtUtc);
                if (dur.TotalHours >= 1)
                    DurationText = $"{(int)dur.TotalHours}h {dur.Minutes}m";
                else if (dur.TotalMinutes >= 1)
                    DurationText = $"{dur.Minutes}m {dur.Seconds}s";
                else
                    DurationText = $"{Math.Max(0, (int)dur.TotalSeconds)}s";
            }
        }
    }
}
