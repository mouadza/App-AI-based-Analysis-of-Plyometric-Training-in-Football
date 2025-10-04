// ManagePlayersWindow.xaml.cs
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using Project_Stage.Models;
using Project_Stage.DataSet;

namespace Project_Stage.Views
{
    public partial class ManagePlayersWindow : Window
    {
        private readonly TrainingContext _db;
        private readonly int _currentCoachId;          // <-- carry the coach id
        private bool _ownsContext = false;
        private readonly ObservableCollection<Player> _players = new();

        // RUNTIME: pass context + coach id
        public ManagePlayersWindow(TrainingContext db, int currentCoachId)
        {
            InitializeComponent();
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _currentCoachId = currentCoachId;
            GridPlayers.DataContext = _players;
            Loaded += async (_, __) => await LoadPlayersAsync();
        }

        // DESIGNER ONLY (optional)
        public ManagePlayersWindow() : this(new TrainingContext(), 0)
        {
            _ownsContext = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            if (_ownsContext) _db.Dispose();
        }

        private async Task LoadPlayersAsync(string? filter = null)
        {
            Status("Loading...");
            IQueryable<Player> q = _db.Players
                .Include(p => p.Coach)
                .Include(p => p.Sessions)
                .AsNoTracking();

            if (!string.IsNullOrWhiteSpace(filter))
            {
                var f = filter.Trim().ToLowerInvariant();
                q = q.Where(p =>
                     (p.Username ?? "").ToLower().Contains(f)
                  || (p.FullName ?? "").ToLower().Contains(f)
                  || (p.Position ?? "").ToLower().Contains(f));
            }

            var list = await q.OrderBy(p => p.FullName).ToListAsync();
            _players.Clear();
            foreach (var p in list) _players.Add(p);
            Status($"Loaded {_players.Count} player(s).");
        }

        private Player? Selected() => GridPlayers.SelectedItem as Player;

        private async void Add_Click(object sender, RoutedEventArgs e)
        {
            // pass db + coach id
            var dlg = new PlayerEditDialog(_db, _currentCoachId);
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    var player = dlg.EditedPlayer!;
                    _db.Players.Add(player);
                    await _db.SaveChangesAsync();
                    await LoadPlayersAsync(SearchBox.Text);
                    Status($"Player '{player.FullName}' added.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Add failed:\n" + ex.Message, "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void Edit_Click(object sender, RoutedEventArgs e)
        {
            var sel = Selected();
            if (sel == null) { MessageBox.Show("Select a player first."); return; }

            var tracked = await _db.Players.Include(p => p.Coach)
                                           .FirstAsync(p => p.PlayerId == sel.PlayerId);

            // pass db + coach id + entity to edit
            var dlg = new PlayerEditDialog(_db, _currentCoachId, tracked);
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    await _db.SaveChangesAsync();
                    await LoadPlayersAsync(SearchBox.Text);
                    Status($"Player '{tracked.FullName}' updated.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Update failed:\n" + ex.Message, "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                await _db.Entry(tracked).ReloadAsync();
            }
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            var sel = Selected();
            if (sel == null) { MessageBox.Show("Select a player first."); return; }

            if (MessageBox.Show($"Delete '{sel.FullName}'?", "Confirm",
                                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try
                {
                    var tracked = await _db.Players.FirstAsync(p => p.PlayerId == sel.PlayerId);
                    _db.Players.Remove(tracked);
                    await _db.SaveChangesAsync();
                    await LoadPlayersAsync(SearchBox.Text);
                    Status($"Deleted '{sel.FullName}'.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Delete failed:\n" + ex.Message, "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) =>
            await LoadPlayersAsync(SearchBox.Text);

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private async void SearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
            await LoadPlayersAsync(SearchBox.Text);

        private async void GridPlayers_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (Selected() != null) Edit_Click(sender, e);
        }

        private void Status(string text) => StatusText.Text = text;
    }
}
