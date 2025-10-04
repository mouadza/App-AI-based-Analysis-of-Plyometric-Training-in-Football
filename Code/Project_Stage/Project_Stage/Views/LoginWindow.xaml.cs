using Microsoft.EntityFrameworkCore;
using Project_Stage.DataSet;
using Project_Stage.Models;
using Project_Stage.Services;
using System.Windows;

namespace Project_Stage.Views
{
    public partial class LoginWindow : Window
    {
        private readonly TrainingContext _db;   // <-- not null anymore

        public Coach? AuthenticatedCoach { get; private set; }

        public LoginWindow()
        {
            InitializeComponent();

            // create the DbContext (reads connection string in OnConfiguring)
            _db = new TrainingContext();

            // optional: make sure DB exists & apply migrations
            try { _db.Database.Migrate(); } catch { /* ignore if not ready yet */ }
        }

        protected override void OnClosed(EventArgs e)
        {
            _db.Dispose();              // good hygiene
            base.OnClosed(e);
        }

        // LoginWindow.xaml.cs  (only the relevant part)
        private async void Login_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ErrorText.Text = "";
                IsEnabled = false;

                var username = UsernameBox.Text?.Trim() ?? "";
                var password = PasswordBox.Password ?? "";

                if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                {
                    ErrorText.Text = "Enter username and password.";
                    return;
                }

                var coach = await _db.Coaches.SingleOrDefaultAsync(c => c.Username == username);
                if (coach == null || !PasswordHasher.Verify(password, coach.PasswordHash))
                {
                    ErrorText.Text = "Invalid credentials.";
                    return;
                }

                AuthenticatedCoach = coach;

                // ✅ Let App.xaml.cs handle MainWindow creation
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                ErrorText.Text = ex.Message;
            }
            finally
            {
                IsEnabled = true;
            }
        }


        private void CreateAccount_Click(object sender, RoutedEventArgs e)
        {
            var signup = new SignUpWindow();  // you can pass _db if you want to reuse same context
            signup.Owner = this;
            var ok = signup.ShowDialog();

            if (ok == true && !string.IsNullOrWhiteSpace(signup.CreatedUsername))
            {
                UsernameBox.Text = signup.CreatedUsername;
                PasswordBox.Focus();
            }
        }
    }
}
