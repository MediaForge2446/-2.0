using System.Windows;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class App : Application
{
    public static bool IsTestMode { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;

        var launchGame = HasArgument(e.Args, "--launch-game");
        IsTestMode = HasArgument(e.Args, "--test-mode");
        var openTeam = HasArgument(e.Args, "--open-team");

        if (launchGame && openTeam)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            OpenTeamAndPuzzle();
            return;
        }

        if (launchGame)
        {
            var gameWindow = new MainWindow(IsTestMode);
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

    private static bool HasArgument(string[] args, string value) =>
        args.Any(arg => string.Equals(arg, value, StringComparison.OrdinalIgnoreCase));

    private void OpenTeamAndPuzzle()
    {
        var teamWindow = new TeamSetupWindow();
        MainWindow = teamWindow;
        var teamResult = teamWindow.ShowDialog();

        if (teamResult == true)
        {
            var puzzleOne = new PuzzleOneWindow();
            MainWindow = puzzleOne;
            if (puzzleOne.ShowDialog() == true)
            {
                var puzzleTwo = new PuzzleTwoWindow();
                MainWindow = puzzleTwo;
                if (puzzleTwo.ShowDialog() == true)
                {
                    var puzzleThree = new PuzzleThreeWindow();
                    MainWindow = puzzleThree;
                    puzzleThree.ShowDialog();
                }
            }
        }

        Shutdown();
    }
}