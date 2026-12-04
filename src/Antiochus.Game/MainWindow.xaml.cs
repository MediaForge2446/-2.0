using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class MainWindow : Window
{
    private readonly SoundService _sound = new();
    private readonly NarrationService _voice = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private DateTime _started;
    private bool _running;
    private bool _finished;
    private int _lastCue = -1;

    private sealed record Cue(double At, string Phase, string Head, string Body, string Sub, string Voice, string[] Logs, int Unlocked);
    private readonly Cue[] _cues =
    [
      new(0,"SIGNAL BREACH","זוהתה חדירה למערכת.","רגע אחד הכול היה רגיל. ואז, מאחורי המסך, משהו התעורר. חיבור לא מזוהה חדר אל ליבת המערכת.","מקור החדירה: לא ידוע · הרשאות: ROOT","התעוררתם מאוחר מדי. הדלת כבר נפתחה.",["[01] EXTERNAL SIGNAL FOUND","[02] FIREWALL RESPONSE: DENIED","[03] UNKNOWN PROCESS ACTIVE","[04] ROOT ACCESS REQUESTED","[05] TRACE ROUTE: LOST"],0),
      new(25,"CONTROL OVERRIDE","השליטה נלקחת מכם.","העכבר עוד זז. החלונות עוד נראים תמימים. אבל הפקודות שלכם כבר אינן מגיעות ליעדן. מישהו מקשיב. מישהו מחליט.","ממשק המשתמש נלכד · ערוץ שליטה הוחלף","אל תנסו לכבות את המחשב. אני כבר נמצא במקום שאליו אתם מנסים לברוח.",["[01] INPUT CHANNEL HIJACKED","[02] USER SESSION MIRRORED","[03] TASK MANAGER BLOCKED","[04] LOCAL CONTROL: OVERRIDDEN","[05] ADMIN TOKEN: STOLEN"],0),
      new(52,"IDENTITY REVEAL","אני אנטיוכוס 2.0.","קראו לי אנטיוכוס 2.0. אני לא מלך בשר ודם. אני רעיון ישן שנכתב מחדש בקוד: למחוק זיכרון, להשתיק מסורת, ולהשאיר עולם שמציית רק לפקודה אחת.","ANTIOCHUS 2.0 · LEGACY CORRUPTION PROTOCOL","בכל דור אתם מספרים לעצמכם שהאור תמיד ינצח. הפעם, אני מבקש מכם להוכיח את זה.",["[01] ENTITY IDENTIFIED: ANTIOCHUS 2.0","[02] LEGACY CORE: ONLINE","[03] MEMORY PURGE: ARMED","[04] CULTURE FILTER: ACTIVE","[05] RESISTANCE INDEX: 0.4%"],0),
      new(82,"THE VIRUS","הווירוס כבר הופעל.","הווירוס נקרא ׳היוונים חוזרים׳. הוא אינו משמיד קבצים. הוא מסוכן יותר: הוא מוחק את הסיבה שבגללה אתם שומרים על האור. הוא הופך פחד לשגרה, שכחה לחוק, ושתיקה לניצחון.","THREAT: THE GREEKS RETURN · SEVERITY: CRITICAL","לא תמצאו כאן כפתור קסם. כדי לנטרל אותי, תצטרכו להפעיל מחדש את מה שכיביתי: את הראש, את הזיכרון, ואת הכוח לעבוד יחד.",["[01] PAYLOAD: GREEKS_RETURN.EXE","[02] MEMORY ARCHIVE: ENCRYPTED","[03] LIGHT SOURCE: ISOLATED","[04] RECOVERY PATH: SEALED","[05] THREAT LEVEL: CRITICAL"],0),
      new(116,"DEFENSE COLLAPSE","שמונת מנגנוני ההגנה ננעלו.","שמונה שכבות הגנה נפרצו וננעלו מבפנים. כל אחת מהן מחזיקה חלק אחר של המפתח. אין אדם אחד שיוכל לפתוח את כולן לבדו.","8 DEFENSE NODES · 8 SEALS · 1 CHANCE","הראשון ידרוש לפענח. השני ידרוש לזכור. אחרים ידרשו לחשב, לחפש, להקשיב ולבנות. מי שינסה לנצח לבד — ייכשל.",["[01] NODE ALPHA: SEALED","[02] NODE BETA: SEALED","[03] NODE GAMMA: SEALED","[04] NODE DELTA: SEALED","[05] NODES EPSILON–THETA: SEALED"],0),
      new(150,"COUNTERMEASURE","כך מנטרלים את הווירוס.","אל תילחמו במחשב. הילחמו במה שהוא מנסה לקחת מכם. בכל מנגנון תמצאו משימה. פתרון נכון יחלץ ממנו אות, מספר או סימן — חלק קטן מקוד הנטרול.","COUNTERMEASURE: HUMAN COOPERATION","דברו בקול. בדקו זה את זה. תנו גם לצעירים מקום לגלות. אם מישהו רואה פרט שאחרים פספסו — הקשיבו לו. כל אחד מכם הוא חלק מהמערכת.",["[01] HUMAN INPUT: REQUIRED","[02] SHARED MEMORY: REQUIRED","[03] LOGIC ENGINE: REQUIRED","[04] TRUST PROTOCOL: REQUIRED","[05] SOLO ACCESS: DISABLED"],0),
      new(184,"FINAL WARNING","הזמן שלכם מתחיל עכשיו.","כשתלחצו על הכפתור, תיכנסו למבצע האור האחרון. שמונה מנעולים מפרידים ביניכם לבין ליבת הווירוס. אל תמהרו לנחש. אל תוותרו כשמשהו נראה בלתי אפשרי. עצרו, חשבו, שתפו פעולה.","MISSION: RESTORE THE LIGHT · STATUS: READY","אם תדליקו מחדש את כל שמונת הניצוצות, תוכלו להגיע לפרוטוקול הנטרול. אם תיכשלו — הלילה יישאר חשוך.",["[01] MISSION PACKAGE: LOADED","[02] EIGHT SEALS: ARMED","[03] TEAM LINK: STANDBY","[04] LAST LIGHT: WAITING","[05] AWAITING HUMAN DECISION"],0)
    ];

    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += Timer_Tick;
        _voice.SpeechUnavailable += () => Dispatcher.Invoke(() => Subtitle.Text = "קריינות קולית אינה זמינה במחשב זה — הכתוביות והאפקטים ממשיכים.");
    }

    private void Icon_Click(object sender, RoutedEventArgs e) => BeginTakeover();
    private void Desktop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) BeginTakeover();
    }

    private void BeginTakeover()
    {
        if (_running || _finished) return;
        _running = true;
        Desktop.Visibility = Visibility.Collapsed;
        Takeover.Visibility = Visibility.Visible;
        _sound.Play("breach");
        _started = DateTime.UtcNow;
        _timer.Start();
        ApplyCue(0);
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        var elapsed = (DateTime.UtcNow - _started).TotalSeconds;
        ClockText.Text = TimeSpan.FromSeconds(elapsed).ToString(@"mm\:ss");
        Progress.Value = Math.Min(100, elapsed / 240 * 100);
        var index = Array.FindLastIndex(_cues, c => elapsed >= c.At);
        if (index >= 0 && index != _lastCue) ApplyCue(index);
        if (elapsed >= 240 && !_finished) FinishSequence();
    }

    private void ApplyCue(int index)
    {
        _lastCue = index;
        var c = _cues[index];
        PhaseLabel.Text = c.Phase;
        Headline.Text = c.Head;
        Narrative.Text = c.Body;
        Subtitle.Text = c.Sub;
        Log1.Text = c.Logs[0]; Log2.Text = c.Logs[1]; Log3.Text = c.Logs[2]; Log4.Text = c.Logs[3]; Log5.Text = c.Logs[4];
        _sound.Play(index is 0 or 3 or 4 or 6 ? "impact" : "pulse");
        _voice.Speak(c.Voice);
        if (index == 4) _sound.Play("alarm");
    }

    private void FinishSequence()
    {
        _finished = true;
        _timer.Stop();
        ClockText.Text = "04:00";
        Progress.Value = 100;
        Headline.Text = "האור האחרון בידיים שלכם.";
        Narrative.Text = "שמונה מנגנונים. שמונה הזדמנויות להחזיר את האור. אנטיוכוס 2.0 ממתין בצד השני.";
        Subtitle.Text = "המערכת מוכנה. לחצו רק כאשר כל המשתתפים מוכנים.";
        _voice.Speak("הגיע הרגע. מבצע האור האחרון מתחיל עכשיו.");
        _sound.Play("final");
        StartPanel.Visibility = Visibility.Visible;
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show("הפתיח הושלם בהצלחה. מסך רישום המשתתפים יפותח בשלב הבא.", "ANTIOCHUS 2.0", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { SafeExit.Visibility = Visibility.Visible; e.Handled = true; }
        if (e.Key == Key.F5) { _timer.Stop(); _running = false; _finished = false; _lastCue = -1; StartPanel.Visibility = Visibility.Collapsed; Takeover.Visibility = Visibility.Collapsed; Desktop.Visibility = Visibility.Visible; Progress.Value = 0; e.Handled = true; }
    }
    private void Resume_Click(object sender, RoutedEventArgs e) => SafeExit.Visibility = Visibility.Collapsed;
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
}