using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Antiochus.Game.Services;
using OpenCvSharp;

namespace Antiochus.Game;

public partial class TeamSetupWindow : System.Windows.Window
{
    private const int EnrollmentSampleCount = 12;
    private const int RecognitionHitCount = 7;
    private const double MatchThreshold = 0.43;
    private const double AmbiguityMargin = 0.065;
    private const double DuplicateWarningThreshold = 0.49;

    private readonly FaceProfileStore _store = new();
    private readonly List<FaceProfile> _profiles = [];
    private readonly List<float[]> _samples = [];
    private readonly DispatcherTimer _cameraTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };

    private VideoCapture? _camera;
    private Mat? _frame;
    private FaceDetectorYN? _detector;
    private FaceRecognizerSF? _recognizer;
    private bool _cameraReady;
    private bool _enrolling;
    private bool _completed;
    private DateTime _lastSampleUtc = DateTime.MinValue;
    private DateTime _lastRecognitionSampleUtc = DateTime.MinValue;
    private string? _candidateNickname;
    private string? _pendingIdentityNickname;
    private string? _rejectedNickname;
    private int _matchHits;

    public TeamSetupWindow()
    {
        InitializeComponent();
        _profiles.AddRange(_store.Load());
        RefreshTeamList();
        ScanProgress.Maximum = EnrollmentSampleCount;
        _cameraTimer.Tick += CameraTimer_Tick;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        FinishButton.IsEnabled = false;
        NotMeButton.IsEnabled = false;

        try
        {
            var modelFolder = Path.Combine(AppContext.BaseDirectory, "Assets", "Models");
            var detectorPath = Path.Combine(modelFolder, "face_detection_yunet_2023mar.onnx");
            var recognizerPath = Path.Combine(modelFolder, "face_recognition_sface_2021dec.onnx");
            if (!File.Exists(detectorPath) || !File.Exists(recognizerPath))
                throw new FileNotFoundException("מודלי זיהוי הפנים חסרים בחבילת המשחק.");

            _detector = FaceDetectorYN.Create(
                detectorPath, "", new OpenCvSharp.Size(640, 480), 0.82f, 0.3f, 5000);
            _recognizer = FaceRecognizerSF.Create(recognizerPath, "");
            _frame = new Mat();

            _camera = new VideoCapture(0, VideoCaptureAPIs.DSHOW);
            if (!_camera.IsOpened())
            {
                _camera.Dispose();
                _camera = new VideoCapture(0, VideoCaptureAPIs.MSMF);
            }

            if (!_camera.IsOpened())
                throw new InvalidOperationException("Windows לא הצליח לפתוח מצלמה. בדקו חיבור והרשאות מצלמה.");

            _camera.Set(VideoCaptureProperties.FrameWidth, 640);
            _camera.Set(VideoCaptureProperties.FrameHeight, 480);
            _cameraReady = true;
            CameraUnavailable.Visibility = Visibility.Collapsed;
            StartCameraScanAnimation();
            CameraState.Text = "CAMERA ONLINE";
            CameraOverlay.Text = "הביטו אל המצלמה";
            MatchOverlay.Text = "WAITING FOR ONE FACE";
            ScanStatus.Text = "המצלמה פעילה. זיהוי אפשרי יוצג לאישור לפני הכניסה למשחק.";
            _cameraTimer.Start();
        }
        catch (Exception ex)
        {
            CameraUnavailable.Visibility = Visibility.Visible;
            CameraState.Text = "CAMERA OFFLINE";
            CameraOverlay.Text = "אין חיבור למצלמה";
            ScanStatus.Text = ex.Message;
            RecognitionStatus.Text = "כדי להמשיך במשחק נדרשת מצלמה פעילה ורישום פנים.";
            EnrollButton.IsEnabled = false;
        }
    }

    private void StartCameraScanAnimation()
    {
        if (ScanSweep.RenderTransform is not System.Windows.Media.TranslateTransform transform)
            return;

        transform.BeginAnimation(
            System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 478, TimeSpan.FromSeconds(3.2))
            {
                AutoReverse = true,
                RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
                EasingFunction = new System.Windows.Media.Animation.SineEase
                {
                    EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut
                }
            });
    }

    private void CameraTimer_Tick(object? sender, EventArgs e)
    {
        if (!_cameraReady || _camera is null || _frame is null ||
            _detector is null || _recognizer is null)
            return;

        try
        {
            if (!_camera.Read(_frame) || _frame.Empty())
                return;

            using var faces = new Mat();
            _detector.Detect(_frame, faces);
            var faceCount = faces.Rows;

            if (faceCount != 1)
            {
                CameraOverlay.Text = faceCount == 0
                    ? "לא זוהו פנים — התמקמו מול המצלמה"
                    : "זוהו כמה אנשים — יש להישאר לבד בפריים";
                MatchOverlay.Text = "FACE COUNT  /  " + faceCount;
                if (_enrolling)
                    ScanStatus.Text = "לרישום יש להישאר לבד מול המצלמה.";
                ClearPendingMatch();
            }
            else
            {
                using var faceRow = faces.Row(0);
                using var aligned = new Mat();
                using var feature = new Mat();
                _recognizer.AlignCrop(_frame, faceRow, aligned);
                _recognizer.Feature(aligned, feature);
                var vector = ReadFeature(feature);

                if (_enrolling)
                    CaptureEnrollmentSample(vector);
                else
                    RecognizeKnownMember(vector);
            }

            Cv2.ImEncode(".jpg", _frame, out var bytes);
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            CameraPreview.Source = bitmap;
        }
        catch (Exception ex)
        {
            StopEnrollment();
            ClearPendingMatch();
            ScanStatus.Text = "שגיאה בקריאת המצלמה: " + ex.Message;
        }
    }

    private static float[] ReadFeature(Mat feature)
    {
        if (feature.Empty() || feature.Total() != 128)
            throw new InvalidOperationException("מודל זיהוי הפנים החזיר תבנית לא תקינה.");

        var vector = new float[128];
        for (var i = 0; i < vector.Length; i++)
            vector[i] = feature.At<float>(0, i);
        return vector;
    }

    private void RecognizeKnownMember(float[] current)
    {
        var eligibleProfiles = _profiles
            .Where(profile => profile.HasReliableSamples &&
                !string.Equals(profile.Nickname, _rejectedNickname, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (eligibleProfiles.Count == 0)
        {
            ClearPendingMatch();
            CameraOverlay.Text = _profiles.Count == 0
                ? "פנים זוהו — נדרש רישום"
                : "נדרש לעדכן את פרופיל הצוות";
            MatchOverlay.Text = "ENROLLMENT OR PROFILE UPDATE REQUIRED";
            RecognitionStatus.Text = _profiles.Count == 0
                ? "עדיין אין חברי צוות רשומים. הזינו כינוי והשלימו רישום."
                : "הפרופיל הקיים נוצר בגרסה קודמת. יש לרשום אותו מחדש כדי למנוע זיהוי שגוי.";
            return;
        }

        var ranked = eligibleProfiles
            .Select(profile => new
            {
                Profile = profile,
                Score = ScoreProfile(profile, current)
            })
            .OrderByDescending(item => item.Score)
            .ToList();

        var best = ranked[0];
        var margin = ranked.Count > 1
            ? best.Score - ranked[1].Score
            : double.PositiveInfinity;

        if (best.Score < MatchThreshold)
        {
            ClearPendingMatch();
            CameraOverlay.Text = "המשתתף עדיין לא מזוהה";
            MatchOverlay.Text = "NO CONFIDENT MATCH";
            RecognitionStatus.Text = "לא נמצאה התאמה מספיק חזקה. אפשר לרשום משתתף חדש.";
            return;
        }

        if (ranked.Count > 1 && margin < AmbiguityMargin)
        {
            ClearPendingMatch();
            CameraOverlay.Text = "נמצאו שתי התאמות דומות";
            MatchOverlay.Text = "AMBIGUOUS IDENTITY";
            RecognitionStatus.Text = "ההתאמה אינה חד־משמעית. לא נבחר שחקן אוטומטית — נסו שוב בתאורה טובה יותר.";
            return;
        }

        if (DateTime.UtcNow - _lastRecognitionSampleUtc < TimeSpan.FromMilliseconds(320))
            return;

        _lastRecognitionSampleUtc = DateTime.UtcNow;
        if (string.Equals(_candidateNickname, best.Profile.Nickname, StringComparison.OrdinalIgnoreCase))
        {
            _matchHits++;
        }
        else
        {
            _candidateNickname = best.Profile.Nickname;
            _matchHits = 1;
            _pendingIdentityNickname = null;
            FinishButton.IsEnabled = false;
            NotMeButton.IsEnabled = false;
        }

        CameraOverlay.Text = _matchHits >= RecognitionHitCount
            ? "נמצאה התאמה אפשרית: " + best.Profile.Nickname
            : "בודק התאמה...";
        MatchOverlay.Text = string.Format(
            "POSSIBLE MATCH  /  {0}/{1}", _matchHits, RecognitionHitCount);

        if (_matchHits >= RecognitionHitCount)
        {
            _pendingIdentityNickname = best.Profile.Nickname;
            FinishButton.Content = "זה אני — המשך כ־" + best.Profile.Nickname;
            FinishButton.IsEnabled = true;
            NotMeButton.IsEnabled = true;
            RecognitionStatus.Text = "נמצאה התאמה אפשרית ל־" + best.Profile.Nickname +
                ". אשרו רק אם זה אכן האדם שנמצא מול המצלמה.";
            ScanStatus.Text = "המערכת לא מאשרת זהות לבד. יש ללחוץ על האישור רק לאחר בדיקה.";
        }
    }

    private static double ScoreProfile(FaceProfile profile, float[] current)
    {
        if (!profile.HasReliableSamples)
            return 0;

        var scores = profile.Samples!
            .Append(profile.Embedding)
            .Select(sample => CosineSimilarity(sample, current))
            .OrderByDescending(score => score)
            .Take(3)
            .ToArray();

        return scores.Length == 0 ? 0 : scores.Average();
    }

    private void CaptureEnrollmentSample(float[] vector)
    {
        if (DateTime.UtcNow - _lastSampleUtc < TimeSpan.FromMilliseconds(550))
            return;

        _lastSampleUtc = DateTime.UtcNow;
        _samples.Add(vector.ToArray());
        ScanProgress.Value = _samples.Count;
        CameraOverlay.Text = "רושם תבניות פנים...";
        MatchOverlay.Text = string.Format(
            "ENROLLMENT CAPTURE  /  {0} OF {1}", _samples.Count, EnrollmentSampleCount);
        ScanStatus.Text = string.Format(
            "נקלטו {0} מתוך {1} דגימות. הביטו קדימה ואז הזיזו מעט את הראש ימינה ושמאלה.",
            _samples.Count, EnrollmentSampleCount);

        if (_samples.Count < EnrollmentSampleCount)
            return;

        var nickname = NicknameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(nickname))
        {
            StopEnrollment();
            ScanStatus.Text = "יש להזין כינוי לפני הרישום.";
            return;
        }

        var sameName = _profiles.FirstOrDefault(profile =>
            string.Equals(profile.Nickname, nickname, StringComparison.OrdinalIgnoreCase));
        if (sameName is not null && sameName.HasReliableSamples)
        {
            StopEnrollment();
            ScanStatus.Text = "הכינוי הזה כבר רשום. בחרו כינוי אחר.";
            return;
        }

        // Warn about likely duplicate enrollments, but let the user distinguish close relatives.
        var possibleDuplicate = _profiles
            .Where(profile => profile.HasReliableSamples &&
                !string.Equals(profile.Nickname, nickname, StringComparison.OrdinalIgnoreCase))
            .Select(profile => new
            {
                Profile = profile,
                Score = ScoreEnrollmentAgainstProfile(profile, _samples)
            })
            .OrderByDescending(item => item.Score)
            .FirstOrDefault();

        if (possibleDuplicate is not null && possibleDuplicate.Score >= DuplicateWarningThreshold)
        {
            var answer = MessageBox.Show(
                "הסריקה דומה לפרופיל של " + possibleDuplicate.Profile.Nickname +
                ". אם זה אותו אדם, כדאי להשתמש בפרופיל הקיים. אם מדובר באדם אחר (למשל בן משפחה), אפשר להמשיך וליצור פרופיל נפרד. להמשיך?",
                "בדיקת כפילות",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes)
            {
                StopEnrollment();
                ScanStatus.Text = "הרישום בוטל. אפשר לאשר את הזהות הקיימת או לנסות שוב.";
                return;
            }
        }

        var profile = new FaceProfile(
            nickname,
            AverageAndNormalize(_samples),
            DateTime.UtcNow,
            _samples.Select(sample => sample.ToArray()).ToArray());

        _profiles.RemoveAll(item =>
            string.Equals(item.Nickname, nickname, StringComparison.OrdinalIgnoreCase));
        _profiles.Add(profile);
        _store.Save(_profiles);
        RefreshTeamList();
        StopEnrollment();

        _candidateNickname = nickname;
        _pendingIdentityNickname = nickname;
        _matchHits = RecognitionHitCount;
        FinishButton.Content = "זה אני — המשך כ־" + nickname;
        FinishButton.IsEnabled = true;
        NotMeButton.IsEnabled = true;
        RecognitionStatus.Text = "נוצר פרופיל חדש עבור " + nickname +
            ". אשרו שהכינוי שייך לאדם שמול המצלמה.";
        ScanStatus.Text = "הרישום הושלם. תבנית הפנים נשמרה במאגר המקומי המוצפן.";
        CameraOverlay.Text = "PROFILE CREATED";
        MatchOverlay.Text = "12 TEMPLATES  /  ENCRYPTED";
        ScanProgress.Value = EnrollmentSampleCount;
        _samples.Clear();
    }

    private static double ScoreEnrollmentAgainstProfile(
        FaceProfile profile, IReadOnlyList<float[]> samples)
    {
        if (!profile.HasReliableSamples)
            return 0;

        var profileTemplates = profile.Samples!.Append(profile.Embedding).ToArray();
        var bestPerSample = samples
            .Select(candidate => profileTemplates
                .Max(template => CosineSimilarity(template, candidate)))
            .OrderByDescending(score => score)
            .Take(4)
            .ToArray();

        return bestPerSample.Length == 0 ? 0 : bestPerSample.Average();
    }

    private void EnrollButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_cameraReady)
        {
            ScanStatus.Text = "לא ניתן לרשום משתתף ללא מצלמה פעילה.";
            return;
        }

        var nickname = NicknameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(nickname))
        {
            ScanStatus.Text = "הזינו כינוי לפני תחילת הסריקה.";
            NicknameBox.Focus();
            return;
        }

        if (_profiles.Any(profile =>
            profile.HasReliableSamples &&
            string.Equals(profile.Nickname, nickname, StringComparison.OrdinalIgnoreCase)))
        {
            ScanStatus.Text = "הכינוי כבר רשום בפרופיל פעיל. בחרו כינוי חדש.";
            return;
        }

        _samples.Clear();
        ScanProgress.Value = 0;
        _lastSampleUtc = DateTime.MinValue;
        _enrolling = true;
        EnrollButton.IsEnabled = false;
        FinishButton.IsEnabled = false;
        NotMeButton.IsEnabled = false;
        _pendingIdentityNickname = null;
        _candidateNickname = null;
        _matchHits = 0;
        ScanStatus.Text = "התחילה סריקה. רק המשתתף הנרשם צריך להופיע בפריים.";
        CameraOverlay.Text = "INITIALIZING FACE CAPTURE";
        MatchOverlay.Text = "12 SAMPLES  /  SCANNING";
    }

    private void StopEnrollment()
    {
        _enrolling = false;
        EnrollButton.IsEnabled = true;
    }

    private void ClearPendingMatch()
    {
        _candidateNickname = null;
        _pendingIdentityNickname = null;
        _matchHits = 0;
        FinishButton.IsEnabled = false;
        NotMeButton.IsEnabled = false;
        FinishButton.Content = "אישור זהות והמשך למשחק";
    }

    private static float[] AverageAndNormalize(IReadOnlyList<float[]> vectors)
    {
        var result = new float[128];
        foreach (var vector in vectors)
            for (var i = 0; i < result.Length; i++)
                result[i] += vector[i] / vectors.Count;

        var norm = Math.Sqrt(result.Sum(x => (double)x * x));
        if (norm > 0)
            for (var i = 0; i < result.Length; i++)
                result[i] = (float)(result[i] / norm);
        return result;
    }

    private static double CosineSimilarity(float[] left, float[] right)
    {
        if (left.Length != right.Length)
            return 0;

        double dot = 0, leftNorm = 0, rightNorm = 0;
        for (var i = 0; i < left.Length; i++)
        {
            dot += left[i] * right[i];
            leftNorm += left[i] * left[i];
            rightNorm += right[i] * right[i];
        }

        return dot / Math.Max(1e-12, Math.Sqrt(leftNorm * rightNorm));
    }

    private void RefreshTeamList()
    {
        TeamList.ItemsSource = null;
        TeamList.ItemsSource = _profiles.ToList();
    }

    private void FinishButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_pendingIdentityNickname))
        {
            ScanStatus.Text = "תחילה יש לזהות או לרשום משתתף.";
            return;
        }

        _completed = true;
        DialogResult = true;
        Close();
    }

    private void NotMeButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_pendingIdentityNickname))
            return;

        var rejected = _pendingIdentityNickname;
        _rejectedNickname = rejected;
        ClearPendingMatch();
        RecognitionStatus.Text = "ההתאמה ל־" + rejected +
            " נדחתה. הזינו כינוי חדש ולחצו על סריקה כדי לרשום אדם אחר.";
        ScanStatus.Text = "לא נבחר שחקן אוטומטית. אפשר כעת לרשום את המשתתף הנוכחי בנפרד.";
        NicknameBox.Clear();
        NicknameBox.Focus();
        CameraOverlay.Text = "NEW PARTICIPANT";
        MatchOverlay.Text = "MANUAL IDENTITY REQUIRED";
    }

    private void DeleteProfiles_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "למחוק לצמיתות את כל פרופילי הפנים השמורים במחשב הזה?",
            "מחיקת פרופילי צוות",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
            return;

        _profiles.Clear();
        _store.DeleteAll();
        _rejectedNickname = null;
        ClearPendingMatch();
        RefreshTeamList();
        RecognitionStatus.Text = "מאגר פרופילי הצוות נמחק.";
        ScanStatus.Text = "נדרש לרשום מחדש את חברי הצוות.";
        CameraOverlay.Text = "NO REGISTERED MEMBERS";
        MatchOverlay.Text = "ENROLLMENT REQUIRED";
        ScanProgress.Value = 0;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
            Close();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _cameraTimer.Stop();
        _cameraTimer.Tick -= CameraTimer_Tick;
        try { _camera?.Release(); } catch { }
        _camera?.Dispose();
        _frame?.Dispose();
        _detector?.Dispose();
        _recognizer?.Dispose();
    }
}
