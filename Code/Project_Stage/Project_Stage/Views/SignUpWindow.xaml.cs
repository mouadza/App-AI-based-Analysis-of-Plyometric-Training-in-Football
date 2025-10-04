using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Project_Stage.DataSet;
using Project_Stage.Models;
using Project_Stage.Services;

namespace Project_Stage.Views
{
    public partial class SignUpWindow : Window
    {
        public string? CreatedUsername { get; private set; }

        public SignUpWindow()
        {
            InitializeComponent();
        }

        private async void Create_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Text = "";
            var fullName = FullNameBox.Text?.Trim() ?? "";
            var username = UsernameBox.Text?.Trim() ?? "";
            var p1 = PasswordBox.Password ?? "";
            var p2 = ConfirmBox.Password ?? "";

            if (string.IsNullOrWhiteSpace(fullName) ||
                string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(p1))
            {
                ErrorText.Text = "All fields are required.";
                return;
            }
            if (p1 != p2)
            {
                ErrorText.Text = "Passwords do not match.";
                return;
            }

            using var db = new TrainingContext();
            // unique username check
            var exists = await db.Coaches.AsNoTracking().AnyAsync(c => c.Username == username);
            if (exists)
            {
                ErrorText.Text = "Username already exists.";
                return;
            }

            try
            {
                IsEnabled = false;
                var coach = new Coach
                {
                    FullName = fullName,
                    Username = username,
                    PasswordHash = PasswordHasher.Hash(p1)
                };
                db.Coaches.Add(coach);
                await db.SaveChangesAsync();

                CreatedUsername = username;
                DialogResult = true;
            }
            catch (System.Exception ex)
            {
                ErrorText.Text = "Failed to create account: " + ex.Message;
            }
            finally
            {
                IsEnabled = true;
            }
        }

        private void LoginPage_click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
