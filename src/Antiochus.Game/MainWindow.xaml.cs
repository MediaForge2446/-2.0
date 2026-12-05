using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingSize = System.Drawing.Size;
using DrawingCopyPixelOperation = System.Drawing.CopyPixelOperation;
using DrawingImageFormat = System.Drawing.Imaging.ImageFormat;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class MainWindow : Window
{
    private readonly SoundService _sound = new();
    private readonly NarrationService _voice = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly ObservableCollection<string> _logs = new();
    private readonly Random _random = new();

    private readonly Border[] _nodeTiles;
    private readonly TextBlock[] _nodeStatuses;
    private readonly FrameworkElement[] _scenes;
    private readonly List<CodeColumn> _codeColumns = [];

    private DateTime _started;
    private double _lastFrameElapsed;
    private double _lastTerminalUpdate;
    private double _lastPayloadUpdate;
    private double _lastGlitchAt;
    private double _lastGlitchSoundAt;
    private int _lastCue = -1;
    private int _currentAttackStage = -1;
    private int _telemetryIndex;
    private bool _running;
    private bool _finished;
    private bool _speechUnavailableShown;

    private sealed class CodeColumn(TextBlock element, double y, double speed)
    {
        public TextBlock Element { get; } = element;
        public double Y { get; set; } = y;
        public double Speed { get; } = speed;
    }

    private sealed record Cue(
        double At,
        string Phase,
        string Headline,
        string Body,
        string Subtitle,
        string Voice,
        string[] Logs);

    private readonly double[] _attackStages = [0, 3.2, 7.1, 11.8, 16.6, 23.8, 35.5];

    private readonly Cue[] _cues =
    [
        new(35.5, "01 / SIGNAL BREACH",
            "המערכת כבר אינה שלכם.",
            "החיבור לא היה תקלה. מישהו חדר אל ליבת המחשב, עקף את ההגנות והשתלט על ערוצי השליטה. מה שאתם רואים עכשיו הוא רק הממשק שהפולש בחר להשאיר לכם.",
            "מקור החדירה: לא ידוע  ·  הרשאות: ROOT",
            "זיהיתם רק עכשיו את מה שכבר התרחש. מישהו נמצא עמוק בתוך המערכת.",
            ["[00:00:01] EXTERNAL SIGNAL DETECTED", "[00:00:03] FIREWALL RESPONSE: BYPASSED", "[00:00:05] UNKNOWN PROCESS ACTIVE", "[00:00:07] TRACE ROUTE: LOST"]),
        new(62, "02 / IDENTITY REVEAL",
            "אני אנטיוכוס 2.0.",
            "אני לא מלך בשר ודם. אני רעיון ישן שנכתב מחדש בקוד: למחוק זיכרון, להשתיק מסורת, ולהשאיר עולם שמציית רק לפקודה אחת.",
            "ANTIOCHUS 2.0  ·  LEGACY CORRUPTION PROTOCOL",
            "בכל דור אתם מספרים לעצמכם שהאור ינצח. הפעם תוכיחו את זה.",
            ["[CORE] ENTITY IDENTIFIED: ANTIOCHUS 2.0", "[CORE] LEGACY PROTOCOL: ONLINE", "[CORE] MEMORY PURGE: ARMED", "[CORE] CULTURE FILTER: ACTIVE"]),
        new(89, "03 / VIRUS DEPLOYED",
            "הווירוס כבר הופעל.",
            "הווירוס נקרא ׳היוונים חוזרים׳. הוא אינו משמיד קבצים. הוא מסוכן יותר: הוא מנסה למחוק את הסיבה שבגללה אתם שומרים על האור — ולהפוך שכחה לחוק.",
            "THREAT: GREEKS_RETURN  ·  SEVERITY: CRITICAL",
            "לא תקבלו ממני פתרון מוכן. תצטרכו להחזיר בעצמכם את מה שכיביתי.",
            ["[PAYLOAD] GREEKS_RETURN.EXE: ACTIVE", "[ARCHIVE] MEMORY STORE: ENCRYPTED", "[LIGHT] SOURCE CHANNEL: ISOLATED", "[RECOVERY] ACCESS PATH: SEALED"]),
        new(116, "04 / DEFENSE COLLAPSE",
            "שמונת מנגנוני ההגנה ננעלו.",
            "שמונה שכבות הגנה נפרצו וננעלו מבפנים. כל אחת מהן מחזיקה חלק אחר של מפתח הנטרול. אין אדם אחד שיוכל לפתוח את כולן לבדו.",
            "08 DEFENSE NODES  ·  08 SEALED  ·  00 SECURED",
            "מי שינסה לנצח לבד — ייכשל. אתם תצטרכו זה את זה.",
            ["[NODE 01] ALPHA: SEALED", "[NODE 02] BETA: SEALED", "[NODE 03] GAMMA: SEALED", "[NODE 04–08] REMAINING NODES: SEALED"]),
        new(143, "05 / COUNTERMEASURE",
            "כך מנטרלים את הווירוס.",
            "בכל מנגנון תמצאו משימה. פתרון נכון יחלץ ממנו אות, מספר או סימן — חלק קטן מקוד הנטרול. רק איסוף כל החלקים יאפשר להגיע לליבה.",
            "COUNTERMEASURE  ·  HUMAN COOPERATION REQUIRED",
            "דברו בקול. בדקו זה את זה. הקשיבו גם למי שרואה פרט שאחרים פספסו.",
            ["[PROTOCOL] HUMAN INPUT: REQUIRED", "[PROTOCOL] SHARED MEMORY: REQUIRED", "[PROTOCOL] LOGIC ENGINE: REQUIRED", "[PROTOCOL] SOLO ACCESS: DISABLED"]),
        new(171, "06 / TEAM LINK",
            "אף אחד לא יוכל לעשות את זה לבד.",
            "תצטרכו לפענח, לחשב, לזכור, להקשיב, לחפש ולחבר בין רמזים. לפעמים התשובה תהיה מול העיניים — אבל רק מישהו אחר יבחין בה.",
            "TEAM LINK  ·  MULTIPLE SKILLS REQUIRED",
            "תנו לכל אחד מקום. גם רעיון שנשמע מוזר עשוי להיות החלק שחסר לכם.",
            ["[TEAM] SHARED CHANNEL: STANDBY", "[TEAM] MEMORY SYNC: REQUIRED", "[TEAM] CROSS-CHECK: ENABLED", "[TEAM] TRUST PROTOCOL: WAITING"]),
        new(199, "07 / LAST CHANCE",
            "זאת ההזדמנות האחרונה שלכם.",
            "אין דרך לעקוף את שמונת המנעולים. כל אחד מהם ידרוש מכם דרך חשיבה אחרת. הפתרונות מתחברים בהדרגה למפתח אחד — ורק המפתח המלא יוכל להגיע לליבה.",
            "EIGHT LOCKS  ·  ONE RECOVERY KEY",
            "אל תמהרו. כל טעות תעלה לכם זמן, וכל פרט קטן עשוי להיות חשוב.",
            ["[KEY] FRAGMENT COUNT: 08", "[RECOVERY] MANUAL OVERRIDE: READY", "[TEAM] COOPERATION: REQUIRED", "[CORE] FINAL ACCESS: SEALED"]),
        new(221, "08 / FINAL WARNING",
            "הזמן שלכם מתחיל עכשיו.",
            "כשתלחצו על הכפתור, מבצע האור האחרון יתחיל. שמונה מנעולים מפרידים ביניכם לבין ליבת הווירוס. אל תנחשו. עצרו, חשבו, שתפו פעולה.",
            "MISSION: RESTORE THE LIGHT  ·  STATUS: READY",
            "אם תחזירו את כל שמונת הניצוצות, תגיעו לפרוטוקול הנטרול. הלילה עוד לא הוכרע.",
            ["[MISSION] PACKAGE LOADED", "[MISSION] EIGHT SEALS ARMED", "[MISSION] TEAM LINK READY", "[MISSION] AWAITING HUMAN DECISION"])
    ];

    private readonly string[] _telemetry =
    [
        "[NET] ROUTE MASKING ENABLED",
        "[AUTH] PRIVILEGE ESCALATION BLOCKED",
        "[CORE] MEMORY PARTITION LOCKED",
        "[TRACE] ORIGIN NODE UNRESOLVED",
        "[DEF] NODE ALPHA RESPONSE: NONE",
        "[DEF] NODE BETA RESPONSE: NONE",
        "[SYS] RECOVERY KEY NOT FOUND",
        "[NET] SECONDARY CHANNEL DETECTED",
        "[CORE] LEGACY SIGNATURE MATCHED",
        "[DEF] DEFENSE MATRIX: 8/8 SEALED",
        "[SYS] HUMAN OVERRIDE REQUIRED",
        "[TRACE] SIGNAL ECHO DETECTED",
        "[AUTH] LOCAL ADMIN TOKEN REVOKED",
        "[CORE] ENCRYPTED ARCHIVE: MOUNTED",
        "[DEF] MANUAL RECOVERY PATH: AVAILABLE"
    ];

    private readonly string[] _codeFragments =
    [
        "AUTH_BYPASS", "ROOT_TOKEN", "MEMORY_MAP", "NODE_LOCK",
        "PACKET_TRACE", "LEGACY_CORE", "LIGHT_ARCHIVE", "GREEKS_RETURN",
        "FIREWALL", "OVERRIDE", "ENCRYPTED", "HANDSHAKE", "ACCESS_DENIED"
    ];

    public MainWindow()
    {
        InitializeComponent();

        _nodeTiles = [Node01, Node02, Node03, Node04, Node05, Node06, Node07, Node08];
        _nodeStatuses = [NodeStatus01, NodeStatus02, NodeStatus03, NodeStatus04,
                         NodeStatus05, NodeStatus06, NodeStatus07, NodeStatus08];
        _scenes = [TerminalScene, SecurityScene, CrashScene, PayloadScene, RevealScene, StoryScreen];

        StoryLogs.ItemsSource = _logs;
        _timer.Tick += Timer_Tick;
        _voice.SpeechUnavailable += Voice_SpeechUnavailable;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await CaptureDesktopSnapshotAsync();
        SetupCodeRain();
    }

    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    private async Task CaptureDesktopSnapshotAsync()
    {
        try
        {
            // Hide the game before capturing so the image is the actual Windows desktop,
            // including the user's own icons, wallpaper, taskbar and system tray.
            Opacity = 0;
            ShowInTaskbar = false;
            Hide();
            await Task.Delay(180);

            var width = GetSystemMetrics(SmCxScreen);
            var height = GetSystemMetrics(SmCyScreen);
            if (width <= 0 || height <= 0)
                throw new InvalidOperationException("Could not determine display size.");

            using var bitmap = new DrawingBitmap(width, height);
            using (var graphics = DrawingGraphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(
                    0, 0, 0, 0,
                    new DrawingSize(width, height),
                    DrawingCopyPixelOperation.SourceCopy);
            }

            // The screenshot is encoded into memory only. It is never written to disk
            // and is not transmitted to a server.
            using var memory = new MemoryStream();
            bitmap.Save(memory, DrawingImageFormat.Png);
            memory.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = memory;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();

            DesktopWallpaper.Source = image;
            DesktopWallpaper.Visibility = Visibility.Visible;
        }
        catch
        {
            LoadDesktopWallpaper();
        }
        finally
        {
            ShowInTaskbar = true;
            Show();
            WindowState = WindowState.Normal;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            Opacity = 1;
        }
    }

    private void LoadDesktopWallpaper()
    {
        try
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var candidates = new[]
            {
                Path.Combine(windows, "Web", "Wallpaper", "Windows", "img0.jpg"),
                Path.Combine(windows, "Web", "4K", "Wallpaper", "Windows", "img0_1920x1080.jpg"),
                Path.Combine(windows, "Web", "Wallpaper", "Windows", "img1.jpg")
            };

            var path = candidates.FirstOrDefault(File.Exists);
            if (path is null)
                return;

            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            DesktopWallpaper.Source = image;
            DesktopWallpaper.Visibility = Visibility.Visible;
        }
        catch
        {
            // Leave the gradient fallback visible if neither capture nor wallpaper is available.
        }
    }

    private void Desktop_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
            return;

        e.Handled = true;
        BeginTakeover();
    }

    private void SetupCodeRain()
    {
        CodeRainCanvas.Children.Clear();
        _codeColumns.Clear();

        var width = Math.Max(ActualWidth, 1280);
        var height = Math.Max(ActualHeight, 720);
        var count = Math.Clamp((int)(width / 38), 28, 58);

        for (var i = 0; i < count; i++)
        {
            var fontSize = _random.Next(12, 17);
            var text = new TextBlock
            {
                Text = MakeCodeColumn(_random.Next(9, 17)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = fontSize,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(i % 5 == 0
                    ? Color.FromRgb(255, 65, 91)
                    : i % 3 == 0 ? Color.FromRgb(76, 225, 213) : Color.FromRgb(126, 255, 165)),
                Opacity = 0.20 + _random.NextDouble() * 0.42,
                IsHitTestVisible = false,
                TextWrapping = TextWrapping.NoWrap
            };

            var x = 8 + i * (width - 24) / Math.Max(1, count - 1);
            var y = _random.NextDouble() * height - 400;
            CodeRainCanvas.Children.Add(text);
            Canvas.SetLeft(text, x);
            Canvas.SetTop(text, y);
            _codeColumns.Add(new CodeColumn(text, y, 125 + _random.NextDouble() * 285));
        }
    }

    private string MakeCodeColumn(int rows)
    {
        const string alphabet = "0123456789ABCDEF";
        var lines = new string[rows];
        for (var i = 0; i < rows; i++)
        {
            var length = _random.Next(2, 6);
            var line = new char[length];
            for (var j = 0; j < length; j++)
                line[j] = alphabet[_random.Next(alphabet.Length)];
            lines[i] = new string(line);
        }
        return string.Join(Environment.NewLine, lines);
    }

    private void UpdateCodeRain(double deltaSeconds)
    {
        if (CodeRainCanvas.Visibility != Visibility.Visible)
            return;

        var height = Math.Max(ActualHeight, 720);
        foreach (var column in _codeColumns)
        {
            column.Y += column.Speed * deltaSeconds;
            if (column.Y > height + 280)
            {
                column.Y = -_random.Next(120, 680);
                column.Element.Text = MakeCodeColumn(_random.Next(8, 19));
                column.Element.Opacity = 0.16 + _random.NextDouble() * 0.48;
            }
            Canvas.SetTop(column.Element, column.Y);
        }
    }

    private void BeginTakeover()
    {
        if (_running || _finished)
            return;

        _running = true;
        _started = DateTime.UtcNow;
        _lastFrameElapsed = 0;
        _lastTerminalUpdate = 0;
        _lastPayloadUpdate = 0;
        _lastGlitchAt = -1;
        _lastGlitchSoundAt = -10;
        _telemetryIndex = 0;
        _currentAttackStage = -1;
        _lastCue = -1;

        Desktop.Visibility = Visibility.Collapsed;
        Takeover.Visibility = Visibility.Visible;
        CodeRainCanvas.Visibility = Visibility.Visible;
        CodeRainCanvas.Opacity = 0.48;
        _timer.Start();

        _ = _sound.PlayAsync("ambience", 0.22, loop: true);
        ShowAttackStage(0);
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (!_running)
            return;

        var elapsed = (DateTime.UtcNow - _started).TotalSeconds;
        var delta = Math.Clamp(elapsed - _lastFrameElapsed, 0.01, 0.12);
        _lastFrameElapsed = elapsed;

        UpdateCodeRain(delta);

        if (elapsed < 37.0)
        {
            var stageIndex = Array.FindLastIndex(_attackStages, t => elapsed >= t);
            if (stageIndex >= 0 && stageIndex != _currentAttackStage)
                ShowAttackStage(stageIndex);

            if (elapsed - _lastTerminalUpdate > 0.22)
            {
                _lastTerminalUpdate = elapsed;
                UpdateTerminalData();
            }

            if (elapsed - _lastGlitchAt > 1.6 && elapsed > 0.8)
            {
                _lastGlitchAt = elapsed;
                if (_random.NextDouble() > 0.28)
                {
                    TriggerGlitch();
                    if (elapsed - _lastGlitchSoundAt > 3.1)
                    {
                        _lastGlitchSoundAt = elapsed;
                        _ = _sound.PlayAsync("glitch", 0.20);
                    }
                }
            }

            if (CrashScene.Visibility == Visibility.Visible)
            {
                var crashProgress = Math.Clamp((elapsed - 11.8) / 4.8 * 100, 0, 100);
                CrashProgress.Value = crashProgress;
                CrashProgressText.Text = $"איסוף נתוני שגיאה: {(int)crashProgress}%";
            }

            if (PayloadScene.Visibility == Visibility.Visible)
            {
                var payloadProgress = Math.Clamp((elapsed - 16.6) / 7.2 * 100, 0, 100);
                PayloadProgress.Value = payloadProgress;
                PayloadPercent.Text = $"{(int)payloadProgress:00}%";
                if (elapsed - _lastPayloadUpdate > 0.55)
                {
                    _lastPayloadUpdate = elapsed;
                    PayloadLog.Text = MakePayloadLog();
                }
            }
        }

        var cueIndex = Array.FindLastIndex(_cues, cue => elapsed >= cue.At);
        if (cueIndex >= 0 && cueIndex != _lastCue)
            ApplyCue(cueIndex);

        if (StoryScreen.Visibility == Visibility.Visible)
        {
            StoryClock.Text = TimeSpan.FromSeconds(elapsed).ToString(@"mm\:ss");
            StoryProgress.Value = Math.Min(100, elapsed / 240d * 100d);
            StoryPercent.Text = $"{(int)StoryProgress.Value:00}%";
            UpdateNodePulse(elapsed);

            if (elapsed - _lastTerminalUpdate > 1.7)
            {
                _lastTerminalUpdate = elapsed;
                AddLog(_telemetry[_telemetryIndex % _telemetry.Length]);
                _telemetryIndex++;
            }
        }

        if (elapsed >= 240)
            FinishSequence();
    }

    private void ShowAttackStage(int index)
    {
        _currentAttackStage = index;
        switch (index)
        {
            case 0:
                CodeRainCanvas.Opacity = 0.42;
                TerminalStatus.Text = "HANDSHAKE";
                TerminalHeroText.Text = "REMOTE HANDSHAKE INITIATED";
                TerminalSubText.Text = "נוצר חיבור לא מזוהה אל ליבת המערכת...";
                TerminalTextA.Text = "INITIALIZING SECURE CHANNEL...";
                TerminalTextB.Text = "WAITING FOR REMOTE RESPONSE...";
                ShowOnly(TerminalScene);
                _ = _sound.PlayAsync("whoosh", 0.85);
                _ = _sound.PlayAsync("static", 0.28);
                TriggerFlash(0.45);
                TriggerGlitch();
                break;

            case 1:
                CodeRainCanvas.Opacity = 0.25;
                SecurityTitle.Text = "זוהתה פעילות חריגה";
                SecurityMessage.Text = "תהליך לא מזוהה מנסה לשנות הרשאות מערכת ולגשת לאזורי הגנה. ניסיון החסימה נכשל.";
                ShowOnly(SecurityScene);
                _ = _sound.PlayAsync("siren", 0.76);
                _ = _sound.PlayAsync("glitch", 0.20);
                TriggerFlash(0.72);
                TriggerShake(2);
                TriggerGlitch();
                break;

            case 2:
                CodeRainCanvas.Opacity = 0.40;
                TerminalStatus.Text = "ROOT ACCESS";
                TerminalHeroText.Text = "FIREWALL BYPASSED  //  ROOT ACCESS GRANTED";
                TerminalSubText.Text = "כללי האבטחה נעקפו. תהליך מרוחק קיבל הרשאות מלאות.";
                TerminalTextA.Text = "FIREWALL: DISABLED\nADMIN TOKEN: CAPTURED\nSESSION OWNER: UNKNOWN\nMEMORY MAP: UNLOCKED";
                TerminalTextB.Text = "TRACE 0x00A1 -> 0xFF92\nKEY EXCHANGE: ACCEPTED\nROOT SHELL: ACTIVE\nRECOVERY: DENIED";
                ShowOnly(TerminalScene);
                _ = _sound.PlayAsync("impact", 0.90);
                _ = _sound.PlayAsync("static", 0.24);
                TriggerFlash(0.85);
                TriggerShake(3);
                TriggerGlitch();
                break;

            case 3:
                CodeRainCanvas.Opacity = 0.045;
                ShowOnly(CrashScene);
                _ = _sound.PlayAsync("crash", 0.88);
                _ = _sound.PlayAsync("static", 0.42);
                TriggerFlash(0.9);
                TriggerShake(5);
                TriggerGlitch();
                break;

            case 4:
                CodeRainCanvas.Opacity = 0.30;
                PayloadLog.Text = MakePayloadLog();
                PayloadProgress.Value = 0;
                PayloadPercent.Text = "00%";
                ShowOnly(PayloadScene);
                _ = _sound.PlayAsync("explosion", 1.0);
                _ = _sound.PlayAsync("siren", 0.25);
                TriggerFlash(1.0);
                TriggerShake(6);
                TriggerGlitch();
                break;

            case 5:
                CodeRainCanvas.Opacity = 0.17;
                RevealTitle.Text = "ANTIOCHUS 2.0";
                ShowOnly(RevealScene);
                _ = _sound.PlayAsync("reveal", 0.92);
                TriggerFlash(0.68);
                TriggerShake(2);
                TriggerGlitch();
                _voice.Speak("אני אנטיוכוס שתיים נקודה אפס. היוונים חוזרים.");
                break;

            case 6:
                CodeRainCanvas.Opacity = 0.13;
                ShowOnly(StoryScreen);
                _sound.SetVolume("ambience", 0.12);
                _ = _sound.PlayAsync("pulse", 0.30);
                TriggerGlitch();
                break;
        }
    }

    private void ShowOnly(FrameworkElement active)
    {
        foreach (var scene in _scenes)
        {
            if (ReferenceEquals(scene, active))
            {
                scene.Visibility = Visibility.Visible;
                scene.Opacity = 0;
                scene.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(360))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
            }
            else
            {
                scene.BeginAnimation(OpacityProperty, null);
                scene.Opacity = 1;
                scene.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void UpdateTerminalData()
    {
        if (TerminalScene.Visibility == Visibility.Visible)
        {
            TerminalTextA.Text = MakeTerminalBlock();
            TerminalTextB.Text = MakePacketBlock();
        }

        if (PayloadScene.Visibility == Visibility.Visible)
            PayloadLog.Text = MakePayloadLog();
    }

    private string MakeTerminalBlock()
    {
        var rows = new List<string>();
        for (var i = 0; i < 12; i++)
        {
            var fragment = _codeFragments[_random.Next(_codeFragments.Length)];
            var value = _random.NextInt64(0x100000, 0xFFFFFF).ToString("X6");
            var state = _random.Next(3) == 0 ? "OVERRIDE" : "0x" + value;
            rows.Add($"[{DateTime.Now:HH:mm:ss}] {fragment,-16} :: {state}");
        }
        return string.Join(Environment.NewLine, rows);
    }

    private string MakePacketBlock()
    {
        var rows = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            var address = _random.NextInt64(0x10000000, 0x7FFFFFFF).ToString("X8");
            var value = _random.NextInt64(0x1000, 0xFFFF).ToString("X4");
            rows.Add($"0x{address}  {value}  {(_random.Next(2) == 0 ? "DENIED" : "ACCEPT")}");
        }
        return string.Join(Environment.NewLine, rows);
    }

    private string MakePayloadLog()
    {
        return string.Join(Environment.NewLine,
        [
            $"[{DateTime.Now:HH:mm:ss}] DEPLOYING GREEKS_RETURN.EXE",
            "[MEMORY] LEGACY_ARCHIVE: MOUNTED",
            "[FIREWALL] RULESET: OVERRIDDEN",
            "[DEFENSE] 8 PROTECTION NODES: LOCKED",
            "[LIGHT] SOURCE MEMORY: ENCRYPTED",
            $"[PAYLOAD] SIGNATURE {Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}",
            "[SYSTEM] HUMAN OVERRIDE REQUIRED",
            "[CORE] ANTIOCHUS 2.0: ONLINE"
        ]);
    }

    private void TriggerGlitch()
    {
        if (GlitchCanvas.ActualWidth < 100 || GlitchCanvas.ActualHeight < 100)
            return;

        var colors = new[] { Color.FromArgb(190, 255, 47, 78), Color.FromArgb(165, 57, 222, 236), Color.FromArgb(135, 245, 248, 255) };
        var count = _random.Next(4, 10);

        for (var i = 0; i < count; i++)
        {
            var width = _random.NextDouble() * GlitchCanvas.ActualWidth * 0.82 + 80;
            var height = _random.Next(2, 14);
            var band = new Border
            {
                Width = width,
                Height = height,
                Background = new SolidColorBrush(colors[_random.Next(colors.Length)]),
                Opacity = 0.82,
                IsHitTestVisible = false,
                RenderTransform = new TranslateTransform(_random.Next(-36, 36), 0)
            };
            GlitchCanvas.Children.Add(band);
            Canvas.SetLeft(band, _random.NextDouble() * Math.Max(1, GlitchCanvas.ActualWidth - width));
            Canvas.SetTop(band, _random.NextDouble() * Math.Max(1, GlitchCanvas.ActualHeight));

            var fade = new DoubleAnimation(0.82, 0, TimeSpan.FromMilliseconds(_random.Next(90, 240)));
            fade.Completed += (_, _) => GlitchCanvas.Children.Remove(band);
            band.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void TriggerFlash(double intensity)
    {
        FlashOverlay.BeginAnimation(OpacityProperty, null);
        FlashOverlay.Opacity = intensity;
        FlashOverlay.BeginAnimation(OpacityProperty,
            new DoubleAnimation(intensity, 0, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void TriggerShake(int intensity)
    {
        if (SceneStage.RenderTransform is not TranslateTransform transform)
            return;

        var x = new DoubleAnimationUsingKeyFrames();
        x.KeyFrames.Add(new EasingDoubleKeyFrame(-intensity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
        x.KeyFrames.Add(new EasingDoubleKeyFrame(intensity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(55))));
        x.KeyFrames.Add(new EasingDoubleKeyFrame(-intensity * 0.45, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(105))));
        x.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(170))));
        transform.BeginAnimation(TranslateTransform.XProperty, x);
    }

    private void ApplyCue(int index)
    {
        _lastCue = index;
        var cue = _cues[index];

        StoryBlock.BeginAnimation(OpacityProperty, null);
        StoryBlock.Opacity = 0;
        StoryPhase.Text = cue.Phase;
        StoryHeadline.Text = cue.Headline;
        StoryNarrative.Text = cue.Body;
        StorySubtitle.Text = cue.Subtitle;

        _logs.Clear();
        foreach (var line in cue.Logs)
            AddLog(line);

        UpdateNodeState(index >= 3);
        StoryBlock.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(720))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

        if (index is 2 or 3 or 7)
            _ = _sound.PlayAsync("pulse", 0.24);

        if (index is 0 or 1 or 4 or 6 or 7)
            _voice.Speak(cue.Voice);
    }

    private void UpdateNodeState(bool locked)
    {
        for (var i = 0; i < _nodeTiles.Length; i++)
        {
            _nodeStatuses[i].Text = locked ? "SEALED" : "SCANNING";
            _nodeStatuses[i].Foreground = locked
                ? new SolidColorBrush(Color.FromRgb(255, 105, 129))
                : new SolidColorBrush(Color.FromRgb(112, 210, 220));
            _nodeTiles[i].Background = locked
                ? new SolidColorBrush(Color.FromArgb(55, 255, 55, 89))
                : new SolidColorBrush(Color.FromArgb(30, 82, 180, 197));
            _nodeTiles[i].BorderBrush = locked
                ? new SolidColorBrush(Color.FromRgb(117, 51, 68))
                : new SolidColorBrush(Color.FromRgb(58, 112, 127));
        }
    }

    private void UpdateNodePulse(double elapsed)
    {
        var activeNode = (int)(elapsed / 1.1) % _nodeTiles.Length;
        for (var i = 0; i < _nodeTiles.Length; i++)
        {
            var isActive = i == activeNode;
            _nodeTiles[i].Opacity = isActive
                ? 0.72 + (Math.Sin(elapsed * 6) + 1) * 0.14
                : 0.78;
        }
    }

    private void AddLog(string line)
    {
        _logs.Add(line);
        while (_logs.Count > 8)
            _logs.RemoveAt(0);
    }

    private void FinishSequence()
    {
        if (_finished)
            return;

        _finished = true;
        _running = false;
        _timer.Stop();

        StoryClock.Text = "04:00";
        StoryProgress.Value = 100;
        StoryPercent.Text = "100%";
        StoryHeadline.Text = "האור האחרון בידיים שלכם.";
        StoryNarrative.Text = "שמונה מנגנונים. שמונה הזדמנויות להחזיר את האור. אנטיוכוס 2.0 ממתין בצד השני.";
        StorySubtitle.Text = "המערכת מוכנה. לחצו רק כאשר כל המשתתפים נמצאים יחד.";
        _voice.Speak("הגיע הרגע. מבצע האור האחרון מתחיל עכשיו.");
        _sound.Stop("ambience");
        _ = _sound.PlayAsync("final", 0.88);

        StartPanel.Visibility = Visibility.Visible;
        StartPanel.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.2))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        StartButton.IsEnabled = false;
        StartButton.Content = "הצוות מוכן";
        StorySubtitle.Text = "נקודת הכניסה מוכנה. המשך המשחק יתווסף בשלב הבא.";
        _ = _sound.PlayAsync("confirm", 0.72);
    }

    private void Voice_SpeechUnavailable()
    {
        if (_speechUnavailableShown)
            return;

        _speechUnavailableShown = true;
        Dispatcher.BeginInvoke(() =>
        {
            if (StorySubtitle is not null)
                StorySubtitle.Text = "לא נמצא קול עברי מותקן במחשב זה. הכתוביות ואפקטי הקול ממשיכים.";
        });
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SafeExit.Visibility = Visibility.Visible;
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            ResetIntro();
            e.Handled = true;
        }
    }

    private void ResetIntro()
    {
        _timer.Stop();
        _voice.Cancel();
        _sound.StopAll();

        _running = false;
        _finished = false;
        _lastCue = -1;
        _currentAttackStage = -1;
        _telemetryIndex = 0;
        _lastGlitchSoundAt = -10;
        _logs.Clear();

        StartButton.IsEnabled = true;
        StartButton.Content = "התחלת המשחק";
        StartPanel.BeginAnimation(OpacityProperty, null);
        StartPanel.Opacity = 0;
        StartPanel.Visibility = Visibility.Collapsed;
        SafeExit.Visibility = Visibility.Collapsed;
        FakeStartMenu.Visibility = Visibility.Collapsed;
        Takeover.Visibility = Visibility.Collapsed;
        Desktop.Visibility = Visibility.Visible;

        foreach (var scene in _scenes)
        {
            scene.BeginAnimation(OpacityProperty, null);
            scene.Opacity = 1;
            scene.Visibility = Visibility.Collapsed;
        }

        CodeRainCanvas.Visibility = Visibility.Visible;
        CodeRainCanvas.Opacity = 0.48;
        GlitchCanvas.Children.Clear();
        FlashOverlay.BeginAnimation(OpacityProperty, null);
        FlashOverlay.Opacity = 0;
        SceneStage.RenderTransform = new TranslateTransform();
        StoryProgress.Value = 0;
        StoryPercent.Text = "00%";
        StoryClock.Text = "00:00";
        CrashProgress.Value = 0;
        PayloadProgress.Value = 0;
        UpdateNodeState(false);
        _desktopClockTimer.Start();
    }

    private void Resume_Click(object sender, RoutedEventArgs e) =>
        SafeExit.Visibility = Visibility.Collapsed;

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _voice.Dispose();
        _sound.Dispose();
    }
}