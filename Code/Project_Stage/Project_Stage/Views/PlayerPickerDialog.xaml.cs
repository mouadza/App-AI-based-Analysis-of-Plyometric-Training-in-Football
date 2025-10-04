using Microsoft.EntityFrameworkCore;
using Project_Stage.DataSet;
using Project_Stage.Models;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Project_Stage.Views
{
    public partial class PlayerPickerDialog : Window
    {
        private readonly TrainingContext _db;
        private readonly Coach _coach;
        private readonly ObservableCollection<Player> _players = new();

        public Player SelectedPlayer => PlayersGrid.SelectedItem as Player;

        public PlayerPickerDialog(TrainingContext db, Coach coach,string exerciseName)
        {
            InitializeComponent();
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _coach = coach ?? throw new ArgumentNullException(nameof(coach));
            PlayersGrid.ItemsSource = _players;
            ExerciseLabel.Text = $"Choose player for '{exerciseName}'";

            Loaded += async (_, __) => await LoadAsync();
        }
        private async Task LoadAsync(string filter = null)
        {
            IQueryable<Player> q = _db.Players.AsNoTracking();

            // Optional: show only this coach's players (common case)
            if (_coach?.CoachId != 0)
                q = q.Where(p => p.Coach != null && p.Coach.CoachId == _coach.CoachId);

            if (!string.IsNullOrWhiteSpace(filter))
            {
                var f = filter.Trim().ToLowerInvariant();
                q = q.Where(p =>
                    (p.FullName ?? "").ToLower().Contains(f) ||
                    (p.Username ?? "").ToLower().Contains(f) ||
                    (p.Position ?? "").ToLower().Contains(f));
            }

            var list = await q.OrderBy(p => p.FullName).ToListAsync();

            _players.Clear();
            foreach (var p in list) _players.Add(p);

            if (_players.Count > 0)
                PlayersGrid.SelectedIndex = 0;
        }

        private async void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            await LoadAsync(SearchBox.Text);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (PlayersGrid.SelectedItem == null)
            {
                MessageBox.Show("Choose a player first.");
                return;
            }
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
