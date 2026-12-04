using System.Collections.ObjectModel;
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
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _desktopClockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ObservableCollection<string> _logs = new();
    private readonly Border[] _nodeTiles;
    private readonly TextBlock[] _nodeStatuses;

    private DateTime _started;
    private double _lastTelemetryAt;
    private int _lastCue = -1;
    private int _telemetryIndex;
    private bool _running;
    private bool _finished;
    private bool _speechUnavailableShown;

    private sealed record Cue(
        double At,
        string Phase,
        string Headline,
        string Body,
        string Subtitle,
        string Voice,
        string[] Logs);

    private readonly Cue[] _cues =
    [
        new(0, "01 / SIGNAL BREACH",
            "זוהתה חדירה למערכת.",
            "רגע אחד הכול היה רגיל. ואז, מאחורי המסך, משהו התעורר. חיבור לא מזוהה חדר אל ליבת המערכת.",
            "מקור החדירה: לא ידוע  ·  הרשאות: ROOT",
            "התעוררתם מאוחר מדי. מישהו כבר נמצא בתוך המערכת.",
            ["[00:00:01] EXTERNAL SIGNAL DETECTED", "[00:00:03] FIREWALL RESPONSE: DENIED", "[00:00:05] UNKNOWN PROCESS ACTIVE", "[00:00:07] TRACE ROUTE: LOST"]),
        new(25, "02 / CONTROL OVERRIDE",
            "השליטה נלקחת מכם.",
            "העכבר עוד זז. החלונות עוד נראים תמימים. אבל הפקודות שלכם כבר אינן מגיעות ליעדן. מישהו מקשיב. מישהו מחליט.",
            "ערוץ הקלט נלכד  ·  הפעלת שליטה מרחוק",
            "אל תנסו לכבות את המחשב. הפקודות שלכם כבר אינן שלכם.",
            ["[02:01:14] INPUT CHANNEL HIJACKED", "[02:01:16] USER SESSION MIRRORED", "[02:01:18] TASK MANAGER: BLOCKED", "[02:01:20] LOCAL CONTROL: OVERRIDDEN"]),
        new(52, "03 / IDENTITY REVEAL",
            "אני אנטיוכוס 2.0.",
            "אני לא מלך בשר ודם. אני רעיון ישן שנכתב מחדש בקוד: למחוק זיכרון, להשתיק מסורת, ולהשאיר עולם שמציית רק לפקודה אחת.",
            "ANTIOCHUS 2.0  ·  LEGACY CORRUPTION PROTOCOL",
            "בכל דור אתם מספרים לעצמכם שהאור ינצח. הפעם תוכיחו את זה.",
            ["[CORE] ENTITY IDENTIFIED: ANTIOCHUS 2.0", "[CORE] LEGACY PROTOCOL: ONLINE", "[CORE] MEMORY PURGE: ARMED", "[CORE] CULTURE FILTER: ACTIVE"]),
        new(82, "04 / VIRUS DEPLOYED",
            "הווירוס כבר הופעל.",
            "הווירוס נקרא ׳היוונים חוזרים׳. הוא אינו משמיד קבצים. הוא מסוכן יותר: הוא מנסה למחוק את הסיבה שבגללה אתם שומרים על האור — ולהפוך שכחה לחוק.",
            "THREAT: GREEKS_RETURN  ·  SEVERITY: CRITICAL",
            "לא תקבלו ממני פתרון מוכן. תצטרכו להחזיר בעצמכם את מה שכיביתי.",
            ["[PAYLOAD] GREEKS_RETURN.EXE: ACTIVE", "[ARCHIVE] MEMORY STORE: ENCRYPTED", "[LIGHT] SOURCE CHANNEL: ISOLATED", "[RECOVERY] ACCESS PATH: SEALED"]),
        new(116, "05 / DEFENSE COLLAPSE",
            "שמונת מנגנוני ההגנה ננעלו.",
            "שמונה שכבות הגנה נפרצו וננעלו מבפנים. כל אחת מהן מחזיקה חלק אחר של מפתח הנטרול. אין אדם אחד שיוכל לפתוח את כולן לבדו.",
            "08 DEFENSE NODES  ·  08 SEALED  ·  00 SECURED",
            "מי שינסה לנצח לבד — ייכשל. אתם תצטרכו זה את זה.",
            ["[NODE 01] ALPHA: SEALED", "[NODE 02] BETA: SEALED", "[NODE 03] GAMMA: SEALED", "[NODE 04–08] REMAINING NODES: SEALED"]),
        new(148, "06 / COUNTERMEASURE",
            "כך מנטרלים את הווירוס.",
            "בכל מנגנון תמצאו משימה. פתרון נכון יחלץ ממנו אות, מספר או סימן — חלק קטן מקוד הנטרול. רק איסוף כל החלקים יאפשר להגיע לליבה.",
            "COUNTERMEASURE  ·  HUMAN COOPERATION REQUIRED",
            "דברו בקול. בדקו זה את זה. הקשיבו גם למי שרואה פרט שאחרים פספסו.",
            ["[PROTOCOL] HUMAN INPUT: REQUIRED", "[PROTOCOL] SHARED MEMORY: REQUIRED", "[PROTOCOL] LOGIC ENGINE: REQUIRED", "[PROTOCOL] SOLO ACCESS: DISABLED"]),
        new(178, "07 / TEAM LINK",
            "אף אחד לא יוכל לעשות את זה לבד.",
            "תצטרכו לפענח, לחשב, לזכור, להקשיב, לחפש ולחבר בין רמזים. לפעמים התשובה תהיה מול העיניים — אבל רק מישהו אחר יבחין בה.",
            "TEAM LINK  ·  MULTIPLE SKILLS REQUIRED",
            "תנו לכל אחד מקום. גם רעיון שנשמע מוזר עשוי להיות החלק שחסר לכם.",
            ["[TEAM] SHARED CHANNEL: STANDBY", "[TEAM] MEMORY SYNC: REQUIRED", "[TEAM] CROSS-CHECK: ENABLED", "[TEAM] TRUST PROTOCOL: WAITING"]),
        new(207, "08 / FINAL WARNING",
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

    public MainWindow()
    {
        InitializeComponent();

        _nodeTiles = [Node01, Node02, Node03, Node04, Node05, Node06, Node07, Node08];
        _nodeStatuses = [NodeStatus01, NodeStatus02, NodeStatus03, NodeStatus04,
                         NodeStatus05, NodeStatus06, NodeStatus07, NodeStatus08];

        LogList.ItemsSource = _logs;
        _timer.Tick += Timer_Tick;
        _desktopClockTimer.Tick += (_, _) => DesktopClock.Text = DateTime.Now.ToString("HH:mm   dd/MM/yyyy");
        _voice.SpeechUnavailable += Voice_SpeechUnavailable;
        DesktopClock.Text = DateTime.Now.ToString("HH:mm   dd/MM/yyyy");
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _desktopClockTimer.Start();
    }

    private void Icon_Click(object sender, RoutedEventArgs e) => BeginTakeover();

    private void BeginTakeover()
    {
        if (_running || _finished)
            return;

        _running = true;
        _desktopClockTimer.Stop();
        Desktop.Visibility = Visibility.Collapsed;
        Takeover.Visibility = Visibility.Visible;

        _started = DateTime.UtcNow;
        _lastTelemetryAt = 0;
        _telemetryIndex = 0;
        _timer.Start();

        StartAmbientAnimations();
        _sound.Play("breach");
        ApplyCue(0);
    }

    private void StartAmbientAnimations()
    {
        if (OrbitRing.RenderTransform is RotateTransform orbit)
        {
            orbit.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(18))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                });
        }

        if (CorePulse.RenderTransform is ScaleTransform pulse)
        {
            var animation = new DoubleAnimation(0.94, 1.06, TimeSpan.FromSeconds(1.7))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            pulse.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
            pulse.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }

        if (ScanBeam.RenderTransform is TranslateTransform scan)
        {
            scan.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(-180, ActualHeight + 180, TimeSpan.FromSeconds(8))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                });
        }
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (!_running)
            return;

        var elapsed = (DateTime.UtcNow - _started).TotalSeconds;
        var safeElapsed = Math.Clamp(elapsed, 0, 240);

        ClockText.Text = TimeSpan.FromSeconds(safeElapsed).ToString(@"mm\:ss");
        Progress.Value = safeElapsed / 240d * 100d;
        ProgressPercent.Text = $"{(int)Progress.Value:00}%";

        var cueIndex = Array.FindLastIndex(_cues, cue => elapsed >= cue.At);
        if (cueIndex >= 0 && cueIndex != _lastCue)
            ApplyCue(cueIndex);

        if (elapsed - _lastTelemetryAt >= 3.25 && elapsed < 238)
        {
            _lastTelemetryAt = elapsed;
            AddLog(_telemetry[_telemetryIndex % _telemetry.Length]);
            _telemetryIndex++;
        }

        UpdateNodePulse(elapsed);

        if (elapsed >= 240)
            FinishSequence();
    }

    private void ApplyCue(int index)
    {
        _lastCue = index;
        var cue = _cues[index];

        StoryBlock.BeginAnimation(OpacityProperty, null);
        StoryBlock.Opacity = 0;
        PhaseLabel.Text = cue.Phase;
        Headline.Text = cue.Headline;
        Narrative.Text = cue.Body;
        Subtitle.Text = cue.Subtitle;

        _logs.Clear();
        foreach (var line in cue.Logs)
            AddLog(line);

        UpdateNodeState(index >= 4);
        StoryBlock.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(850))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

        _sound.Play(index switch
        {
            0 => "breach",
            1 => "impact",
            3 => "alarm",
            7 => "final",
            _ => "pulse"
        });

        _voice.Speak(cue.Voice);
    }

    private void UpdateNodeState(bool locked)
    {
        for (var i = 0; i < _nodeTiles.Length; i++)
        {
            _nodeStatuses[i].Text = locked ? "SEALED" : "SCANNING";
            _nodeStatuses[i].Foreground = locked
                ? new SolidColorBrush(Color.FromRgb(255, 104, 128))
                : new SolidColorBrush(Color.FromRgb(130, 152, 174));
            _nodeTiles[i].Background = locked
                ? new SolidColorBrush(Color.FromArgb(48, 255, 58, 88))
                : new SolidColorBrush(Color.FromArgb(25, 116, 164, 190));
            _nodeTiles[i].BorderBrush = locked
                ? new SolidColorBrush(Color.FromRgb(111, 54, 69))
                : new SolidColorBrush(Color.FromRgb(54, 77, 97));
        }
    }

    private void UpdateNodePulse(double elapsed)
    {
        var activeNode = (int)(elapsed / 1.2) % _nodeTiles.Length;
        for (var i = 0; i < _nodeTiles.Length; i++)
        {
            var pulse = i == activeNode ? 0.72 + (Math.Sin(elapsed * 5) + 1) * 0.12 : 0.76;
            _nodeTiles[i].Opacity = pulse;
        }
    }

    private void AddLog(string line)
    {
        _logs.Add(line);
        while (_logs.Count > 7)
            _logs.RemoveAt(0);
    }

    private void FinishSequence()
    {
        if (_finished)
            return;

        _finished = true;
        _running = false;
        _timer.Stop();

        ClockText.Text = "04:00";
        Progress.Value = 100;
        ProgressPercent.Text = "100%";
        Headline.Text = "האור האחרון בידיים שלכם.";
        Narrative.Text = "שמונה מנגנונים. שמונה הזדמנויות להחזיר את האור. אנטיוכוס 2.0 ממתין בצד השני.";
        Subtitle.Text = "המערכת מוכנה. לחצו רק כאשר כל המשתתפים נמצאים יחד.";
        _voice.Speak("הגיע הרגע. מבצע האור האחרון מתחיל עכשיו.");
        _sound.Play("final");

        StartPanel.Visibility = Visibility.Visible;
        StartPanel.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.15))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        // The requested scope ends here. Do not open registration or puzzle screens yet.
        StartButton.IsEnabled = false;
        StartButton.Content = "הצוות מוכן";
        Subtitle.Text = "נקודת הכניסה מוכנה. המשך המשחק יתווסף בשלב הבא.";
        _sound.Play("confirm");
    }

    private void Voice_SpeechUnavailable()
    {
        if (_speechUnavailableShown)
            return;

        _speechUnavailableShown = true;
        Dispatcher.BeginInvoke(() =>
            Subtitle.Text = "לא נמצא קול עברי מותקן במחשב זה. הכתוביות והאפקטים ממשיכים.");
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
        _telemetryIndex = 0;
        _logs.Clear();

        StartButton.IsEnabled = true;
        StartButton.Content = "התחלת המשחק";
        StartPanel.BeginAnimation(OpacityProperty, null);
        StartPanel.Opacity = 0;
        StartPanel.Visibility = Visibility.Collapsed;
        Takeover.Visibility = Visibility.Collapsed;
        Desktop.Visibility = Visibility.Visible;
        Progress.Value = 0;
        ProgressPercent.Text = "00%";
        ClockText.Text = "00:00";
        StoryBlock.Opacity = 1;
        UpdateNodeState(false);

        _desktopClockTimer.Start();
    }

    private void Resume_Click(object sender, RoutedEventArgs e) =>
        SafeExit.Visibility = Visibility.Collapsed;

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _desktopClockTimer.Stop();
        _voice.Dispose();
        _sound.Dispose();
    }
}