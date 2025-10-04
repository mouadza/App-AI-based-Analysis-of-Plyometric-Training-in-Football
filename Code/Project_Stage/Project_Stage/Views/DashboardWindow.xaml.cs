// MainWindow.xaml.cs
using Project_Stage.DataSet;
using Project_Stage.Models;
using Project_Stage.Views;
using System;
using System.Windows;

namespace Project_Stage
{
    public partial class DashboardWindow : Window
    {
        public Coach CurrentCoach { get; }
        private readonly TrainingContext _db;

        public DashboardWindow(Coach coach)
        {
            InitializeComponent();
            CurrentCoach = coach;

            // Optional: show the coach name somewhere
            CoachNameText.Text = $"Welcome, {coach.FullName}";
        }

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            // 1) Keep the app alive while we close/swap windows
            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // 2) Hide this window to avoid flashing behind the dialog
            this.Hide();

            // 3) Show login dialog
            var login = new Views.LoginWindow { Owner = this }; // optional owner
            bool ok = login.ShowDialog() == true;

            if (ok && login.AuthenticatedCoach != null)
            {
                // 4) Open a brand new main window for the new session
                var newMain = new DashboardWindow(login.AuthenticatedCoach);

                // Make this the "official" MainWindow so closing it will end the app again
                Application.Current.MainWindow = newMain;
                Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;

                newMain.Show();

                // 5) Close the OLD window (this)
                this.Close();
            }
            else
            {
                // User cancelled → exit
                Application.Current.Shutdown();
            }
        }


        // your existing buttons:
        private void Lateral_Bounds_Click(object sender, RoutedEventArgs e)
        {
            var db = new TrainingContext();            // reuse a single context per window if you want
            var window = new Views.Lateral_Bounds(db, CurrentCoach);
            window.Owner = this;
            window.Closed += (_, __) => db.Dispose();
            window.Show();
        }


        private void SquatJumpExercise_Click(object sender, RoutedEventArgs e)
        {
            var db = new TrainingContext();
            var window = new Views.SquatJumpWindow(db, CurrentCoach);
            window.Owner = this;
            window.Closed += (_, __) => db.Dispose();
            window.Show();
        }

        // DashboardWindow.xaml.cs
        private void ManagePlayers_Click(object sender, RoutedEventArgs e)
        {
            var db = new TrainingContext();                       // ✅ no using
            var win = new ManagePlayersWindow(db, CurrentCoach.CoachId);
            win.Owner = this;
            win.Closed += (_, __) => db.Dispose();               // ✅ dispose when window closes
            win.ShowDialog();
        }

        private void Reports_Click(object sender, RoutedEventArgs e)
        {
            var db = new TrainingContext();                       // ✅ no using
            var w = new PlayerHistoryWindow(db, CurrentCoach);
            w.Owner = this;
            w.Closed += (_, __) => db.Dispose();                 // ✅ dispose when window closes
            w.Show();
        }


    }
}
