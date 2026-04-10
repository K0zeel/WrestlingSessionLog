using System.Windows;

namespace WrestlingSessionLog;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var dbPath = System.IO.Path.Combine(AppContext.BaseDirectory, "wrestling-journal.db");
            var database = new DatabaseService(dbPath);

            var loginWindow = new CoachSelectionWindow(database);
            MainWindow = loginWindow;
            if (loginWindow.ShowDialog() != true || loginWindow.SelectedCoach is null)
            {
                Shutdown();
                return;
            }

            MainWindow = new MainWindow(database, loginWindow.SelectedCoach);
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Ошибка запуска приложения:\n{ex.Message}",
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }
}
