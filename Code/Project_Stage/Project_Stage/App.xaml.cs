using System;
using System.Windows;
using Microsoft.Extensions.Configuration;
using Project_Stage.Views;

namespace Project_Stage
{
    public partial class App : Application
    {
        public static IConfiguration Configuration { get; private set; }

        static App()
        {
            Configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)               // dossier de l’exe
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
                .Build();
        }

        // App.xaml.cs
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // ✅ Prevent the app from shutting down when the login dialog closes
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var login = new LoginWindow();
            bool? ok = login.ShowDialog();

            if (ok == true && login.AuthenticatedCoach != null)
            {
                var main = new DashboardWindow(login.AuthenticatedCoach);

                // Set as MainWindow BEFORE showing
                MainWindow = main;

                // ✅ Now we can use the normal behavior
                ShutdownMode = ShutdownMode.OnMainWindowClose;

                main.Show();
            }
            else
            {
                Shutdown(); // user cancelled or failed login
            }
        }

    }
}
