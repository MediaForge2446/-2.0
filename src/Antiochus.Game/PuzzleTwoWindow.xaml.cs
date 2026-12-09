using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Antiochus.Game.Services;
using QRCoder;

namespace Antiochus.Game;

public partial class PuzzleTwoWindow : Window
{
    private const string AlphaToken = "A7K9Q2";
    private const string BetaToken = "M4R8X1";
    private readonly FaceProfileStore _store = new();
    private readonly SoundService _sound = new();
    private readonly List<FaceProfile> _players;
    private readonly HashSet<string> _verified = new(StringComparer.OrdinalIgnoreCase);
    private readonly ObservableCollection<string> _verifiedLabels = [];
    private readonly MissionClockService _missionClock = MissionClockService.Instance;
    private readonly string[] _huntClues =
    [
        "אני שומר על החלב ועל הירקות קרים גם ביום חם. חפשו ליד הדלת שלי.",
        "כאן המעילים מחכים להרפתקה הבאה, תלויים בשורה ומוכנים לצאת.",
        "כאן הנעליים מסתדרות לפני כל יציאה למסע. בדקו ליד הכניסה.",
        "כאן יושבים לנוח אחרי מסע ארוך. חפשו בין הכריות."
    ];
    private int _huntIndex;
    private bool _missionStarted;
    private bool _solved;
    private bool _backupMode;
    private bool _teamComplete;
    private bool _allowClose;

    public bool WasSolved => _solved;

    public PuzzleTwoWindow()
    {
        InitializeComponent();
        _players = _store.Load().Where(player => player.HasFaceTemplates).ToList();
        PlayerBox.ItemsSource = _players;
        if (_players.Count > 0) PlayerBox.SelectedIndex = 0;
        VerifiedList.ItemsSource = _verifiedLabels;
        _missionClock.TimeChanged += MissionClock_TimeChanged;
        _missionClock.TimeExpired += MissionClock_TimeExpired;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_players.Count == 0)
        {
            MessageBox.Show(this, "לא נמצאו פרופילי פנים תקינים. חזרו להכרת הצוות ורשמו את המשתתפים.", "ANTIOCHUS 2.0", MessageBoxButton.OK, MessageBoxImage.Warning);
            _allowClose = true;
            DialogResult = false;
            Close();
            return;
        }

        try
        {
            AlphaQrImage.Source = CreateQrBitmap("ANTIOCHUS 2.0 | ARCHIVE-02 | CHANNEL ALPHA | CIPHERTEXT: VKHOI | TOKEN: A7K9Q2");
            BetaQrImage.Source = CreateQrBitmap("ANTIOCHUS 2.0 | ARCHIVE-02 | CHANNEL BRAVO | KEY: CAESAR SHIFT 3 BACK | TOKEN: M4R8X1");
        }
        catch (Exception ex)
        {
            QrStatus.Text = "לא ניתן ליצור קודי QR: " + ex.Message;
            QrStatus.Foreground = Brushes.Salmon;
        }

        TeamStatus.Text = $"0 מתוך {_players.Count} אומתו";
        UpdateRemainingTime();
        MissionStatusText.Text = "ממתין לאימות כל חברי הצוות";
        FaceAuthButton.IsEnabled = true;
        PlayerPinBox.IsEnabled = false;
        BackupButton.IsEnabled = false;
        ContinueAfterTeamButton.IsEnabled = false;
        if (_missionClock.IsExpired || _missionClock.Remaining <= TimeSpan.Zero) ShowMissionExpired();
    }

    private static BitmapImage CreateQrBitmap(string payload)
    {
        var bytes = PngByteQRCodeHelper.GetQRCode(payload, QRCodeGenerator.ECCLevel.H, 12);
        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void PlayerBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_teamComplete) return;
        _backupMode = false;
        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = false;
        BackupButton.IsEnabled = false;
        BackupButton.Content = "קוד גיבוי — רק אם זיהוי הפנים נכשל";
        TeamStatus.Text = "נבחר משתתף. התחילו באימות פנים; קוד הגיבוי ייפתח רק אם הסריקה תיכשל.";
    }

    private void FaceAuthButton_Click(object sender, RoutedEventArgs e)
    {
        if (_missionClock.Remaining <= TimeSpan.Zero || PlayerBox.SelectedItem is not FaceProfile selected) return;
        TeamSetupWindow? authWindow = null;
        bool? result = null;
        try
        {
            authWindow = new TeamSetupWindow(authenticationOnly: true) { Owner = this };
            result = authWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            CrashDiagnostics.Write("ARCHIVE-02 face-auth dialog", ex);
            try { authWindow?.Close(); } catch { }
        }

        if (result == true && authWindow is not null &&
            string.Equals(authWindow.AuthenticatedNickname, selected.Nickname, StringComparison.OrdinalIgnoreCase))
        {
            _backupMode = false;
            PlayerPinBox.Clear();
            PlayerPinBox.IsEnabled = false;
            BackupButton.Content = "קוד גיבוי — רק אם זיהוי הפנים נכשל";
            MarkPlayerVerified(selected, authWindow.AuthenticatedViaRecoveryCode ? "קוד גיבוי" : "זיהוי פנים");
            return;
        }

        _backupMode = true;
        PlayerPinBox.IsEnabled = true;
        BackupButton.IsEnabled = true;
        PlayerPinBox.Clear();
        PlayerPinBox.Focus();
        TeamStatus.Text = result == true && authWindow is not null
            ? $"הפנים זוהו כ־{authWindow.AuthenticatedNickname}, אך נבחר {selected.Nickname}. קוד גיבוי זמין למשתתף שנבחר."
            : $"אימות הפנים לא הושלם. קוד הגיבוי נפתח. לוג תקלה: {CrashDiagnostics.LogFilePath}";
        BackupButton.Content = "אימות באמצעות קוד גיבוי";
        _ = _sound.PlayAsync("glitch", 0.38);
    }

    private void BackupButton_Click(object sender, RoutedEventArgs e)
    {
        if (PlayerBox.SelectedItem is not FaceProfile selected) return;
        if (!_backupMode)
        {
            _backupMode = true;
            PlayerPinBox.IsEnabled = true;
            PlayerPinBox.Focus();
            TeamStatus.Text = "קוד גיבוי נפתח כי הזיהוי נכשל. הזינו את הקוד של המשתתף שנבחר.";
            BackupButton.Content = "אימות באמצעות קוד גיבוי";
            return;
        }

        if (!FaceProfilePin.Verify(PlayerPinBox.Password, selected))
        {
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
            TeamStatus.Text = "קוד גיבוי שגוי — נגרעו 30 שניות. נסו שוב או סרקו את הפנים מחדש.";
            PlayerPinBox.Clear();
            PlayerPinBox.Focus();
            return;
        }

        PlayerPinBox.Clear();
        _backupMode = false;
        PlayerPinBox.IsEnabled = false;
        BackupButton.Content = "קוד גיבוי — רק אם זיהוי הפנים נכשל";
        MarkPlayerVerified(selected, "קוד גיבוי");
    }

    private void MarkPlayerVerified(FaceProfile player, string method)
    {
        if (_verified.Add(player.Nickname))
            _verifiedLabels.Add("✓  " + player.Nickname + " — " + method);

        TeamStatus.Text = $"{_verified.Count} מתוך {_players.Count} אומתו";
        _teamComplete = _players.Count > 0 && _verified.Count == _players.Count;
        ContinueAfterTeamButton.IsEnabled = _teamComplete;
        FaceAuthButton.IsEnabled = !_teamComplete;
        PlayerBox.IsEnabled = !_teamComplete;
        BackupButton.IsEnabled = _backupMode && !_teamComplete;
        MissionStatusText.Text = _teamComplete ? "כל חברי הצוות אומתו — הארכיון מוכן" : $"{player.Nickname} אומת. העבירו את המחשב למשתתף הבא.";
        TriggerFlash();
        _ = _sound.PlayAsync(_teamComplete ? "success" : "confirm", 0.58);
    }

    private void ContinueAfterTeamButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_teamComplete) return;
        TeamGateOverlay.Visibility = Visibility.Collapsed;
        BriefingOverlay.Visibility = Visibility.Visible;
        _ = _sound.PlayAsync("riser", 0.42);
    }

    private void BeginArchiveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_teamComplete || _missionStarted) return;
        if (_missionClock.IsExpired || _missionClock.Remaining <= TimeSpan.Zero) { ShowMissionExpired(); return; }
        _missionClock.StartIfNeeded();
        _missionStarted = true;
        BriefingOverlay.Visibility = Visibility.Collapsed;
        TimelinePanel.Visibility = Visibility.Visible;
        SetActiveStep(1);
        MissionStatusText.Text = "ARCHIVE-02 ACTIVE  /  שחזור ציר זמן";
        _ = _sound.PlayAsync("turbine", 0.48);
        _ = _sound.PlayAsync("riser", 0.28);
        AnimatePanel(TimelinePanel);
    }

    private void CheckTimelineButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_missionStarted) return;
        var answer = new string(TimelineAnswerBox.Text.Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray());
        if (answer == "BDCA")
        {
            TimelineStatus.Text = "ציר הזמן אומת. ערוץ השידור נפתח.";
            TimelineStatus.Foreground = new SolidColorBrush(Color.FromRgb(139, 230, 210));
            _ = _sound.PlayAsync("success", 0.62);
            TriggerFlash();
            ShowPanel(QrPanel);
            SetActiveStep(2);
            MissionStatusText.Text = "DUAL CHANNEL OPEN  /  סרקו בשני הטלפונים";
            AnimatePanel(QrPanel);
        }
        else
        {
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
            TimelineStatus.Text = "הסדר אינו תואם למסמכי הארכיון. נגרעו 30 שניות. בדקו מחדש את הרצף.";
            TimelineStatus.Foreground = Brushes.Salmon;
            _ = _sound.PlayAsync("glitch", 0.45);
            TriggerFlash(true);
        }
    }

    private void ValidateScanButton_Click(object sender, RoutedEventArgs e)
    {
        var alpha = NormalizeToken(AlphaTokenBox.Text);
        var beta = NormalizeToken(BetaTokenBox.Text);
        if (alpha != AlphaToken || beta != BetaToken)
        {
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
            QrStatus.Text = "אסימון שגוי — נגרעו 30 שניות. ודאו שכל טלפון סרק QR אחר.";
            QrStatus.Foreground = Brushes.Salmon;
            _ = _sound.PlayAsync("glitch", 0.44);
            TriggerFlash(true);
            return;
        }

        CipherPanel.Visibility = Visibility.Visible;
        QrStatus.Text = "שני הערוצים אוחדו. ההודעה המוצפנת נחשפה.";
        QrStatus.Foreground = new SolidColorBrush(Color.FromRgb(139, 230, 210));
        _ = _sound.PlayAsync("reveal", 0.52);
        AnimatePanel(CipherPanel);
        CipherPanel.BringIntoView();
    }

    private void CheckDecodedWordButton_Click(object sender, RoutedEventArgs e)
    {
        var answer = NormalizeWord(DecodedWordBox.Text);
        if (answer is "SHELF" or "מדף" or "ספרים" or "מדףספרים")
        {
            QrStatus.Text = "הפענוח אומת. אות נוסף נחשף במערכת הארכיון.";
            QrStatus.Foreground = new SolidColorBrush(Color.FromRgb(139, 230, 210));
            ShowPanel(HuntPanel);
            SetActiveStep(3);
            UpdateHuntClue();
            MissionStatusText.Text = "FIELD RECOVERY  /  ארבעה ממצאים ברחבי הבית";
            _ = _sound.PlayAsync("restore", 0.58);
            TriggerFlash();
            AnimatePanel(HuntPanel);
        }
        else
        {
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
            QrStatus.Text = "הפענוח לא אומת — נגרעו 30 שניות. בדקו שוב את הקשר בין המפתח להודעה.";
            QrStatus.Foreground = Brushes.Salmon;
            _ = _sound.PlayAsync("glitch", 0.4);
            TriggerFlash(true);
        }
    }

    private void FoundItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (_huntIndex >= _huntClues.Length) return;
        _huntIndex++;
        if (_huntIndex < _huntClues.Length)
        {
            UpdateHuntClue();
            _ = _sound.PlayAsync("confirm", 0.56);
            return;
        }

        HuntStepNumber.Text = "04";
        HuntLocationClue.Text = "כל ארבעת הממצאים נאספו. החומרים הדרושים לשחזור נמצאים כעת בידיכם. פתחו את מנגנון הקוד.";
        HuntProgressText.Text = "4 מתוך 4 ממצאים נאספו";
        FoundItemButton.Content = "פתחו את מנגנון הקוד";
        FoundItemButton.Click -= FoundItemButton_Click;
        FoundItemButton.Click += (_, _) =>
        {
            ShowPanel(FinalPanel);
            SetActiveStep(4);
            MissionStatusText.Text = "FINAL LEDGER  /  ממתין לקוד הגנזך";
            AnimatePanel(FinalPanel);
            _ = _sound.PlayAsync("riser", 0.52);
        };
        _ = _sound.PlayAsync("success", 0.62);
        TriggerFlash();
    }

    private void UpdateHuntClue()
    {
        HuntStepNumber.Text = (_huntIndex + 1).ToString("00");
        HuntLocationClue.Text = _huntClues[_huntIndex];
        HuntProgressText.Text = $"נמצאו {_huntIndex} מתוך 4 ממצאים";
        FoundItemButton.Content = "מצאנו את הממצא — המשך";
    }

    private void SubmitFinalCodeButton_Click(object sender, RoutedEventArgs e)
    {
        var code = new string(FinalCodeBox.Text.Where(char.IsDigit).ToArray());
        if (code == "6492")
        {
            CompletePuzzle();
            return;
        }

        _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
        FinalCodeStatus.Text = "החותם דחה את הרצף — נגרעו 30 שניות. בדקו שוב את הקשרים בין ארבעת הממצאים.";
        FinalCodeStatus.Foreground = Brushes.Salmon;
        FinalCodeBox.Clear();
        _ = _sound.PlayAsync("glitch", 0.55);
        TriggerFlash(true);
    }

    private void CompletePuzzle()
    {
        if (_solved) return;
        if (_missionClock.Remaining <= TimeSpan.Zero)
        {
            ShowMissionExpired();
            return;
        }
        _solved = true;
        FinalCodeStatus.Text = "חותם הגנזך שוחרר. ARCHIVE-SEAL-02 נשמר.";
        MissionStatusText.Text = "ARCHIVE RESTORED  /  SEAL-02 ACQUIRED";
        _ = _sound.PlayAsync("reveal", 0.66);
        _ = _sound.PlayAsync("success", 0.84);
        TriggerFlash();
        SolvedOverlay.Visibility = Visibility.Visible;
        SolvedOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(650))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void MissionClock_TimeChanged(object? sender, EventArgs e) => UpdateRemainingTime();

    private void MissionClock_TimeExpired(object? sender, EventArgs e)
    {
        if (!_solved)
            ShowMissionExpired();
    }

    private void UpdateRemainingTime()
    {
        var seconds = Math.Max(0, (int)Math.Ceiling(_missionClock.Remaining.TotalSeconds));
        MissionRemainingText.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        MissionRemainingText.Foreground = seconds <= 300
            ? Brushes.Salmon
            : new SolidColorBrush(Color.FromRgb(243, 209, 143));
    }

    private void ShowMissionExpired()
    {
        MissionExpiredOverlay.Visibility = Visibility.Visible;
        MissionStatusText.Text = "OPERATION TIME EXPIRED / SYSTEM LOCKED";
        TimelineAnswerBox.IsEnabled = false;
        AlphaTokenBox.IsEnabled = false;
        BetaTokenBox.IsEnabled = false;
        DecodedWordBox.IsEnabled = false;
        FinalCodeBox.IsEnabled = false;
        _ = _sound.PlayAsync("impact", 0.62);
    }

    private void ExitMissionButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || _solved || _missionClock.Remaining <= TimeSpan.Zero)
            return;

        var answer = MessageBox.Show(this,
            "היציאה תחזיר למסך הראשי. השעון ימשיך לרדת, וההתקדמות ב-ARCHIVE-02 תתחיל מחדש כשתפתחו אותה שוב. לצאת?",
            "יציאה מ-ARCHIVE-02", MessageBoxButton.YesNo, MessageBoxImage.Warning);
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

    private void SetActiveStep(int step)
    {
        var borders = new[] { StepOneBorder, StepTwoBorder, StepThreeBorder, StepFourBorder };
        for (var i = 0; i < borders.Length; i++)
        {
            var active = i == step - 1;
            var complete = i < step - 1;
            borders[i].Background = new SolidColorBrush(Color.FromRgb(
                complete ? (byte)24 : active ? (byte)39 : (byte)20,
                complete ? (byte)67 : active ? (byte)75 : (byte)38,
                complete ? (byte)62 : active ? (byte)92 : (byte)58));
            borders[i].BorderBrush = new SolidColorBrush(complete || active
                ? Color.FromRgb(139, 230, 210)
                : Color.FromRgb(53, 78, 104));
        }
    }

    private void ShowPanel(FrameworkElement panel)
    {
        TimelinePanel.Visibility = Visibility.Collapsed;
        QrPanel.Visibility = Visibility.Collapsed;
        HuntPanel.Visibility = Visibility.Collapsed;
        FinalPanel.Visibility = Visibility.Collapsed;
        panel.Visibility = Visibility.Visible;
    }

    private void ShowPanelInternal(FrameworkElement panel) => ShowPanel(panel);

    private static void AnimatePanel(UIElement panel)
    {
        panel.Opacity = 0;
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void TriggerFlash(bool isError = false)
    {
        ScreenFlash.Background = new SolidColorBrush(isError
            ? Color.FromArgb(145, 255, 62, 83)
            : Color.FromArgb(160, 139, 230, 210));
        ScreenFlash.BeginAnimation(OpacityProperty, new DoubleAnimation(0.72, 0, TimeSpan.FromMilliseconds(520))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private static string NormalizeToken(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string NormalizeWord(string value) =>
        new(value.Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray());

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
        if (!App.IsTestMode) return;
        if (e.Key == Key.F1)
        {
            MessageBox.Show(this,
                "קיצורי בדיקה של ARCHIVE-02:\nF6 — דילוג על אימות צוות\nF7 — מעבר לשלב הבא\nF8 — פתרון מלא של המשימה",
                "ANTIOCHUS 2.0 — TEST MODE", MessageBoxButton.OK, MessageBoxImage.Information);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F6)
        {
            foreach (var player in _players) MarkPlayerVerified(player, "מצב בדיקות");
            if (_teamComplete)
            {
                TeamGateOverlay.Visibility = Visibility.Collapsed;
                BriefingOverlay.Visibility = Visibility.Visible;
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F7)
        {
            if (!_missionStarted)
            {
                _teamComplete = true;
                BeginArchiveButton_Click(this, new RoutedEventArgs());
            }

            if (TimelinePanel.Visibility == Visibility.Visible)
            {
                TimelineAnswerBox.Text = "BDCA";
                CheckTimelineButton_Click(this, new RoutedEventArgs());
            }
            else if (QrPanel.Visibility == Visibility.Visible && CipherPanel.Visibility != Visibility.Visible)
            {
                AlphaTokenBox.Text = AlphaToken;
                BetaTokenBox.Text = BetaToken;
                ValidateScanButton_Click(this, new RoutedEventArgs());
            }
            else if (CipherPanel.Visibility == Visibility.Visible)
            {
                DecodedWordBox.Text = "SHELF";
                CheckDecodedWordButton_Click(this, new RoutedEventArgs());
            }
            else if (HuntPanel.Visibility == Visibility.Visible)
            {
                while (_huntIndex < 4)
                {
                    FoundItemButton_Click(this, new RoutedEventArgs());
                    if (_huntIndex == 4) break;
                }
                if (HuntPanel.Visibility == Visibility.Visible && _huntIndex == 4)
                {
                    ShowPanelInternal(FinalPanel);
                    SetActiveStep(4);
                }
            }
            else if (FinalPanel.Visibility == Visibility.Visible)
            {
                FinalCodeBox.Text = "6492";
                SubmitFinalCodeButton_Click(this, new RoutedEventArgs());
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F8)
        {
            CompletePuzzle();
            e.Handled = true;
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _missionClock.TimeChanged -= MissionClock_TimeChanged;
        _missionClock.TimeExpired -= MissionClock_TimeExpired;
        _sound.Dispose();
    }
}
