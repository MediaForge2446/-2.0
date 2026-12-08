using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Antiochus.Game.Services;
using OpenCvSharp;

namespace Antiochus.Game;

public partial class TeamSetupWindow : Wpf.Ui.Controls.FluentWindow
{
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
    private DateTime _lastMatchUiUtc = DateTime.MinValue;
    private string? _lastRecognizedNickname;
    private string? _candidateNickname;
    private int _matchHits;

    public TeamSetupWindow()
    {
        InitializeComponent();
        _profiles.AddRange(_store.Load());
        RefreshTeamList();
        _cameraTimer.Tick += CameraTimer_Tick;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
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
            ScanStatus.Text = "המצלמה פעילה. חבר צוות שכבר נרשם יזוהה אוטומטית.";
            _cameraTimer.Start();
            FinishButton.IsEnabled = false;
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
            new System.Windows.Media.Animation.DoubleAnimation(0, 478, TimeSpan.FromSeconds(2.8))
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
                _lastRecognizedNickname = null;
                _candidateNickname = null;
                _matchHits = 0;
                FinishButton.IsEnabled = false;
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
        if (_profiles.Count == 0)
        {
            CameraOverlay.Text = "פנים זוהו — מוכנים לרישום";
            MatchOverlay.Text = "NEW MEMBER  /  ENROLLMENT REQUIRED";
            return;
        }

        var best = _profiles
            .Select(profile => new
            {
                Profile = profile,
                Score = CosineSimilarity(profile.Embedding, current)
            })
            .OrderByDescending(item => item.Score)
            .First();

        if (best.Score >= 0.363)
        {
            if (_candidateNickname == best.Profile.Nickname)
                _matchHits++;
            else
            {
                _candidateNickname = best.Profile.Nickname;
                _matchHits = 1;
            }

            CameraOverlay.Text = _matchHits >= 5
                ? "זוהה חבר צוות: " + best.Profile.Nickname
                : "בודק התאמה...";
            MatchOverlay.Text = $"IDENTITY MATCH  /  {_matchHits}/5";
            if (_matchHits >= 5)
            {
                _lastRecognizedNickname = best.Profile.Nickname;
                RecognitionStatus.Text = "זוהה: " + best.Profile.Nickname;
                ScanStatus.Text = "הזיהוי הצליח. אפשר להמשיך.";
                FinishButton.IsEnabled = true;
            }
        }
        else
        {
            _candidateNickname = null;
            _matchHits = 0;
            _lastRecognizedNickname = null;
            FinishButton.IsEnabled = false;
            CameraOverlay.Text = "פנים זוהו — המשתתף עדיין לא רשום";
            MatchOverlay.Text = "NO MATCH  /  NEW MEMBER";
            RecognitionStatus.Text = "המשתתף אינו מופיע ברשימת הצוות. יש לרשום אותו כדי להמשיך.";
        }
    }

    private void CaptureEnrollmentSample(float[] vector)
    {
        if (DateTime.UtcNow - _lastSampleUtc < TimeSpan.FromMilliseconds(450))
            return;

        _lastSampleUtc = DateTime.UtcNow;
        _samples.Add(vector);
        ScanProgress.Value = _samples.Count;
        CameraOverlay.Text = "רושם תווי פנים...";
        MatchOverlay.Text = $"ENROLLMENT CAPTURE  /  {_samples.Count} OF 5";
        ScanStatus.Text = $"נקלטו {_samples.Count} מתוך 5 דגימות. הזיזו מעט את הראש בין הדגימות.";

        if (_samples.Count < 5)
            return;

        var nickname = NicknameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(nickname))
        {
            StopEnrollment();
            ScanStatus.Text = "יש להזין כינוי לפני הרישום.";
            return;
        }

        if (_profiles.Any(p => string.Equals(p.Nickname, nickname, StringComparison.OrdinalIgnoreCase)))
        {
            StopEnrollment();
            ScanStatus.Text = "הכינוי הזה כבר קיים. בחרו כינוי אחר.";
            return;
        }

        var profile = new FaceProfile(nickname, AverageAndNormalize(_samples), DateTime.UtcNow);
        _profiles.Add(profile);
        _store.Save(_profiles);
        RefreshTeamList();
        StopEnrollment();
        FinishButton.IsEnabled = true;
        RecognitionStatus.Text = $"נוסף לצוות: {nickname}";
        ScanStatus.Text = $"הרישום הושלם בהצלחה — {nickname}. אפשר לרשום משתתף נוסף.";
        CameraOverlay.Text = "PROFILE CREATED  /  ENCRYPTED";
        MatchOverlay.Text = "TEAM MEMBER REGISTERED";
        ScanProgress.Value = 5;
        _samples.Clear();
        _lastRecognizedNickname = nickname;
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

        if (_profiles.Any(p => string.Equals(p.Nickname, nickname, StringComparison.OrdinalIgnoreCase)))
        {
            ScanStatus.Text = "הכינוי כבר רשום. בחרו כינוי חדש.";
            return;
        }

        // The button itself is the affirmative, explicit consent action.
        _samples.Clear();
        ScanProgress.Value = 0;
        _lastSampleUtc = DateTime.MinValue;
        _enrolling = true;
        EnrollButton.IsEnabled = false;
        FinishButton.IsEnabled = false;
        ScanStatus.Text = "התחילה סריקה. ודאו שרק המשתתף נמצא מול המצלמה.";
        CameraOverlay.Text = "INITIALIZING FACE CAPTURE";
        MatchOverlay.Text = "CONSENT CONFIRMED  /  SCANNING";
    }

    private void StopEnrollment()
    {
        _enrolling = false;
        EnrollButton.IsEnabled = true;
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
        FinishButton.IsEnabled = _lastRecognizedNickname is not null;
    }

    private void FinishButton_Click(object sender, RoutedEventArgs e)
    {
        if (_profiles.Count == 0)
        {
            ScanStatus.Text = "אין עדיין חברי צוות רשומים. יש להשלים רישום פנים.";
            return;
        }

        if (_lastRecognizedNickname is null)
        {
            ScanStatus.Text = "כדי להמשיך, יש להשלים זיהוי פנים של חבר צוות רשום.";
            return;
        }

        _completed = true;
        DialogResult = true;
        Close();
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
        RefreshTeamList();
        _lastRecognizedNickname = null;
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
