using System.Windows;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;

        var launchGame = e.Args.Any(arg =>
            string.Equals(arg, "--launch-game", StringComparison.OrdinalIgnoreCase));

        if (launchGame)
        {
            var gameWindow = new MainWindow();
            MainWindow = gameWindow;
            gameWindow.Show();
            return;
        }

        try
        {
            ShortcutService.CreateDesktopShortcut();
            var readyWindow = new ShortcutReadyWindow();
            MainWindow = readyWindow;
            readyWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"לא הצלחנו ליצור את קיצור הדרך ״משחק חנוכה״ בשולחן העבודה.\n\n{ex.Message}",
                "הכנת משחק חנוכה",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }
}