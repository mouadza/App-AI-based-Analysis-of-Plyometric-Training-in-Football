// PlayerEditDialog.xaml.cs
using System;
using System.Linq;
using System.Windows;
using Project_Stage.Models;
using Project_Stage.DataSet;
using System.Windows.Controls;

namespace Project_Stage.Views
{
    public partial class PlayerEditDialog : Window
    {
        private readonly TrainingContext _db;
        private readonly int _currentCoachId;   // <- passed from Dashboard
        public Player? EditedPlayer { get; private set; }

        // CREATE
        public PlayerEditDialog(TrainingContext db, int currentCoachId)
        {
            InitializeComponent();
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _currentCoachId = currentCoachId;
        }

        // EDIT
        // EDIT
        public PlayerEditDialog(TrainingContext db, int currentCoachId, Player toEdit) : this(db, currentCoachId)
        {
            EditedPlayer = toEdit;

            TxtUsername.Text = toEdit.Username;
            TxtFullName.Text = toEdit.FullName;

            // Preselect position by string (works with ItemsSource bound to x:Array of strings)
            CmbPosition.SelectedItem = toEdit.Position;

            // If the player's position is not in the predefined list, allow custom entry
            if (!CmbPosition.Items.Contains(toEdit.Position))
            {
                CmbPosition.IsEditable = true;
                CmbPosition.Text = toEdit.Position ?? "";
            }

            DpBirthDate.SelectedDate = toEdit.BirthDate;
        }


        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtUsername.Text) ||
                string.IsNullOrWhiteSpace(TxtFullName.Text))
            {
                MessageBox.Show("Username and Full name are required.", "Validation",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (EditedPlayer == null)
            {
                EditedPlayer = new Player();
                _db.Players.Add(EditedPlayer);
            }

            string pos = CmbPosition.SelectedItem is ComboBoxItem it
                ? it.Content?.ToString() ?? ""
                : CmbPosition.Text ?? "";

            EditedPlayer.Username = TxtUsername.Text.Trim();
            EditedPlayer.FullName = TxtFullName.Text.Trim();
            EditedPlayer.Position = pos.Trim();
            EditedPlayer.BirthDate = DpBirthDate.SelectedDate;

            // auto-assign coach by id
            EditedPlayer.Coach = _db.Coaches.Find(_currentCoachId);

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
