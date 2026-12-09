using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
    private readonly MissionClockService _missionClock = MissionClockService.Instance;
    private int _hintsRemaining = 3;
    private int _hintsUsed;
    private bool _solved;
    private bool _missionStarted;
    private bool _allowClose;
    private int _developerHintIndex;

    public bool WasSolved => _solved;

    public PuzzleOneWindow()
    {
        InitializeComponent();
        _players = _store.Load().Where(player => player.HasFaceTemplates).ToList();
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
        _missionClock.TimeChanged += MissionClock_TimeChanged;
        _missionClock.TimeExpired += MissionClock_TimeExpired;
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
            _allowClose = true;
            DialogResult = false;
            Close();
            return;
        }
        UpdateClockText();
        StartCinematicEffects();
        AnswerStatus.Text = App.IsTestMode
            ? "מצב בדיקות פעיל — F1 לעזרה, F6 דילוג אימות, F7 רמז חינם, F8 פתרון, F9 +5 דקות, F10 איפוס שעון."
            : "קראו את תדריך המשימה. השעון המשותף של 60 דקות יתחיל עם הפעלת המבצע.";
        VerifyPlayerButton.IsEnabled = false;
        FaceAuthButton.IsEnabled = false;
        PlayerBox.IsEnabled = false;
        PlayerPinBox.IsEnabled = false;
    }

    private void StartMissionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_missionStarted || _players.Count == 0) return;
        if (_missionClock.IsExpired || _missionClock.Remaining <= TimeSpan.Zero)
        {
            _missionStarted = true;
            ShowMissionExpired();
            return;
        }
        _missionStarted = true;
        _missionClock.StartIfNeeded();
        MissionBriefingOverlay.Visibility = Visibility.Collapsed;
        VerifyPlayerButton.IsEnabled = false;
        FaceAuthButton.IsEnabled = true;
        PlayerBox.IsEnabled = true;
        PlayerPinBox.IsEnabled = false;
        AnswerStatus.Text = "השעון התחיל. אמתו את כל חברי הצוות כדי לפתוח את שדה הפענוח.";
        TeamStatus.Text = $"0 מתוך {_players.Count} אומתו — השעון פעיל";
        _ = _sound.PlayAsync("turbine", 0.58);
        _ = _sound.PlayAsync("riser", 0.34);
        TriggerScreenFlash();
        FaceAuthButton.Focus();
    }

    private void PlayerBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_missionStarted) return;
        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = false;
        VerifyPlayerButton.IsEnabled = false;
        TeamStatus.Text = "נבחר משתתף. התחילו באימות פנים; קוד הגיבוי ייפתח רק אם הסריקה תיכשל.";
    }

    private void FaceAuthButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_missionStarted || _missionClock.Remaining <= TimeSpan.Zero || PlayerBox.SelectedItem is not FaceProfile selected) return;
        TeamSetupWindow? authWindow = null;
        bool? result = null;
        try
        {
            authWindow = new TeamSetupWindow(authenticationOnly: true) { Owner = this };
            result = authWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            CrashDiagnostics.Write("MIRROR-01 face-auth dialog", ex);
            try { authWindow?.Close(); } catch { }
        }

        if (result == true && authWindow is not null &&
            string.Equals(authWindow.AuthenticatedNickname, selected.Nickname, StringComparison.OrdinalIgnoreCase))
        {
            PlayerPinBox.Clear();
            PlayerPinBox.IsEnabled = false;
            VerifyPlayerButton.IsEnabled = false;
            MarkPlayerVerified(selected, authWindow.AuthenticatedViaRecoveryCode ? "קוד גיבוי" : "זיהוי פנים");
            return;
        }
        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = true;
        VerifyPlayerButton.IsEnabled = true;
        TeamStatus.Text = result == true && authWindow is not null
            ? $"הפנים זוהו כ־{authWindow.AuthenticatedNickname}, אך נבחר {selected.Nickname}. קוד הגיבוי נפתח עבור המשתתף שנבחר."
            : $"אימות הפנים לא הושלם. קוד הגיבוי נפתח. לוג תקלה: {CrashDiagnostics.LogFilePath}";
        _ = _sound.PlayAsync("glitch", 0.35);
    }

    private void MarkPlayerVerified(FaceProfile player, string method)
    {
        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = false;
        VerifyPlayerButton.IsEnabled = false;
        if (_verified.Add(player.Nickname)) _verifiedLabels.Add("✓  " + player.Nickname + " — אומת באמצעות " + method);
        TeamStatus.Text = $"{_verified.Count} מתוך {_players.Count} אומתו";
        var allVerified = _players.Count > 0 && _verified.Count == _players.Count;
        AnswerBox.IsEnabled = allVerified;
        SubmitButton.IsEnabled = allVerified;
        AnswerStatus.Text = allVerified ? "כל חברי הצוות אומתו. אפשר להגיש את פתרון הצופן." : $"{player.Nickname} אומת. העבירו את המחשב למשתתף הבא.";
        if (allVerified)
        {
            VerifyPlayerButton.IsEnabled = false; FaceAuthButton.IsEnabled = false;
            PlayerBox.IsEnabled = false; PlayerPinBox.IsEnabled = false;
            _ = _sound.PlayAsync("success", 0.62); AnswerBox.Focus();
        }
        else _ = _sound.PlayAsync("confirm", 0.62);
        TriggerScreenFlash();
    }

    private void StartCinematicEffects()
    {
        if (OrbitRingA.RenderTransform is RotateTransform outer)
            outer.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(72)) { RepeatBehavior = RepeatBehavior.Forever });
        if (OrbitRingB.RenderTransform is RotateTransform inner)
            inner.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(360, 0, TimeSpan.FromSeconds(54)) { RepeatBehavior = RepeatBehavior.Forever });
        PulseHalo.BeginAnimation(OpacityProperty, new DoubleAnimation(0.06, 0.22, TimeSpan.FromSeconds(3.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
    }

    private void TriggerScreenFlash(bool isError = false)
    {
        ScreenFlash.Background = new SolidColorBrush(isError ? Color.FromArgb(150, 255, 55, 75) : Color.FromArgb(170, 111, 255, 218));
        ScreenFlash.BeginAnimation(OpacityProperty, new DoubleAnimation(0.72, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    }

    private void VerifyPlayerButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_missionStarted || _missionClock.Remaining <= TimeSpan.Zero) return;
        if (PlayerBox.SelectedItem is not FaceProfile player) return;
        if (!PlayerPinBox.IsEnabled)
        {
            TeamStatus.Text = "קוד הגיבוי נעול. קודם נסו אימות פנים.";
            return;
        }
        if (!FaceProfilePin.Verify(PlayerPinBox.Password, player))
        {
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
            TeamStatus.Text = "קוד שגוי — נגרעו 30 שניות. בדקו שהקוד שייך למשתתף שנבחר.";
            PlayerPinBox.Clear();
            PlayerPinBox.Focus();
            return;
        }
        PlayerPinBox.Clear();
        MarkPlayerVerified(player, "קוד גיבוי");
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
            CompletePuzzle();
        }
        else
        {
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
            AnswerStatus.Text = "הפענוח נדחה. נגרעו 30 שניות — בדקו שוב את צופן המראה.";
            _ = _sound.PlayAsync("glitch", 0.55);
            TriggerScreenFlash(isError: true);
            AnswerBox.Clear();
            UpdateClockText();
        }
    }

    private void CompletePuzzle()
    {
        if (_solved)
            return;
        if (_missionClock.Remaining <= TimeSpan.Zero)
        {
            ShowMissionExpired();
            return;
        }

        _solved = true;
        _candles[0] = new CandleViewModel { Label = "01", IsLit = true };
        CandleStatus.Text = "1 / 8 נרות שוחררו  ·  השמש דולק";
        AnswerStatus.Text = "הפענוח הצליח. חותם השמש SUN-SEAL-01 נשמר.";
        _ = _sound.PlayAsync("reveal", 0.62);
        _ = _sound.PlayAsync("success", 0.82);
        TriggerScreenFlash();
        SolvedOverlay.Visibility = Visibility.Visible;
        SolvedOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(650)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    }

    private void EnsureTestMissionStarted(bool verifyEveryone)
    {
        if (!App.IsTestMode)
            return;

        if (!_missionStarted)
            StartMissionButton_Click(this, new RoutedEventArgs());

        if (!verifyEveryone)
            return;

        foreach (var player in _players)
        {
            if (_verified.Add(player.Nickname))
                _verifiedLabels.Add("✓  " + player.Nickname + " — אומת (מצב בדיקות)");
        }

        var allVerified = _players.Count > 0 && _verified.Count == _players.Count;
        AnswerBox.IsEnabled = allVerified;
        SubmitButton.IsEnabled = allVerified;
        VerifyPlayerButton.IsEnabled = false;
        PlayerBox.IsEnabled = false;
        PlayerPinBox.IsEnabled = false;
        TeamStatus.Text = $"{_verified.Count} מתוך {_players.Count} אומתו — מצב בדיקות";
        AnswerStatus.Text = "מצב בדיקות: אימות כל חברי הצוות דולג. אפשר לבדוק את החידה.";
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_solved)
            {
                _allowClose = true;
                DialogResult = true;
            }
            else
            {
                Close();
            }
            e.Handled = true;
            return;
        }

        if (!App.IsTestMode)
            return;

        switch (e.Key)
        {
            case Key.F1:
                MessageBox.Show(this,
                    "קיצורי בדיקה של MIRROR-01:\nF6 — דילוג על אימות כל חברי הצוות\nF7 — הצגת הרמז הבא ללא קנס זמן\nF8 — סימון החידה כפתורה והדלקת הנר הראשון\nF9 — הוספת 5 דקות\nF10 — איפוס השעון ל־60:00\n",
                    "ANTIOCHUS 2.0 — מצב בדיקות",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                break;

            case Key.F6:
                EnsureTestMissionStarted(verifyEveryone: true);
                break;

            case Key.F7:
                EnsureTestMissionStarted(verifyEveryone: false);
                RevealHint(developerOverride: true);
                break;

            case Key.F8:
                EnsureTestMissionStarted(verifyEveryone: true);
                CompletePuzzle();
                break;

            case Key.F9:
                _missionClock.AddTimeForTesting(TimeSpan.FromMinutes(5));
                TimeoutOverlay.Visibility = Visibility.Collapsed;
                UpdateClockText();
                AnswerStatus.Text = "מצב בדיקות: נוספו 5 דקות לשעון.";
                break;

            case Key.F10:
                _missionClock.ResetForTesting();
                TimeoutOverlay.Visibility = Visibility.Collapsed;
                _missionClock.StartIfNeeded();
                UpdateClockText();
                AnswerStatus.Text = "מצב בדיקות: השעון אופס ל־60:00.";
                break;

            default:
                return;
        }

        e.Handled = true;
    }

    private void AnswerBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SubmitButton.IsEnabled) SubmitButton_Click(sender, e);
    }

    private void HintButton_Click(object sender, RoutedEventArgs e) =>
        RevealHint(developerOverride: false);

    private void RevealHint(bool developerOverride)
    {
        if (!_missionStarted || _solved || _missionClock.Remaining <= TimeSpan.Zero)
            return;

        if (!developerOverride && _hintsRemaining <= 0)
            return;

        int hintIndex;
        if (developerOverride)
        {
            _developerHintIndex = Math.Min(_developerHintIndex + 1, 3);
            hintIndex = _developerHintIndex;
        }
        else
        {
            _hintsRemaining--;
            _hintsUsed++;
            hintIndex = Math.Min(_hintsUsed, 3);
            _missionClock.ApplyPenalty(TimeSpan.FromMinutes(2));
        }

        var hint = hintIndex switch
        {
            1 => "רמז 1: בצופן אתב״ש, כל אות מוחלפת באות שמולה באלף־בית.",
            2 => "רמז 2: א׳ מול ת׳, ב׳ מול ש׳, ג׳ מול ר׳.",
            _ => "רמז 3: החליפו את ב׳ בש׳ ואת י׳ במ׳ — ואז קראו את התוצאה."
        };

        HintStatus.Text = developerOverride
            ? hint + "  ·  DEV / ללא קנס זמן"
            : hint + $"  ·  נותרו {_hintsRemaining}";
        HintButton.Content = _hintsRemaining > 0 ? "רמז נוסף  ·  ‎−2 דקות" : "לא נותרו רמזים";
        HintButton.IsEnabled = _hintsRemaining > 0;
        _ = _sound.PlayAsync("confirm", 0.42);
        AnswerStatus.Text = developerOverride
            ? "מצב בדיקות: הרמז נפתח ללא שינוי בזמן."
            : "רמז נפתח. הזמן עודכן בהתאם.";
        UpdateClockText();
    }

    private void MissionClock_TimeChanged(object? sender, EventArgs e) => UpdateClockText();

    private void MissionClock_TimeExpired(object? sender, EventArgs e)
    {
        if (!_solved)
            ShowMissionExpired();
    }

    private void ShowMissionExpired()
    {
        TimeoutOverlay.Visibility = Visibility.Visible;
        AnswerBox.IsEnabled = false;
        SubmitButton.IsEnabled = false;
        VerifyPlayerButton.IsEnabled = false;
        FaceAuthButton.IsEnabled = false;
        PlayerBox.IsEnabled = false;
        AnswerStatus.Text = "זמן המבצע אזל. המחשב ננעל — קראו למפעיל.";
        UpdateClockText();
    }

    private void UpdateClockText()
    {
        var remaining = _missionClock.Remaining;
        var totalSeconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
        TimerText.Text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
        TimerText.Foreground = remaining.TotalMinutes <= 5
            ? new SolidColorBrush(Color.FromRgb(255, 105, 117))
            : remaining.TotalMinutes <= 10
                ? new SolidColorBrush(Color.FromRgb(255, 190, 105))
                : new SolidColorBrush(Color.FromRgb(255, 213, 139));
    }

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());

    private void ExitMissionButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || _solved || _missionClock.Remaining <= TimeSpan.Zero)
            return;

        var answer = MessageBox.Show(this,
            "היציאה תחזיר למסך הראשי. השעון ימשיך לרדת, וההתקדמות בחידה הזאת תתחיל מחדש כשתפתחו אותה שוב. לצאת?",
            "יציאה מ-MIRROR-01", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
            e.Cancel = true;
        else
            _allowClose = true;
    }

    private void ContinueButton_Click(object sender, RoutedEventArgs e)
    {
        _allowClose = true;
        DialogResult = _solved;
        Close();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _missionClock.TimeChanged -= MissionClock_TimeChanged;
        _missionClock.TimeExpired -= MissionClock_TimeExpired;
        _sound.Dispose();
    }
}