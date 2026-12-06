using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Antiochus.Game.Services;
using OpenCvSharp;

namespace Antiochus.Game;

public partial class TeamSetupWindow : System.Windows.Window
{
    private readonly FaceProfileStore _store = new();
    private readonly List<FaceProfile> _profiles = [];
    private readonly List<float[]> _samples = [];
    private readonly DispatcherTimer _cameraTimer = new() { Interval = TimeSpan.FromMilliseconds(90) };

    private VideoCapture? _camera;
    private Mat? _frame;
    private FaceDetectorYN? _detector;
    private FaceRecognizerSF? _recognizer;
    private bool _enrolling;
    private bool _verifying;
    private bool _cameraReady;
    private bool _verified;
    private int _verificationHits;
    private FaceProfile? _verificationProfile;

    public TeamSetupWindow()
    {
        InitializeComponent();
        _profiles.AddRange(_store.Load());
        RefreshProfiles();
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
                throw new FileNotFoundException("קובצי מודל זיהוי הפנים חסרים בחבילת המשחק.");

            _detector = FaceDetectorYN.Create(
                detectorPath, "", new OpenCvSharp.Size(640, 480), 0.82f, 0.3f, 5000);
            _recognizer = FaceRecognizerSF.Create(recognizerPath, "");
            _frame = new Mat();

            _camera = new VideoCapture(0, VideoCaptureAPIs.DSHOW);
            if (!_camera.IsOpened())
            {
                _camera.Release();
                _camera.Dispose();
                _camera = new VideoCapture(0, VideoCaptureAPIs.MSMF);
            }

            if (!_camera.IsOpened())
                throw new InvalidOperationException("Windows לא הצליח לפתוח מצלמה. בדקו שהמצלמה מחוברת ושההרשאה מופעלת.");

            _camera.Set(VideoCaptureProperties.FrameWidth, 640);
            _camera.Set(VideoCaptureProperties.FrameHeight, 480);
            _cameraReady = true;
            CameraUnavailable.Visibility = Visibility.Collapsed;
            CameraOverlay.Text = "המצלמה פעילה — הביטו אל העדשה";
            ScanStatus.Text = "המצלמה פעילה. אפשר לרשום משתתף חדש או לאמת כינוי קיים.";
            _cameraTimer.Start();
        }
        catch (Exception ex)
        {
            CameraUnavailable.Visibility = Visibility.Visible;
            CameraOverlay.Text = "CAMERA OFFLINE";
            ScanStatus.Text = ex.Message;
            EnrollButton.IsEnabled = false;
            VerifyButton.IsEnabled = false;
        }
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

            if (_enrolling || _verifying)
            {
                if (faceCount != 1)
                {
                    CameraOverlay.Text = faceCount == 0
                        ? "לא זוהו פנים — התקרבו מעט למצלמה"
                        : "זוהו כמה אנשים — יש להישאר לבד מול המצלמה";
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
                        CheckVerificationSample(vector);
                }
            }
            else
            {
                CameraOverlay.Text = faceCount switch
                {
                    0 => "ממתין למשתתף מול המצלמה",
                    1 => "פנים זוהו — המצלמה מוכנה",
                    _ => "זוהו כמה אנשים בפריים"
                };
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
            StopScan();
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

    private void CaptureEnrollmentSample(float[] vector)
    {
        _samples.Add(vector);
        ScanProgress.Value = _samples.Count;
        ScanStatus.Text = $"נקלטו {_samples.Count} מתוך 5 דגימות. הזיזו מעט את הראש ושמרו על תאורה טובה.";
        CameraOverlay.Text = $"FACE ENROLLMENT  /  {_samples.Count} OF 5";

        if (_samples.Count < 5)
            return;

        var nickname = NicknameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(nickname))
        {
            StopScan();
            ScanStatus.Text = "יש להזין כינוי לפני שמירת פרופיל.";
            return;
        }

        var embedding = AverageAndNormalize(_samples);
        var existingIndex = _profiles.FindIndex(p =>
            string.Equals(p.Nickname, nickname, StringComparison.OrdinalIgnoreCase));

        var profile = new FaceProfile(nickname, embedding, DateTime.UtcNow);
        if (existingIndex >= 0)
            _profiles[existingIndex] = profile;
        else
            _profiles.Add(profile);

        _store.Save(_profiles);
        RefreshProfiles(profile);
        StopScan();
        _verified = true;
        PrivacyStatus.Text = "נשמר ייצוג פנים מוצפן. תמונות ווידאו לא נשמרו.";
        ScanStatus.Text = $"הכינוי ״{nickname}״ נרשם בהצלחה. אפשר להוסיף משתתף נוסף.";
        CameraOverlay.Text = "PROFILE ENROLLED  /  ENCRYPTED";
        _samples.Clear();
        ScanProgress.Value = 5;
    }

    private void CheckVerificationSample(float[] current)
    {
        if (_verificationProfile is null)
            return;

        var score = CosineSimilarity(_verificationProfile.Embedding, current);
        if (score >= 0.363)
            _verificationHits++;
        else
            _verificationHits = Math.Max(0, _verificationHits - 1);

        ScanProgress.Value = Math.Min(5, _verificationHits);
        ScanStatus.Text = $"בודק התאמה לכינוי ״{_verificationProfile.Nickname}״ — יציבות זיהוי {_verificationHits}/5.";
        CameraOverlay.Text = $"MATCH CONFIDENCE  /  {score:P0}";

        if (_verificationHits < 5)
            return;

        _verified = true;
        _verifying = false;
        _cameraTimer.Stop();
        ScanStatus.Text = $"האימות הצליח. ברוך/ה הבא/ה, {_verificationProfile.Nickname}.";
        CameraOverlay.Text = "IDENTITY VERIFIED";
        EnrollButton.IsEnabled = true;
        VerifyButton.IsEnabled = true;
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

    private void EnrollButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_cameraReady)
        {
            ScanStatus.Text = "לא ניתן להפעיל סריקה ללא מצלמה פעילה.";
            return;
        }
        if (string.IsNullOrWhiteSpace(NicknameBox.Text))
        {
            ScanStatus.Text = "קודם בחרו כינוי למשתתף.";
            NicknameBox.Focus();
            return;
        }
        if (!ConsentCheck.IsChecked.GetValueOrDefault())
        {
            ScanStatus.Text = "כדי לשמור תבנית פנים נדרשת הסכמה מפורשת. אפשר להמשיך גם בלי זיהוי פנים.";
            return;
        }

        _verified = false;
        _samples.Clear();
        ScanProgress.Value = 0;
        _enrolling = true;
        _verifying = false;
        _cameraTimer.Start();
        EnrollButton.IsEnabled = false;
        VerifyButton.IsEnabled = false;
        ScanStatus.Text = "מתחילים סריקה. ודאו שרק המשתתף נמצא מול המצלמה.";
    }

    private void VerifyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_cameraReady || ProfilePicker.SelectedItem is not FaceProfile profile)
        {
            ScanStatus.Text = "בחרו כינוי קיים וודאו שהמצלמה פעילה.";
            return;
        }

        _verificationProfile = profile;
        _verificationHits = 0;
        _verified = false;
        _enrolling = false;
        _verifying = true;
        ScanProgress.Value = 0;
        EnrollButton.IsEnabled = false;
        VerifyButton.IsEnabled = false;
        _cameraTimer.Start();
        ScanStatus.Text = $"מתחיל אימות פנים עבור ״{profile.Nickname}״.";
    }

    private void StopScan()
    {
        _enrolling = false;
        _verifying = false;
        EnrollButton.IsEnabled = true;
        VerifyButton.IsEnabled = true;
        _cameraTimer.Start();
    }

    private void RefreshProfiles(FaceProfile? selected = null)
    {
        ProfilePicker.ItemsSource = null;
        ProfilePicker.ItemsSource = _profiles.ToList();
        ProfilePicker.DisplayMemberPath = nameof(FaceProfile.Nickname);
        if (selected is not null)
            ProfilePicker.SelectedItem = _profiles.FirstOrDefault(p => p.Nickname == selected.Nickname);
        else if (_profiles.Count > 0)
            ProfilePicker.SelectedIndex = 0;
    }

    private void ProfilePicker_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ProfilePicker.SelectedItem is FaceProfile profile)
            NicknameBox.Text = profile.Nickname;
    }

    private void ContinueWithoutFace_Click(object sender, RoutedEventArgs e)
    {
        _verified = true;
        DialogResult = true;
        Close();
    }

    private void FinishButton_Click(object sender, RoutedEventArgs e)
    {
        if (_profiles.Count == 0 && !_verified)
        {
            ScanStatus.Text = "עדיין לא נרשם אף חבר צוות. אפשר להמשיך ללא זיהוי פנים.";
            return;
        }

        DialogResult = true;
        Close();
    }

    private void DeleteProfiles_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "למחוק לצמיתות את כל תבניות הפנים השמורות במחשב הזה?",
            "מחיקת פרופילי צוות",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
            return;

        _profiles.Clear();
        _store.DeleteAll();
        RefreshProfiles();
        _verified = false;
        PrivacyStatus.Text = "כל תבניות הפנים נמחקו מהמחשב.";
        ScanStatus.Text = "מאגר פרופילי הפנים ריק.";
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
