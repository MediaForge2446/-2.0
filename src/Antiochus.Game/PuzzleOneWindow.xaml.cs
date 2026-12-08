using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public sealed class CandleViewModel
{
    public string Label { get; init; } = "";
    public bool IsLit { get; init; }
    public Visibility FlameVisibility => IsLit ? Visibility.Visible : Visibility.Collapsed;
    public Brush WaxBrush { get; init; } = new LinearGradientBrush(Color.FromRgb(255,238,194), Color.FromRgb(181,143,91), 0);
}

public partial class PuzzleOneWindow : Window
{
    private readonly FaceProfileStore _store = new();
    private readonly SoundService _sound = new();
    private readonly List<FaceProfile> _players;
    private readonly HashSet<string> _verified = new(StringComparer.OrdinalIgnoreCase);
    private readonly ObservableCollection<string> _verifiedLabels = [];
    private readonly ObservableCollection<CandleViewModel> _candles = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private TimeSpan _remaining = TimeSpan.FromMinutes(60);
    private int _hintsRemaining = 3;
    private int _hintsUsed;
    private bool _solved;
    private bool _missionStarted;

    public PuzzleOneWindow()
    {
        InitializeComponent();
        _players = _store.Load().Where(player => player.IsReady).ToList();
        VerifiedList.ItemsSource = _verifiedLabels;
        HanukkiahItems.ItemsSource = _candles;
        for (var i = 0; i < 8; i++)
            _candles.Add(new CandleViewModel { Label = (i + 1).ToString("00"), IsLit = false });
        _candles.Add(new CandleViewModel
        {
            Label = "שמש",
            IsLit = true,
            WaxBrush = new LinearGradientBrush(Color.FromRgb(255,226,145), Color.FromRgb(174,117,55), 0)
        });
        PlayerBox.ItemsSource = _players;
        if (_players.Count > 0) PlayerBox.SelectedIndex = 0;
        _clock.Tick += Clock_Tick;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        TeamStatus.Text = $"0 מתוך {_players.Count} אומתו";
        if (_players.Count == 0)
        {
            TeamStatus.Text = "לא נמצאו פרופילים תקינים. חזרו לרישום הצוות.";
            VerifyPlayerButton.IsEnabled = false;
            PlayerBox.IsEnabled = false;
            PlayerPinBox.IsEnabled = false;
            AnswerStatus.Text = "נדרש צוות רשום לפני תחילת המשימה.";
            MissionBriefingOverlay.Visibility = Visibility.Collapsed;
            MessageBox.Show("לא נמצאו משתתפים רשומים. חזרו למסך הכרת הצוות ורשמו את חברי הקבוצה.", "ANTIOCHUS 2.0", MessageBoxButton.OK, MessageBoxImage.Warning);
            Close();
            return;
        }
        UpdateClockText();
        AnswerStatus.Text = "קראו את תדריך המשימה ולחצו על הפעלת המבצע כדי להתחיל את השעון.";
        VerifyPlayerButton.IsEnabled = false;
        PlayerBox.IsEnabled = false;
        PlayerPinBox.IsEnabled = false;
    }

    private void StartMissionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_missionStarted || _players.Count == 0) return;
        _missionStarted = true;
        MissionBriefingOverlay.Visibility = Visibility.Collapsed;
        VerifyPlayerButton.IsEnabled = true;
        PlayerBox.IsEnabled = true;
        PlayerPinBox.IsEnabled = true;
        AnswerStatus.Text = "השעון התחיל. אמתו את כל חברי הצוות כדי לפתוח את שדה הפענוח.";
        TeamStatus.Text = $"0 מתוך {_players.Count} אומתו — השעון פעיל";
        _clock.Start();
        _ = _sound.PlayAsync("turbine", 0.48);
        PlayerPinBox.Focus();
    }

    private void VerifyPlayerButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_missionStarted || _remaining <= TimeSpan.Zero) return;
        if (PlayerBox.SelectedItem is not FaceProfile player) return;
        if (!FaceProfilePin.Verify(PlayerPinBox.Password, player))
        {
            TeamStatus.Text = "הקוד אינו תואם לפרופיל שנבחר.";
            PlayerPinBox.Clear();
            PlayerPinBox.Focus();
            return;
        }
        if (_verified.Add(player.Nickname))
            _verifiedLabels.Add("✓  " + player.Nickname + " — אומת");
        PlayerPinBox.Clear();
        TeamStatus.Text = $"{_verified.Count} מתוך {_players.Count} אומתו";
        var allVerified = _players.Count > 0 && _verified.Count == _players.Count;
        AnswerBox.IsEnabled = allVerified;
        SubmitButton.IsEnabled = allVerified;
        AnswerStatus.Text = allVerified
            ? "כל חברי הצוות אומתו. אפשר להגיש את פתרון הצופן."
            : "האימות הושלם למשתתף זה. העבירו את המקלדת למשתתף הבא.";
        if (allVerified)
        {
            VerifyPlayerButton.IsEnabled = false;
            PlayerBox.IsEnabled = false;
            PlayerPinBox.IsEnabled = false;
            _ = _sound.PlayAsync("confirm", 0.62);
            AnswerBox.Focus();
        }
    }

    private void SubmitButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_missionStarted || _verified.Count != _players.Count || _players.Count == 0)
        {
            AnswerStatus.Text = "לפני הגשת תשובה יש לאמת את כל חברי הצוות.";
            return;
        }
        var answer = Normalize(AnswerBox.Text);
        if (answer is "שמש" or "השמש")
        {
            _solved = true;
            _clock.Stop();
            _candles[0] = new CandleViewModel { Label = "01", IsLit = true };
            CandleStatus.Text = "1 / 8 נרות שוחררו  ·  השמש דולק";
            AnswerStatus.Text = "הפענוח הצליח. חותם המפתח הראשון נשמר.";
            _ = _sound.PlayAsync("success", 0.78);
            SolvedOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            _remaining = _remaining > TimeSpan.FromSeconds(30) ? _remaining - TimeSpan.FromSeconds(30) : TimeSpan.Zero;
            AnswerStatus.Text = "הפענוח נדחה. נגרעו 30 שניות — בדקו שוב את צופן המראה.";
            _ = _sound.PlayAsync("glitch", 0.35);
            AnswerBox.Clear();
            UpdateClockText();
        }
    }

    private void AnswerBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SubmitButton.IsEnabled) SubmitButton_Click(sender, e);
    }

    private void HintButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_missionStarted || _solved || _remaining <= TimeSpan.Zero || _hintsRemaining <= 0) return;
        _hintsRemaining--;
        _hintsUsed++;
        _remaining = _remaining > TimeSpan.FromMinutes(2) ? _remaining - TimeSpan.FromMinutes(2) : TimeSpan.Zero;
        var hint = _hintsUsed switch
        {
            1 => "רמז 1: בצופן אתב״ש, כל אות מוחלפת באות שמולה באלף־בית.",
            2 => "רמז 2: א׳ מול ת׳, ב׳ מול ש׳, ג׳ מול ר׳.",
            _ => "רמז 3: החליפו את ב׳ בש׳ ואת י׳ במ׳ — ואז קראו את התוצאה."
        };
        HintStatus.Text = hint + $"  ·  נותרו {_hintsRemaining}";
        HintButton.Content = _hintsRemaining > 0 ? "רמז נוסף  ·  ‎−2 דקות" : "לא נותרו רמזים";
        HintButton.IsEnabled = _hintsRemaining > 0;
        _ = _sound.PlayAsync("confirm", 0.42);
        AnswerStatus.Text = "רמז נפתח. הזמן עודכן בהתאם.";
        UpdateClockText();
    }

    private void Clock_Tick(object? sender, EventArgs e)
    {
        if (!_missionStarted || _solved) return;
        if (_remaining > TimeSpan.Zero) _remaining -= TimeSpan.FromSeconds(1);
        UpdateClockText();
        if (_remaining <= TimeSpan.Zero)
        {
            _clock.Stop();
            TimeoutOverlay.Visibility = Visibility.Visible;
            AnswerBox.IsEnabled = false;
            SubmitButton.IsEnabled = false;
            VerifyPlayerButton.IsEnabled = false;
        }
    }

    private void UpdateClockText()
    {
        var totalSeconds = Math.Max(0, (int)Math.Ceiling(_remaining.TotalSeconds));
        TimerText.Text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
        TimerText.Foreground = _remaining.TotalMinutes <= 5
            ? new SolidColorBrush(Color.FromRgb(255, 105, 117))
            : _remaining.TotalMinutes <= 10
                ? new SolidColorBrush(Color.FromRgb(255, 190, 105))
                : new SolidColorBrush(Color.FromRgb(255, 213, 139));
    }

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());

    private void ContinueButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = _solved;
        Close();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _clock.Stop();
        _sound.Dispose();
    }
}