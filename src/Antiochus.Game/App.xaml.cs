using System.Threading;
using System.Windows;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private bool _ownsSingleInstanceMutex;

    public static bool IsTestMode { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(
            initiallyOwned: true,
            name: @"Local\ANTIOCHUS-2.0-GAME",
            createdNew: out _ownsSingleInstanceMutex);

        if (!_ownsSingleInstanceMutex)
        {
            MessageBox.Show(
                "משחק ANTIOCHUS 2.0 כבר פועל. עברו לחלון המשחק הפתוח במקום להפעיל עותק נוסף.",
                "המשחק כבר פועל",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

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

        if (!launchGame)
        {
            // Prepare both desktop shortcuts, but never force users through a
            // close-this-window / reopen-the-shortcut hand-off.
            try
            {
                ShortcutService.CreateDesktopShortcut();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "לא הצלחנו ליצור את קיצורי הדרך בשולחן העבודה, אבל אפשר להמשיך ולהפעיל את המשחק כרגיל.\n\n" + ex.Message,
                    "הכנת קיצורי דרך",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        var gameWindow = new MainWindow(IsTestMode);
        MainWindow = gameWindow;
        gameWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_ownsSingleInstanceMutex && _singleInstanceMutex is not null)
        {
            try { _singleInstanceMutex.ReleaseMutex(); }
            catch (ApplicationException) { }
        }

        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        base.OnExit(e);
    }

    private static bool HasArgument(string[] args, string value) =>
        args.Any(arg => string.Equals(arg, value, StringComparison.OrdinalIgnoreCase));

    private void OpenTeamAndPuzzle()
    {
        try
        {
            var teamWindow = new TeamSetupWindow { ShowInTaskbar = true };
            MainWindow = teamWindow;
            var teamResult = teamWindow.ShowDialog();

            if (teamResult == true)
            {
                var puzzleOne = new PuzzleOneWindow { ShowInTaskbar = true };
                MainWindow = puzzleOne;
                if (puzzleOne.ShowDialog() == true || puzzleOne.WasSolved)
                {
                    var puzzleTwo = new PuzzleTwoWindow { ShowInTaskbar = true };
                    MainWindow = puzzleTwo;
                    if (puzzleTwo.ShowDialog() == true || puzzleTwo.WasSolved)
                    {
                        var puzzleThree = new PuzzleThreeWindow { ShowInTaskbar = true };
                        MainWindow = puzzleThree;
                        puzzleThree.ShowDialog();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "המשחק נתקל בתקלה בזמן פתיחת שלב. לא בוצעו שינויים ב-Windows.\n\n" + ex,
                "ANTIOCHUS 2.0 — שגיאה",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            Shutdown();
        }
    }
}
