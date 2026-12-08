using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class MainWindow : Window
{
    private readonly SoundService _sound = new();
    private readonly MissionClockService _missionClock = MissionClockService.Instance;
    private readonly NarrationService _voice = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly ObservableCollection<string> _logs = new();
    private readonly Random _random = new();

    private readonly Border[] _nodeTiles;
    private readonly TextBlock[] _nodeStatuses;
    private readonly Border[] _recoveryTiles;
    private readonly TextBlock[] _recoveryStatuses;
    private readonly FrameworkElement[] _scenes;
    private readonly List<CodeColumn> _codeColumns = [];
    private readonly List<RecoveryParticle> _recoveryParticles = [];

    private DateTime _started;
    private double _lastFrameElapsed;
    private double _lastTerminalUpdate;
    private double _lastPayloadUpdate;
    private double _lastGlitchAt;
    private double _lastGlitchSoundAt;
    private int _lastCue = -1;
    private int _currentAttackStage = -1;
    private int _telemetryIndex;
    private int _lastRecoveryNodeCount = -1;
    private double _lastRecoveryTelemetryAt;
    private int _recoveryTelemetryIndex;
    private bool _recoveryStarted;
    private bool _running;
    private bool _finished;
    private bool _speechUnavailableShown;
    private readonly bool _testMode;

    private sealed class CodeColumn(TextBlock element, double y, double speed)
    {
        public TextBlock Element { get; } = element;
        public double Y { get; set; } = y;
        public double Speed { get; } = speed;
    }

    private sealed class RecoveryParticle(Ellipse element, double x, double y, double speed)
    {
        public Ellipse Element { get; } = element;
        public double X { get; set; } = x;
        public double Y { get; set; } = y;
        public double Speed { get; } = speed;
        public double Phase { get; set; }
    }

    private sealed record Cue(
        double At,
        string Phase,
        string Headline,
        string Body,
        string Subtitle,
        string Voice,
        string[] Logs);

    private readonly double[] _attackStages = [0, 2.0, 4.6, 7.6, 11.0, 15.0, 20.0];

    private readonly Cue[] _cues =
    [
        new(21, "01 / SIGNAL BREACH",
            "המערכת כבר אינה שלכם.",
            "החיבור לא היה תקלה. מישהו חדר אל ליבת המחשב, עקף את ההגנות והשתלט על ערוצי השליטה. מה שאתם רואים עכשיו הוא רק הממשק שהפולש בחר להשאיר לכם.",
            "מקור החדירה: לא ידוע  ·  הרשאות: ROOT",
            "זיהיתם רק עכשיו את מה שכבר התרחש. מישהו נמצא עמוק בתוך המערכת.",
            ["[00:00:01] EXTERNAL SIGNAL DETECTED", "[00:00:03] FIREWALL RESPONSE: BYPASSED", "[00:00:05] UNKNOWN PROCESS ACTIVE", "[00:00:07] TRACE ROUTE: LOST"]),
        new(31, "02 / IDENTITY REVEAL",
            "אני אנטיוכוס 2.0.",
            "אני לא מלך בשר ודם. אני רעיון ישן שנכתב מחדש בקוד: למחוק זיכרון, להשתיק מסורת, ולהשאיר עולם שמציית רק לפקודה אחת.",
            "ANTIOCHUS 2.0  ·  LEGACY CORRUPTION PROTOCOL",
            "בכל דור אתם מספרים לעצמכם שהאור ינצח. הפעם תוכיחו את זה.",
            ["[CORE] ENTITY IDENTIFIED: ANTIOCHUS 2.0", "[CORE] LEGACY PROTOCOL: ONLINE", "[CORE] MEMORY PURGE: ARMED", "[CORE] CULTURE FILTER: ACTIVE"]),
        new(41, "03 / VIRUS DEPLOYED",
            "הווירוס כבר הופעל.",
            "הווירוס נקרא ׳היוונים חוזרים׳. הוא אינו משמיד קבצים. הוא מסוכן יותר: הוא מנסה למחוק את הסיבה שבגללה אתם שומרים על האור — ולהפוך שכחה לחוק.",
            "THREAT: GREEKS_RETURN  ·  SEVERITY: CRITICAL",
            "לא תקבלו ממני פתרון מוכן. תצטרכו להחזיר בעצמכם את מה שכיביתי.",
            ["[PAYLOAD] GREEKS_RETURN.EXE: ACTIVE", "[ARCHIVE] MEMORY STORE: ENCRYPTED", "[LIGHT] SOURCE CHANNEL: ISOLATED", "[RECOVERY] ACCESS PATH: SEALED"]),
        new(51, "04 / DEFENSE COLLAPSE",
            "שמונת מנגנוני ההגנה ננעלו.",
            "שמונה שכבות הגנה נפרצו וננעלו מבפנים. כל אחת מהן מחזיקה חלק אחר של מפתח הנטרול. אין אדם אחד שיוכל לפתוח את כולן לבדו.",
            "08 DEFENSE NODES  ·  08 SEALED  ·  00 SECURED",
            "מי שינסה לנצח לבד — ייכשל. אתם תצטרכו זה את זה.",
            ["[NODE 01] ALPHA: SEALED", "[NODE 02] BETA: SEALED", "[NODE 03] GAMMA: SEALED", "[NODE 04–08] REMAINING NODES: SEALED"]),
        new(61, "05 / COUNTERMEASURE",
            "כך מנטרלים את הווירוס.",
            "בכל מנגנון תמצאו משימה. פתרון נכון יחלץ ממנו אות, מספר או סימן — חלק קטן מקוד הנטרול. רק איסוף כל החלקים יאפשר להגיע לליבה.",
            "COUNTERMEASURE  ·  HUMAN COOPERATION REQUIRED",
            "דברו בקול. בדקו זה את זה. הקשיבו גם למי שרואה פרט שאחרים פספסו.",
            ["[PROTOCOL] HUMAN INPUT: REQUIRED", "[PROTOCOL] SHARED MEMORY: REQUIRED", "[PROTOCOL] LOGIC ENGINE: REQUIRED", "[PROTOCOL] SOLO ACCESS: DISABLED"]),
        new(71, "06 / TEAM LINK",
            "אף אחד לא יוכל לעשות את זה לבד.",
            "תצטרכו לפענח, לחשב, לזכור, להקשיב, לחפש ולחבר בין רמזים. לפעמים התשובה תהיה מול העיניים — אבל רק מישהו אחר יבחין בה.",
            "TEAM LINK  ·  MULTIPLE SKILLS REQUIRED",
            "תנו לכל אחד מקום. גם רעיון שנשמע מוזר עשוי להיות החלק שחסר לכם.",
            ["[TEAM] SHARED CHANNEL: STANDBY", "[TEAM] MEMORY SYNC: REQUIRED", "[TEAM] CROSS-CHECK: ENABLED", "[TEAM] TRUST PROTOCOL: WAITING"]),
        new(81, "07 / LAST CHANCE",
            "זאת ההזדמנות האחרונה שלכם.",
            "אין דרך לעקוף את שמונת המנעולים. כל אחד מהם ידרוש מכם דרך חשיבה אחרת. הפתרונות מתחברים בהדרגה למפתח אחד — ורק המפתח המלא יוכל להגיע לליבה.",
            "EIGHT LOCKS  ·  ONE RECOVERY KEY",
            "אל תמהרו. כל טעות תעלה לכם זמן, וכל פרט קטן עשוי להיות חשוב.",
            ["[KEY] FRAGMENT COUNT: 08", "[RECOVERY] MANUAL OVERRIDE: READY", "[TEAM] COOPERATION: REQUIRED", "[CORE] FINAL ACCESS: SEALED"]),
        new(91, "08 / FINAL WARNING",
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

    public MainWindow(bool testMode = false)
    {
        _testMode = testMode;
        InitializeComponent();

        _nodeTiles = [Node01, Node02, Node03, Node04, Node05, Node06, Node07, Node08];
        _nodeStatuses = [NodeStatus01, NodeStatus02, NodeStatus03, NodeStatus04,
                         NodeStatus05, NodeStatus06, NodeStatus07, NodeStatus08];
        _recoveryTiles = [RecoveryNode01, RecoveryNode02, RecoveryNode03, RecoveryNode04,
                          RecoveryNode05, RecoveryNode06, RecoveryNode07, RecoveryNode08];
        _recoveryStatuses = [RecoveryNodeStatus01, RecoveryNodeStatus02, RecoveryNodeStatus03,
                             RecoveryNodeStatus04, RecoveryNodeStatus05, RecoveryNodeStatus06,
                             RecoveryNodeStatus07, RecoveryNodeStatus08];
        _scenes = [TerminalScene, SecurityScene, CrashScene, PayloadScene, RevealScene, StoryScreen, RecoveryScene];

        _timer.Tick += Timer_Tick;
        _voice.SpeechUnavailable += Voice_SpeechUnavailable;
        _missionClock.TimeChanged += MissionClock_TimeChanged;
        _missionClock.TimeExpired += MissionClock_TimeExpired;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateMissionClockHud();
        SetupCodeRain();
        SetupCinematicOverlays();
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

        Takeover.Visibility = Visibility.Visible;
        CodeRainCanvas.Visibility = Visibility.Visible;
        CodeRainCanvas.Opacity = 0.48;
        _timer.Start();

        _ = _sound.PlayAsync("ambience", 0.18, loop: true);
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

        if (elapsed < 22.0)
        {
            var stageIndex = Array.FindLastIndex(_attackStages, t => elapsed >= t);
            if (stageIndex >= 0 && stageIndex != _currentAttackStage)
                ShowAttackStage(stageIndex);

            if (elapsed - _lastTerminalUpdate > 0.22)
            {
                _lastTerminalUpdate = elapsed;
                UpdateTerminalData();
            }

            if (elapsed - _lastGlitchAt > 0.82 && elapsed > 0.55)
            {
                _lastGlitchAt = elapsed;
                if (_random.NextDouble() > 0.16)
                {
                    TriggerGlitch();
                    if (elapsed - _lastGlitchSoundAt > 2.25)
                    {
                        _lastGlitchSoundAt = elapsed;
                    }
                }
            }

            if (CrashScene.Visibility == Visibility.Visible)
            {
                var crashProgress = Math.Clamp((elapsed - 7.6) / 3.4 * 100, 0, 100);
                CrashProgress.Value = crashProgress;
                CrashProgressText.Text = $"איסוף נתוני שגיאה: {(int)crashProgress}%";
            }

            if (PayloadScene.Visibility == Visibility.Visible)
            {
                var payloadProgress = Math.Clamp((elapsed - 11.0) / 4.0 * 100, 0, 100);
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
            StoryProgress.Value = Math.Min(100, elapsed / 120d * 100d);
            StoryPercent.Text = $"{(int)StoryProgress.Value:00}%";
            UpdateNodePulse(elapsed);

            if (elapsed - _lastTerminalUpdate > 1.7)
            {
                _lastTerminalUpdate = elapsed;
                AddLog(_telemetry[_telemetryIndex % _telemetry.Length]);
                _telemetryIndex++;
            }
        }

        if (elapsed >= 105 && !_recoveryStarted)
            BeginRecovery();

        if (_recoveryStarted && RecoveryScene.Visibility == Visibility.Visible)
            UpdateRecovery(elapsed, delta);

        if (elapsed >= 120)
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
                _ = _sound.PlayAsync("whoosh", 0.55);
                TriggerFlash(0.45);
                TriggerGlitch();
                break;

            case 1:
                CodeRainCanvas.Opacity = 0.25;
                SecurityTitle.Text = "זוהתה פעילות חריגה";
                SecurityMessage.Text = "תהליך לא מזוהה מנסה לשנות הרשאות מערכת ולגשת לאזורי הגנה. ניסיון החסימה נכשל.";
                ShowOnly(SecurityScene);
                // Visual warning only. The score stays restrained here.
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
                // Let the attack build visually; save the heavy impact for deployment.
                TriggerFlash(0.85);
                TriggerShake(3);
                TriggerGlitch();
                break;

            case 3:
                CodeRainCanvas.Opacity = 0.045;
                ShowOnly(CrashScene);
                // Silent visual crash sequence.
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
                _ = _sound.PlayAsync("explosion", 0.72);
                TriggerFlash(1.0);
                TriggerShake(6);
                TriggerGlitch();
                break;

            case 5:
                CodeRainCanvas.Opacity = 0.17;
                RevealTitle.Text = "ANTIOCHUS 2.0";
                ShowOnly(RevealScene);
                _ = _sound.PlayAsync("reveal", 0.72);
                TriggerFlash(0.72);
                TriggerShake(2);
                TriggerGlitch();
                _voice.Speak("אני אנטיוכוס שתיים נקודה אפס. היוונים חוזרים.");
                break;

            case 6:
                CodeRainCanvas.Opacity = 0.13;
                ShowOnly(StoryScreen);
                _sound.SetVolume("ambience", 0.18);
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

    private void SetupCinematicOverlays()
    {
        CrtOverlay.Children.Clear();

        var width = Math.Max(ActualWidth, 1280);
        var height = Math.Max(ActualHeight, 720);

        // Fine horizontal scan lines create a restrained CRT/screen-capture texture.
        for (var y = 0d; y < height; y += 4)
        {
            var line = new Border
            {
                Width = width,
                Height = 1,
                Background = new SolidColorBrush(Color.FromArgb(17, 0, 0, 0)),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(line, 0);
            Canvas.SetTop(line, y);
            CrtOverlay.Children.Add(line);
        }

        var sweep = new Border
        {
            Width = width,
            Height = 110,
            IsHitTestVisible = false,
            Opacity = 0.16,
            Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(Color.FromArgb(0, 67, 224, 202), 0),
                    new(Color.FromArgb(18, 94, 236, 222), 0.48),
                    new(Color.FromArgb(0, 67, 224, 202), 1)
                },
                new Point(0, 0),
                new Point(0, 1)),
            RenderTransform = new TranslateTransform(0, -120)
        };
        CrtOverlay.Children.Add(sweep);

        if (sweep.RenderTransform is TranslateTransform transform)
        {
            transform.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(-120, height + 120, TimeSpan.FromSeconds(7.2))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                });
        }
    }

    private void TriggerGlitch()
    {
        if (GlitchCanvas.ActualWidth < 100 || GlitchCanvas.ActualHeight < 100)
            return;

        var colors = new[]
        {
            Color.FromArgb(215, 255, 34, 76),
            Color.FromArgb(195, 30, 229, 236),
            Color.FromArgb(150, 245, 248, 255),
            Color.FromArgb(130, 255, 190, 80)
        };
        var count = _random.Next(12, 24);

        for (var i = 0; i < count; i++)
        {
            var width = _random.NextDouble() * GlitchCanvas.ActualWidth * 0.88 + 50;
            var height = _random.Next(2, 19);
            var band = new Border
            {
                Width = width,
                Height = height,
                Background = new SolidColorBrush(colors[_random.Next(colors.Length)]),
                Opacity = 0.82,
                IsHitTestVisible = false,
                RenderTransform = new TranslateTransform(_random.Next(-90, 90), 0)
            };
            GlitchCanvas.Children.Add(band);
            Canvas.SetLeft(band, _random.NextDouble() * Math.Max(1, GlitchCanvas.ActualWidth - width));
            Canvas.SetTop(band, _random.NextDouble() * Math.Max(1, GlitchCanvas.ActualHeight));

            var fade = new DoubleAnimation(0.90, 0, TimeSpan.FromMilliseconds(_random.Next(65, 205)));
            fade.Completed += (_, _) => GlitchCanvas.Children.Remove(band);
            band.BeginAnimation(OpacityProperty, fade);

            if (i % 5 == 0 && band.RenderTransform is TranslateTransform shift)
            {
                shift.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(_random.Next(-120, 120), _random.Next(-70, 70),
                        TimeSpan.FromMilliseconds(_random.Next(70, 150))));
            }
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
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

        // Narrative cards stay silent; the ambience carries the sequence.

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

        if (StoryTelemetry is not null)
            StoryTelemetry.Text = line;
    }

    private void BeginRecovery()
    {
        if (_recoveryStarted)
            return;

        _recoveryStarted = true;
        _lastRecoveryNodeCount = 0;
        _lastRecoveryTelemetryAt = 0;
        _recoveryTelemetryIndex = 0;
        ShowOnly(RecoveryScene);
        RecoveryHeadline.Text = "משיבים את האור למערכת.";
        RecoveryNarrative.Text = "החדירה נבלמה. עכשיו מתחיל שחזור אמיתי: שמונה מערכות ליבה מתחברות מחדש, אחת אחרי השנייה.";
        RecoveryStatus.Text = "נוצר קשר עם ליבת השחזור...";
        RecoveryLog.Text = "[RESTORE] CORE HANDSHAKE ACCEPTED  /  ENERGY ROUTE OPEN";
        RecoveryPercent.Text = "00%";
        RecoveryCorePercent.Text = "00%";
        RecoveryStageCount.Text = "00 / 08";
        RecoveryCurrentSector.Text = "AWAITING CORE LINK";
        CodeRainCanvas.Opacity = 0.035;
        CrtOverlay.Opacity = 0.18;
        CinematicVignette.Opacity = 0.42;

        for (var i = 0; i < _recoveryTiles.Length; i++)
        {
            _recoveryStatuses[i].Text = "LOCKED";
            _recoveryStatuses[i].Foreground = new SolidColorBrush(Color.FromRgb(255, 116, 135));
            _recoveryTiles[i].Background = new SolidColorBrush(Color.FromArgb(155, 11, 29, 42));
            _recoveryTiles[i].BorderBrush = new SolidColorBrush(Color.FromRgb(60, 104, 117));
            _recoveryTiles[i].Opacity = 0.72;
            _recoveryTiles[i].RenderTransformOrigin = new Point(0.5, 0.5);
            _recoveryTiles[i].RenderTransform = new ScaleTransform(1, 1);
            _recoveryTiles[i].Effect = null;
        }

        StartRecoveryVisuals();
        _sound.Stop("ambience");
        _ = _sound.PlayAsync("restore", 0.58);
        _voice.Speak("פרוטוקול שחזור הופעל. המערכות חוזרות לחיים בזו אחר זו. הישארו מרוכזים — הליבה עדיין לא יציבה.");
        TriggerFlash(0.34);
    }

    private void StartRecoveryVisuals()
    {
        RecoveryParticlesCanvas.Children.Clear();
        _recoveryParticles.Clear();

        StartOrbit(RecoveryOuterRing, 48);
        StartOrbit(RecoveryMiddleRing, -31);
        StartOrbit(RecoveryInnerRing, 22);

        var haloPulse = new DoubleAnimation(0.48, 0.95, TimeSpan.FromSeconds(1.35))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        RecoveryCoreHalo.BeginAnimation(OpacityProperty, haloPulse);

        var coreScale = new DoubleAnimation(0.975, 1.035, TimeSpan.FromSeconds(1.65))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        if (RecoveryCorePulseRing.RenderTransform is ScaleTransform scale)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, coreScale);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, coreScale);
        }

        var width = Math.Max(RecoveryParticlesCanvas.ActualWidth, ActualWidth);
        var height = Math.Max(RecoveryParticlesCanvas.ActualHeight, ActualHeight);
        for (var i = 0; i < 115; i++)
        {
            var cyan = i % 3 != 0;
            var dot = new Ellipse
            {
                Width = _random.Next(2, 6),
                Height = _random.Next(2, 6),
                Fill = new SolidColorBrush(cyan
                    ? Color.FromArgb(220, 103, 236, 216)
                    : Color.FromArgb(220, 255, 205, 126)),
                Opacity = 0.16 + _random.NextDouble() * 0.52,
                IsHitTestVisible = false
            };

            var x = _random.NextDouble() * width;
            var y = _random.NextDouble() * height;
            var particle = new RecoveryParticle(dot, x, y, 24 + _random.NextDouble() * 70)
            {
                Phase = _random.NextDouble() * Math.PI * 2
            };
            _recoveryParticles.Add(particle);
            RecoveryParticlesCanvas.Children.Add(dot);
            Canvas.SetLeft(dot, x);
            Canvas.SetTop(dot, y);
        }
    }

    private static void StartOrbit(FrameworkElement element, double seconds)
    {
        if (element.RenderTransform is not RotateTransform rotation)
            return;

        rotation.BeginAnimation(
            RotateTransform.AngleProperty,
            new DoubleAnimation(0, seconds < 0 ? -360 : 360, TimeSpan.FromSeconds(Math.Abs(seconds)))
            {
                RepeatBehavior = RepeatBehavior.Forever
            });
    }

    private void UpdateRecoveryParticles(double deltaSeconds, double elapsed)
    {
        if (_recoveryParticles.Count == 0)
            return;

        var width = Math.Max(RecoveryParticlesCanvas.ActualWidth, ActualWidth);
        var height = Math.Max(RecoveryParticlesCanvas.ActualHeight, ActualHeight);
        var centerX = width * 0.50;
        var centerY = height * 0.50;
        var energy = 0.5 + RecoveryProgress.Value / 100d * 1.8;

        foreach (var particle in _recoveryParticles)
        {
            var dx = centerX - particle.X;
            var dy = centerY - particle.Y;
            var distance = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            particle.X += (dx / distance * particle.Speed * energy) * deltaSeconds;
            particle.Y += (dy / distance * particle.Speed * energy) * deltaSeconds;

            if (distance < 95 || particle.X < -12 || particle.Y < -12 ||
                particle.X > width + 12 || particle.Y > height + 12)
            {
                var edge = _random.Next(4);
                particle.X = edge switch
                {
                    0 => -8,
                    1 => width + 8,
                    _ => _random.NextDouble() * width
                };
                particle.Y = edge switch
                {
                    2 => -8,
                    3 => height + 8,
                    _ => _random.NextDouble() * height
                };
            }

            particle.Phase += deltaSeconds * (1.8 + particle.Speed * 0.025);
            particle.Element.Opacity = 0.17 + (Math.Sin(particle.Phase + elapsed) + 1) * 0.27;
            Canvas.SetLeft(particle.Element, particle.X);
            Canvas.SetTop(particle.Element, particle.Y);
        }
    }

    private void PulseRecoveryNode(int index)
    {
        if (index < 0 || index >= _recoveryTiles.Length)
            return;

        var tile = _recoveryTiles[index];
        tile.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        tile.RenderTransform = scale;

        var bounce = new DoubleAnimation(1.14, 1, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut }
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, bounce);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, bounce);

        var glow = new DropShadowEffect
        {
            Color = Color.FromRgb(93, 255, 208),
            BlurRadius = 34,
            ShadowDepth = 0,
            Opacity = 0.86
        };
        tile.Effect = glow;
        glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty,
            new DoubleAnimation(34, 11, TimeSpan.FromMilliseconds(650)));
        glow.BeginAnimation(DropShadowEffect.OpacityProperty,
            new DoubleAnimation(0.86, 0.18, TimeSpan.FromMilliseconds(750)));
    }

    private void UpdateRecovery(double elapsed, double deltaSeconds)
    {
        var recoveryElapsed = Math.Max(0, elapsed - 105d);
        var progress = Math.Clamp(recoveryElapsed / 15d * 100d, 0, 100);
        RecoveryProgress.Value = progress;
        RecoveryPercent.Text = $"{(int)progress:00}%";
        RecoveryCorePercent.Text = $"{(int)progress:00}%";
        UpdateRecoveryParticles(deltaSeconds, elapsed);

        // Keep the reactor visibly alive on every frame, not only when a node changes.
        var pulse = (Math.Sin(elapsed * 3.4) + 1) * 0.5;
        RecoveryCoreHalo.Opacity = 0.42 + pulse * 0.48;
        if (RecoveryCorePulseRing.RenderTransform is ScaleTransform coreScale)
        {
            var scale = 0.94 + pulse * 0.12;
            coreScale.ScaleX = scale;
            coreScale.ScaleY = scale;
        }

        // A moving scan highlight travels through the eight defense modules.
        var scanIndex = Math.Clamp((int)(recoveryElapsed * 1.15) % 8, 0, 7);
        for (var i = 0; i < _recoveryTiles.Length; i++)
        {
            if (i < _lastRecoveryNodeCount)
                continue;
            var isScanning = i == scanIndex;
            _recoveryTiles[i].Opacity = isScanning
                ? 0.76 + pulse * 0.24
                : 0.58 + Math.Sin(elapsed * 1.7 + i * 0.8) * 0.08;
        }

        // Live telemetry changes several times per second throughout the restore.
        if (elapsed - _lastRecoveryTelemetryAt >= 0.48)
        {
            _lastRecoveryTelemetryAt = elapsed;
            var liveTelemetry = new[]
            {
                "[BUS] REBUILDING ROUTE TABLE  /  PACKETS REPLAYED",
                "[CORE] VOLTAGE STABILIZATION  /  PHASE LOCK ACTIVE",
                "[MEM] CHECKSUM STREAM  /  NO DATA LOSS DETECTED",
                "[SEC] FIREWALL RULESET RELOADED  /  SIGNATURE MATCH",
                "[SYNC] CLOCK DRIFT CORRECTION  /  CHANNEL ALIGNED",
                "[IO] RECOVERY BUFFER DRAINING  /  THROUGHPUT NOMINAL",
                "[AUTH] TRUST CHAIN REVALIDATION  /  CERTIFICATE OK",
                "[GRID] POWER DISTRIBUTION  /  LOAD BALANCED",
                "[SCAN] SEARCHING RESIDUAL PROCESS  /  TRACE FOUND",
                "[DEF] DEFENSE MATRIX RECONSTRUCTION  /  LIVE"
            };
            RecoveryLog.Text = liveTelemetry[_recoveryTelemetryIndex++ % liveTelemetry.Length];
        }

        var restoredCount = Math.Clamp((int)Math.Floor(progress / 12.5), 0, 8);
        RecoveryStageCount.Text = $"{restoredCount:00} / 08";
        var sectorNames = new[]
        {
            "MEMORY ARCHIVE", "LOGIC ENGINE", "HISTORY ARCHIVE", "PATTERN MATRIX",
            "AUDIO CHANNEL", "TEAM LINK", "LIGHT SOURCE", "ANTIOCHUS CORE"
        };
        RecoveryCurrentSector.Text = restoredCount >= 8
            ? "ANTIOCHUS ISOLATED"
            : $"RECONNECTING  /  {sectorNames[restoredCount]}";

        if (restoredCount == _lastRecoveryNodeCount)
            return;

        var previousCount = _lastRecoveryNodeCount;
        _lastRecoveryNodeCount = restoredCount;

        for (var i = 0; i < _recoveryTiles.Length; i++)
        {
            var restored = i < restoredCount;
            var restoring = i == restoredCount && restoredCount < 8;

            _recoveryStatuses[i].Text = restored ? "ONLINE  /  VERIFIED" : restoring ? "RECONNECTING..." : "LOCKED";
            _recoveryStatuses[i].Foreground = restored
                ? new SolidColorBrush(Color.FromRgb(130, 255, 216))
                : restoring
                    ? new SolidColorBrush(Color.FromRgb(255, 216, 137))
                    : new SolidColorBrush(Color.FromRgb(255, 116, 135));

            _recoveryTiles[i].Background = restored
                ? new SolidColorBrush(Color.FromArgb(155, 18, 76, 67))
                : restoring
                    ? new SolidColorBrush(Color.FromArgb(165, 89, 63, 30))
                    : new SolidColorBrush(Color.FromArgb(155, 11, 29, 42));

            _recoveryTiles[i].BorderBrush = restored
                ? new SolidColorBrush(Color.FromRgb(85, 224, 184))
                : restoring
                    ? new SolidColorBrush(Color.FromRgb(204, 160, 83))
                    : new SolidColorBrush(Color.FromRgb(60, 104, 117));

            _recoveryTiles[i].Opacity = restored ? 1.0 : restoring ? 1.0 : 0.68;
        }

        if (restoredCount > previousCount)
        {
            var activatedIndex = restoredCount - 1;
            if (activatedIndex >= 0)
                PulseRecoveryNode(activatedIndex);

            RecoveryLog.Text = restoredCount switch
            {
                1 => "[RESTORE] MEMORY ARCHIVE RECONNECTED  /  CHECKSUM OK",
                2 => "[RESTORE] LOGIC ENGINE RECONNECTED  /  INTEGRITY OK",
                3 => "[RESTORE] HISTORY ARCHIVE RECONNECTED  /  INDEX OK",
                4 => "[RESTORE] PATTERN MATRIX ONLINE  /  SIGNAL CLEAN",
                5 => "[RESTORE] AUDIO CHANNEL RESTORED  /  CLOCK SYNC OK",
                6 => "[RESTORE] TEAM LINK ESTABLISHED  /  ALL USERS SYNCED",
                7 => "[RESTORE] LIGHT SOURCE RECONNECTED  /  OUTPUT STABLE",
                _ => "[RESTORE] ANTIOCHUS CORE ISOLATED  /  ALL DEFENSES VERIFIED"
            };
        }

        RecoveryStatus.Text = restoredCount switch
        {
            0 => "מתבצע שחזור של ארכיון הזיכרון. מאמתים את שלמות הנתונים...",
            1 => "ארכיון הזיכרון חזר. מחברים את מנוע הלוגיקה...",
            2 => "מנוע הלוגיקה פעיל. משחזרים את ארכיון ההיסטוריה...",
            3 => "ההיסטוריה חזרה. מזהים מחדש את תבניות ההגנה...",
            4 => "מטריצת התבניות פעילה. מחזירים את ערוץ השמע...",
            5 => "ערוץ השמע חזר. מסנכרנים את חיבור הצוות...",
            6 => "כל חברי הצוות מחוברים. מחזירים את מקור האור...",
            7 => "האור חזר. מבודדים את ליבת אנטיוכוס...",
            _ => "כל שמונת מנגנוני ההגנה חזרו. הליבה מבודדת."
        };

        if (restoredCount == 8)
        {
            RecoveryHeadline.Text = "האור חוזר. אנטיוכוס מבודד.";
            RecoveryNarrative.Text = "שמונת מנגנוני ההגנה שוחזרו ואומתו. כל הערוצים פעילים. הליבה הזרה נותקה מהמערכת.";
        }
    }

    private void FinishSequence()
    {
        if (_finished)
            return;

        _finished = true;
        _running = false;
        _timer.Stop();

        RecoveryProgress.Value = 100;
        RecoveryPercent.Text = "100%";
        RecoveryCorePercent.Text = "100%";
        RecoveryStageCount.Text = "08 / 08";
        RecoveryCurrentSector.Text = "ANTIOCHUS ISOLATED";
        RecoveryHeadline.Text = "המערכת חזרה לחיים.";
        RecoveryNarrative.Text = "כל שמונת מנגנוני ההגנה משוחזרים. אנטיוכוס מבודד. מבצע האור האחרון מוכן להתחיל.";
        RecoveryStatus.Text = "ALL 8 DEFENSE NODES ONLINE  /  ANTIOCHUS ISOLATED";
        RecoveryLog.Text = "[SYSTEM] RESTORE COMPLETE  /  AWAITING HUMAN COMMAND";
        _voice.Speak("המערכת חזרה לחיים. אנטיוכוס מבודד. מבצע האור האחרון מוכן להתחיל.");
        _ = _sound.PlayAsync("success", 0.68);
        TriggerFlash(0.45);

        StartPanel.Visibility = Visibility.Visible;
        StartPanel.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.2))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void MissionClock_TimeChanged(object? sender, EventArgs e) => UpdateMissionClockHud();

    private void MissionClock_TimeExpired(object? sender, EventArgs e)
    {
        UpdateMissionClockHud();
        RecoveryStatus.Text = "00:00 — הזמן להצלת המחשב אזל. המבצע ננעל.";
        StartButton.Content = "הזמן אזל — המבצע ננעל";
        StartButton.IsEnabled = false;
    }

    private void UpdateMissionClockHud()
    {
        if (OperationClockBadge is null || OperationClockText is null)
            return;

        if (!_missionClock.IsStarted)
        {
            OperationClockBadge.Visibility = Visibility.Collapsed;
            return;
        }

        OperationClockBadge.Visibility = Visibility.Visible;
        var totalSeconds = Math.Max(0, (int)Math.Ceiling(_missionClock.Remaining.TotalSeconds));
        OperationClockText.Text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
        OperationClockText.Foreground = totalSeconds <= 300
            ? new SolidColorBrush(Color.FromRgb(255, 105, 117))
            : new SolidColorBrush(Color.FromRgb(255, 213, 139));
        OperationClockLabel.Text = totalSeconds <= 300
            ? "דחוף — פחות מחמש דקות"
            : "הזמן שנותר להצלת המחשב";
    }

    private void StartButton_Click(object sender, RoutedEventArgs e) =>
        OpenTeamSetupAndPuzzle();

    private bool _teamSetupCompleted;
    private bool _puzzleOneCompleted;
    private bool _puzzleTwoCompleted;
    private bool _puzzleThreeCompleted;

    private void OpenTeamSetupAndPuzzle()
    {
        _timer.Stop();
        _running = false;
        _voice.Cancel();
        _sound.StopAll();

        try
        {
            if (!_teamSetupCompleted)
            {
                RecoveryStatus.Text = "פותחים את רישום הצוות ואימות הפנים...";
                var teamWindow = new TeamSetupWindow { Owner = this };
                var teamResult = teamWindow.ShowDialog();
                if (teamResult != true)
                {
                    RecoveryStatus.Text = "רישום הצוות לא הושלם. אפשר לנסות שוב.";
                    return;
                }

                _teamSetupCompleted = true;
            }

            if (!_puzzleOneCompleted)
            {
                StartButton.IsEnabled = false;
                StartButton.Content = "פותח את MIRROR-01...";
                RecoveryStatus.Text = "הצוות מוכן. פותחים את חידת כתב המראה.";
                _ = _sound.PlayAsync("confirm", 0.55);

                var puzzleOne = new PuzzleOneWindow { Owner = this };
                if (puzzleOne.ShowDialog() != true && !puzzleOne.WasSolved)
                {
                    RecoveryStatus.Text = _missionClock.IsExpired
                        ? "הזמן אזל במהלך MIRROR-01. המבצע נעול."
                        : "MIRROR-01 נסגר לפני השלמה. אפשר להמשיך מאותה חידה; השעון לא מתאפס.";
                    StartButton.Content = _missionClock.IsExpired ? "הזמן אזל — המבצע ננעל" : "המשך ל-MIRROR-01";
                    StartButton.IsEnabled = !_missionClock.IsExpired;
                    return;
                }

                _puzzleOneCompleted = true;
                RecoveryStatus.Text = "MIRROR-01 הושלם. הנר הראשון הודלק וחותם SUN-SEAL-01 חולץ.";
                _ = _sound.PlayAsync("success", 0.72);
            }

            if (!_puzzleTwoCompleted)
            {
                StartButton.IsEnabled = false;
                StartButton.Content = "פותח את ARCHIVE-02...";
                RecoveryStatus.Text = "חותם השמש אומת. פותחים את גנזך החשמונאים ARCHIVE-02...";
                _ = _sound.PlayAsync("riser", 0.45);

                var puzzleTwo = new PuzzleTwoWindow { Owner = this };
                if (puzzleTwo.ShowDialog() == true || puzzleTwo.WasSolved)
                {
                    _puzzleTwoCompleted = true;
                    RecoveryStatus.Text = "ARCHIVE-02 הושלם. חותם הגנזך ARCHIVE-SEAL-02 חולץ. שני נרות דולקים.";
                    _ = _sound.PlayAsync("success", 0.82);
                }
                else
                {
                    RecoveryStatus.Text = _missionClock.IsExpired
                        ? "הזמן אזל במהלך ARCHIVE-02. המבצע נעול."
                        : "ARCHIVE-02 נסגר. אפשר לפתוח אותו שוב; השעון ימשיך מאותה נקודה.";
                    StartButton.Content = _missionClock.IsExpired ? "הזמן אזל — המבצע ננעל" : "המשך ל-ARCHIVE-02";
                    StartButton.IsEnabled = !_missionClock.IsExpired;
                    return;
                }
            }

            if (_puzzleThreeCompleted)
            {
                RecoveryStatus.Text = "שלוש החידות הראשונות הושלמו. שלושה נרות דולקים.";
                StartButton.Content = "שלוש החידות הושלמו";
                StartButton.IsEnabled = false;
                return;
            }

            StartButton.IsEnabled = false;
            StartButton.Content = "פותח את NEURAL MAZE...";
            RecoveryStatus.Text = "חותם הגנזך אומת. פותחים את מבוך הליבה NEURAL MAZE...";
            _ = _sound.PlayAsync("riser", 0.52);

            var puzzleThree = new PuzzleThreeWindow { Owner = this };
            if (puzzleThree.ShowDialog() == true || puzzleThree.WasSolved)
            {
                _puzzleThreeCompleted = true;
                RecoveryStatus.Text = "NEURAL MAZE הושלם. חותם MAZE-SEAL-03 חולץ. שלושה נרות דולקים.";
                StartButton.Content = "שלוש החידות הושלמו";
                StartButton.IsEnabled = false;
                _ = _sound.PlayAsync("success", 0.9);
            }
            else
            {
                RecoveryStatus.Text = _missionClock.IsExpired
                    ? "הזמן אזל במהלך NEURAL MAZE. המבצע נעול."
                    : "NEURAL MAZE נסגר. אפשר לפתוח אותו שוב; השעון ממשיך לרדת.";
                StartButton.Content = _missionClock.IsExpired ? "הזמן אזל — המבצע ננעל" : "המשך ל-NEURAL MAZE";
                StartButton.IsEnabled = !_missionClock.IsExpired;
            }
        }
        catch (Exception ex)
        {
            RecoveryStatus.Text = "הייתה תקלה בפתיחת שלב. פרטי התקלה הוצגו למפעיל.";
            StartButton.Content = _missionClock.IsExpired ? "הזמן אזל — המבצע ננעל" : "נסה לפתוח שוב";
            StartButton.IsEnabled = !_missionClock.IsExpired;
            MessageBox.Show(this,
                "לא הצלחנו לפתוח את אחד מחלונות המשחק. המשחק הראשי נשאר פתוח והשעון לא אופס.\n\n" + ex,
                "ANTIOCHUS 2.0 — שגיאה בפתיחת שלב",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OpenPuzzleDirectForTesting()
    {
        _timer.Stop();
        _running = false;
        _voice.Cancel();
        _sound.StopAll();

        var puzzleWindow = new PuzzleOneWindow { Owner = this };
        var result = puzzleWindow.ShowDialog();
        RecoveryStatus.Text = result == true || puzzleWindow.WasSolved
            ? "מצב בדיקות: MIRROR-01 הושלם וחותם השמש נשמר."
            : "מצב בדיקות: המשימה נסגרה בלי השלמה.";
    }

    private void OpenPuzzleTwoDirectForTesting()
    {
        _timer.Stop();
        _running = false;
        _voice.Cancel();
        _sound.StopAll();

        var puzzleWindow = new PuzzleTwoWindow { Owner = this };
        var result = puzzleWindow.ShowDialog();
        RecoveryStatus.Text = result == true || puzzleWindow.WasSolved
            ? "מצב בדיקות: ARCHIVE-02 הושלם וחותם הגנזך נשמר."
            : "מצב בדיקות: ARCHIVE-02 נסגר לפני השלמה.";
    }

    private void OpenPuzzleThreeDirectForTesting()
    {
        _timer.Stop();
        _running = false;
        _voice.Cancel();
        _sound.StopAll();

        var puzzleWindow = new PuzzleThreeWindow { Owner = this };
        var result = puzzleWindow.ShowDialog();
        RecoveryStatus.Text = result == true || puzzleWindow.WasSolved
            ? "מצב בדיקות: NEURAL MAZE הושלם וחותם MAZE-SEAL-03 נשמר."
            : "מצב בדיקות: NEURAL MAZE נסגר לפני השלמה.";
    }

    private void Voice_SpeechUnavailable()
    {
        if (_speechUnavailableShown)
            return;

        _speechUnavailableShown = true;
        Dispatcher.BeginInvoke(() =>
        {
            if (StorySubtitle is not null)
                StorySubtitle.Text = "לא נמצא קול עברי מותקן. פתחו בהגדרות Windows: נגישות > קורא טקסטים > הוסף קולות מדור קודם > הוסף קולות > עברית.";
        });
    }

    private void StopRecoveryVisuals()
    {
        RecoveryOuterRing.BeginAnimation(RotateTransform.AngleProperty, null);
        RecoveryMiddleRing.BeginAnimation(RotateTransform.AngleProperty, null);
        RecoveryInnerRing.BeginAnimation(RotateTransform.AngleProperty, null);
        RecoveryCoreHalo.BeginAnimation(OpacityProperty, null);
        if (RecoveryCorePulseRing.RenderTransform is ScaleTransform scale)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (_testMode && e.Key == Key.F6)
        {
            // Direct jump to participant enrollment / identity verification.
            OpenTeamSetupAndPuzzle();
            e.Handled = true;
            return;
        }

        if (_testMode && e.Key == Key.F7)
        {
            // Skip the cinematic and recovery sequence; show the normal Start button.
            _timer.Stop();
            _running = false;
            _voice.Cancel();
            _sound.StopAll();
            ShowOnly(RecoveryScene);
            Takeover.Visibility = Visibility.Visible;
            FinishSequence();
            e.Handled = true;
            return;
        }

        if (_testMode && e.Key == Key.F8)
        {
            // Open MIRROR-01 directly; the puzzle window exposes additional test controls.
            OpenPuzzleDirectForTesting();
            e.Handled = true;
            return;
        }

        if (_testMode && e.Key == Key.F9)
        {
            // Open ARCHIVE-02 directly for a focused QR/logic mission test.
            OpenPuzzleTwoDirectForTesting();
            e.Handled = true;
            return;
        }

        if (_testMode && e.Key == Key.F10)
        {
            // Open NEURAL MAZE directly for a focused maze mission test.
            OpenPuzzleThreeDirectForTesting();
            e.Handled = true;
            return;
        }

        if (_testMode && e.Key == Key.F1)
        {
            MessageBox.Show(this,
                "קיצורי בדיקה:\nF6 — קפיצה ישירה להרשמת/אימות הצוות\nF7 — דילוג על הפתיח והשחזור\nF8 — פתיחת MIRROR-01 ישירות\nF9 — פתיחת ARCHIVE-02 ישירות\nF10 — פתיחת NEURAL MAZE ישירות\nF5 — הפעלה מחדש של הפתיח",
                "ANTIOCHUS 2.0 — מצב בדיקות",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            e.Handled = true;
            return;
        }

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
        _recoveryStarted = false;
        _lastRecoveryNodeCount = -1;
        _logs.Clear();

        StartButton.IsEnabled = true;
        StartButton.Content = "התחלת המשחק";
        StartPanel.BeginAnimation(OpacityProperty, null);
        StartPanel.Opacity = 0;
        StartPanel.Visibility = Visibility.Collapsed;
        SafeExit.Visibility = Visibility.Collapsed;
        Takeover.Visibility = Visibility.Collapsed;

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
        RecoveryProgress.Value = 0;
        RecoveryPercent.Text = "00%";
        RecoveryCorePercent.Text = "00%";
        RecoveryStageCount.Text = "00 / 08";
        RecoveryCurrentSector.Text = "AWAITING CORE LINK";
        RecoveryParticlesCanvas.Children.Clear();
        _recoveryParticles.Clear();
        StopRecoveryVisuals();
        CrtOverlay.Opacity = 0.85;
        CinematicVignette.Opacity = 0.72;
        RecoveryHeadline.Text = "פרוטוקול שחזור הופעל.";
        RecoveryNarrative.Text = "מתחברים מחדש לשמונה מנגנוני ההגנה.";
        RecoveryStatus.Text = "מחכה לאישור ליבת המערכת...";
        RecoveryLog.Text = "[RECOVERY] INITIALIZING HANDSHAKE...";
        foreach (var status in _recoveryStatuses)
            status.Text = "LOCKED";
        foreach (var tile in _recoveryTiles)
        {
            tile.Background = new SolidColorBrush(Color.FromArgb(38, 200, 55, 81));
            tile.BorderBrush = new SolidColorBrush(Color.FromRgb(113, 57, 71));
            tile.Opacity = 0.68;
        }
        BeginTakeover();
    }

    private void Resume_Click(object sender, RoutedEventArgs e) =>
        SafeExit.Visibility = Visibility.Collapsed;

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _missionClock.TimeChanged -= MissionClock_TimeChanged;
        _missionClock.TimeExpired -= MissionClock_TimeExpired;
        _voice.Dispose();
        _sound.Dispose();
    }
}