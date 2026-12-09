using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Antiochus.Game.Services;
using OpenCvSharp;

namespace Antiochus.Game;

public partial class TeamSetupWindow : System.Windows.Window
{
    private const int EnrollmentSampleCount = 12;
    private readonly bool _authenticationOnly;
    private readonly List<string> _newRecoveryCodes = [];
    private const int RecognitionHitCount = 7;
    private const double MatchThreshold = 0.48;
    private const double MinimumScoreMargin = 0.10;
    private const double AmbiguousProfileThreshold = 0.45;
    private const double SupportThreshold = 0.43;
    private const int MinimumSupportingSamples = 7;

    private readonly FaceProfileStore _store = new();
    private readonly MissionClockService _missionClock = MissionClockService.Instance;
    private readonly List<FaceProfile> _profiles = [];
    private readonly List<float[]> _samples = [];
    private readonly DispatcherTimer _cameraTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };

    private VideoCapture? _camera;
    private Mat? _frame;
    private FaceDetectorYN? _detector;
    private FaceRecognizerSF? _recognizer;
    private bool _cameraReady;
    private bool _enrolling;
    private DateTime _lastSampleUtc = DateTime.MinValue;
    private DateTime _lastRecognitionSampleUtc = DateTime.MinValue;
    private string? _candidateNickname;
    private string? _pendingIdentityNickname;
    private int _matchHits;
    private bool _pinFallbackUnlocked;
    private DateTime _faceFailureSinceUtc = DateTime.MinValue;
    private int _cameraFrameInFlight;
    private int _cameraResourcesDisposed;
    private bool _isClosing;
    private Task<CameraFrameResult>? _cameraFrameTask;
    private int _closeContinuationScheduled;

    private sealed record CameraFrameResult(int FaceCount, float[]? Feature, byte[]? ImageBytes, string? Error);

    public bool AuthenticatedViaRecoveryCode { get; private set; }

    public string? AuthenticatedNickname { get; private set; }

    public TeamSetupWindow(bool authenticationOnly = false)
    {
        _authenticationOnly = authenticationOnly;
        InitializeComponent();
        _profiles.AddRange(_store.Load());
        RefreshTeamList();
        ScanProgress.Maximum = EnrollmentSampleCount;
        _cameraTimer.Tick += CameraTimer_Tick;
        _missionClock.TimeChanged += MissionClock_TimeChanged;
        _missionClock.TimeExpired += MissionClock_TimeExpired;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        FinishButton.IsEnabled = false;
        NotMeButton.IsEnabled = false;
        UpdateMissionClockBadge();
        VerifySelectedButton.IsEnabled = false;
        VerificationPinBox.IsEnabled = false;
        if (_authenticationOnly)
        {
            Title = "ANTIOCHUS 2.0 — אימות פנים";
            NicknameBox.Visibility = Visibility.Collapsed;
            EnrollButton.Visibility = Visibility.Collapsed;
            RecognitionStatus.Text = "אימות פנים הוא ברירת המחדל. קוד הגיבוי נעול וייפתח רק אחרי כשל או חוסר ודאות בזיהוי.";
            FooterInstruction.Text = "אמתו את כל חברי הצוות לפי הסדר. קוד גיבוי ייפתח רק אחרי כשל בזיהוי.";
        }
        foreach (var oldProfile in _profiles.Where(p => p.HasFaceTemplates && !p.HasPin).ToList())
        {
            var code = FaceProfilePin.CreateRecoveryCode();
            var hash = FaceProfilePin.Create(code);
            var idx = _profiles.FindIndex(p => p.Nickname == oldProfile.Nickname);
            _profiles[idx] = oldProfile with { PinSalt = hash.Salt, PinHash = hash.Hash };
            _newRecoveryCodes.Add($"{oldProfile.Nickname}: {code}");
        }
        if (_newRecoveryCodes.Count > 0) _store.Save(_profiles);

        if (!_authenticationOnly)
        {
            RecognitionStatus.Text = "רישום פנים הוא שלב ההצטרפות. קוד גיבוי ייווצר אוטומטית וישמש רק אם הזיהוי נכשל.";
            FooterInstruction.Text = "רשמו כל משתתף בנפרד. לחצו „רישום פנים” שוב כדי להוסיף חברים נוספים, וסיימו רק כשכולם רשומים.";
        }

        if (_newRecoveryCodes.Count > 0)
        {
            MessageBox.Show(this, "נוצרו קודי גיבוי לפרופילים קיימים. שמרו אותם:\n\n" + string.Join("\n", _newRecoveryCodes), "קודי גיבוי", MessageBoxButton.OK, MessageBoxImage.Information);
            _newRecoveryCodes.Clear();
        }
        try
        {
            var modelFolder = Path.Combine(AppContext.BaseDirectory, "Assets", "Models");
            var detectorPath = Path.Combine(modelFolder, "face_detection_yunet_2023mar.onnx");
            var recognizerPath = Path.Combine(modelFolder, "face_recognition_sface_2021dec.onnx");
            if (!File.Exists(detectorPath) || !File.Exists(recognizerPath))
                throw new FileNotFoundException("מודלי זיהוי הפנים חסרים בחבילת המשחק.");

            // Load both networks before opening the physical camera. This keeps
            // model/runtime failures separate from camera-driver failures.
            _detector = FaceDetectorYN.Create(
                detectorPath, "", new OpenCvSharp.Size(640, 480), 0.82f, 0.3f, 5000);
            _recognizer = FaceRecognizerSF.Create(recognizerPath, "");
            _frame = new Mat();

            // Prefer Media Foundation for newer Windows 11 integrated cameras.
            // DirectShow remains a compatibility fallback for older drivers.
            _camera = TryOpenCamera(VideoCaptureAPIs.MSMF)
                ?? TryOpenCamera(VideoCaptureAPIs.DSHOW);

            if (_camera is null)
                throw new InvalidOperationException(
                    "Windows לא הצליח לפתוח את Sunplus RGB Camera דרך DirectShow או Media Foundation. בדקו שהמצלמה אינה תפוסה באפליקציה אחרת.");

            _cameraReady = true;
            CameraUnavailable.Visibility = Visibility.Collapsed;
            StartCameraScanAnimation();
            CameraState.Text = "CAMERA ONLINE";
            CameraOverlay.Text = "הביטו אל המצלמה";
            MatchOverlay.Text = "WAITING FOR ONE FACE";
            ScanStatus.Text = "המצלמה פעילה. התאמה לא חד־משמעית תעבור לאימות אישי בקוד.";
            _cameraTimer.Start();
            CrashDiagnostics.WriteMessage("Face camera initialization", "YuNet, SFace and camera initialized successfully.");
        }
        catch (Exception ex)
        {
            CrashDiagnostics.Write("Face camera/model initialization", ex);
            _cameraReady = false;
            _cameraTimer.Stop();
            DisposeCameraResources();
            CameraUnavailable.Visibility = Visibility.Visible;
            CameraState.Text = "CAMERA OFFLINE";
            CameraOverlay.Text = "אין חיבור למצלמה";
            ScanStatus.Text = $"מנוע הפנים לא אותחל. לוג: {CrashDiagnostics.LogFilePath}";
            RecognitionStatus.Text = "זיהוי הפנים אינו זמין כרגע. קוד הגיבוי האישי נפתח; המשחק עצמו נשאר פעיל.";
            EnrollButton.IsEnabled = false;
            UnlockPinFallback("המצלמה או מנוע הפנים לא זמינים. קוד הגיבוי נפתח.");
        }
    }

    private static VideoCapture? TryOpenCamera(VideoCaptureAPIs api)
    {
        VideoCapture? capture = null;
        try
        {
            capture = new VideoCapture(0, api);
            if (capture.IsOpened())
            {
                capture.Set(VideoCaptureProperties.FrameWidth, 640);
                capture.Set(VideoCaptureProperties.FrameHeight, 480);
                CrashDiagnostics.WriteMessage("Camera backend", $"{api} opened successfully.");
                return capture;
            }

            CrashDiagnostics.WriteMessage("Camera backend", $"{api} did not open device index 0.");
        }
        catch (Exception ex)
        {
            CrashDiagnostics.Write("Camera backend initialization: " + api, ex);
        }

        try { capture?.Release(); } catch { }
        try { capture?.Dispose(); } catch { }
        return null;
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
        if (!_cameraReady || _isClosing || _camera is null || _frame is null ||
            _detector is null || _recognizer is null)
            return;

        if (Interlocked.CompareExchange(ref _cameraFrameInFlight, 1, 0) != 0)
            return;

        var camera = _camera;
        var frame = _frame;
        var detector = _detector;
        var recognizer = _recognizer;

        _cameraFrameTask = Task.Run(() => CaptureAndAnalyze(camera, frame, detector, recognizer));
        _ = _cameraFrameTask.ContinueWith(task =>
        {
            if (_isClosing || Dispatcher.HasShutdownStarted)
            {
                Interlocked.Exchange(ref _cameraFrameInFlight, 0);
                return;
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                Interlocked.Exchange(ref _cameraFrameInFlight, 0);
                if (_isClosing || !IsLoaded)
                    return;

                if (task.IsCanceled)
                {
                    ApplyCameraError("עיבוד תמונת המצלמה בוטל באופן לא צפוי.");
                    return;
                }

                if (task.IsFaulted)
                {
                    var error = task.Exception?.GetBaseException() ??
                        new InvalidOperationException("Camera frame processing failed.");
                    CrashDiagnostics.Write("Camera frame background task", error);
                    ApplyCameraError(error.Message);
                    return;
                }

                try
                {
                    ApplyCameraFrame(task.Result);
                }
                catch (Exception ex)
                {
                    CrashDiagnostics.Write("Camera frame UI processing", ex);
                    ApplyCameraError("אירעה שגיאה בעדכון תצוגת המצלמה. קוד הגיבוי נפתח.");
                }
            }));
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private static CameraFrameResult CaptureAndAnalyze(
        VideoCapture camera,
        Mat frame,
        FaceDetectorYN detector,
        FaceRecognizerSF recognizer)
    {
        try
        {
            if (!camera.Read(frame) || frame.Empty())
                return new CameraFrameResult(-1, null, null, "לא התקבלה תמונה מהמצלמה.");

            using var faces = new Mat();
            detector.Detect(frame, faces);
            var faceCount = faces.Rows;
            float[]? featureVector = null;

            if (faceCount == 1)
            {
                using var faceRow = faces.Row(0);
                using var aligned = new Mat();
                using var feature = new Mat();
                recognizer.AlignCrop(frame, faceRow, aligned);
                recognizer.Feature(aligned, feature);
                featureVector = ReadFeature(feature);
            }

            Cv2.ImEncode(".jpg", frame, out var bytes);
            return new CameraFrameResult(faceCount, featureVector, bytes, null);
        }
        catch (Exception ex)
        {
            return new CameraFrameResult(-1, null, null, ex.Message);
        }
    }

    private void ApplyCameraFrame(CameraFrameResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            ApplyCameraError(result.Error);
            return;
        }

        if (result.FaceCount < 0)
        {
            ApplyCameraError("לא התקבלה תמונה תקינה מהמצלמה.");
            return;
        }

        // Once a stable face candidate is offered, keep it until the user
        // explicitly confirms or rejects it; a brief frame loss must not
        // silently revoke the confirmation button.
        if (_pendingIdentityNickname is not null && FinishButton.IsEnabled && !_enrolling)
        {
            UpdateCameraPreview(result.ImageBytes);
            return;
        }

        if (result.FaceCount != 1)
        {
            CameraOverlay.Text = result.FaceCount == 0
                ? "לא זוהו פנים — התמקמו מול המצלמה"
                : "זוהו כמה אנשים — יש להישאר לבד בפריים";
            MatchOverlay.Text = "FACE COUNT  /  " + result.FaceCount;
            if (_enrolling)
            {
                ScanStatus.Text = "לרישום יש להישאר לבד מול המצלמה.";
            }
            else if (_faceFailureSinceUtc == DateTime.MinValue)
            {
                _faceFailureSinceUtc = DateTime.UtcNow;
            }
            else if ((DateTime.UtcNow - _faceFailureSinceUtc).TotalSeconds >= 2.0)
            {
                UnlockPinFallback(result.FaceCount == 0
                    ? "לא זוהו פנים במשך שתי שניות. קוד הגיבוי נפתח."
                    : "זוהו כמה אנשים בפריים. קוד הגיבוי נפתח כדי לא לבחור זהות שגויה.");
            }

            ClearPendingMatch();
        }
        else
        {
            _faceFailureSinceUtc = DateTime.MinValue;
            if (result.Feature is not null)
            {
                if (_enrolling)
                    CaptureEnrollmentSample(result.Feature);
                else
                    RecognizeKnownMember(result.Feature);
            }
        }

        UpdateCameraPreview(result.ImageBytes);
    }

    private void UpdateCameraPreview(byte[]? imageBytes)
    {
        if (imageBytes is not { Length: > 0 })
            return;

        using var stream = new MemoryStream(imageBytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        CameraPreview.Source = bitmap;
    }

    private void ApplyCameraError(string message)
    {
        _cameraReady = false;
        _cameraTimer.Stop();
        StopEnrollment();
        ClearPendingMatch();
        CrashDiagnostics.WriteMessage("Face camera fallback", message);
        UnlockPinFallback("אירעה שגיאה בעיבוד זיהוי הפנים. קוד הגיבוי נפתח.");
        CameraState.Text = "CAMERA OFFLINE";
        CameraOverlay.Text = "MANUAL IDENTITY CHECK";
        ScanStatus.Text = $"המצלמה נכשלה. קוד הגיבוי נפתח. לוג: {CrashDiagnostics.LogFilePath}";
        CameraUnavailable.Visibility = Visibility.Visible;
        DisposeCameraResources();
    }

    private void DisposeCameraResources()
    {
        if (Interlocked.Exchange(ref _cameraResourcesDisposed, 1) != 0)
            return;

        try { _camera?.Release(); }
        catch (Exception ex) { CrashDiagnostics.Write("Camera release", ex); }
        try { _camera?.Dispose(); }
        catch (Exception ex) { CrashDiagnostics.Write("Camera dispose", ex); }
        _camera = null;

        try { _frame?.Dispose(); }
        catch (Exception ex) { CrashDiagnostics.Write("Camera frame dispose", ex); }
        _frame = null;

        try { _detector?.Dispose(); }
        catch (Exception ex) { CrashDiagnostics.Write("YuNet detector dispose", ex); }
        _detector = null;

        try { _recognizer?.Dispose(); }
        catch (Exception ex) { CrashDiagnostics.Write("SFace recognizer dispose", ex); }
        _recognizer = null;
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
        var eligibleProfiles = _profiles.Where(profile => profile.IsReady).ToList();

        if (eligibleProfiles.Count == 0)
        {
            ClearPendingMatch();
            CameraOverlay.Text = _profiles.Count == 0
                ? "פנים זוהו — נדרש רישום"
                : "נדרש להשלים רישום או קוד אישי";
            MatchOverlay.Text = "ENROLLMENT / PIN REQUIRED";
            RecognitionStatus.Text = _profiles.Count == 0
                ? "עדיין אין חברי צוות רשומים. הזינו כינוי וקוד אישי והשלימו רישום."
                : "פרופילים קיימים דורשים עדכון. כל משתתף צריך להגדיר קוד אישי בן 6 ספרות.";
            return;
        }

        var ranked = eligibleProfiles
            .Select(profile => new
            {
                Profile = profile,
                Score = ScoreProfile(profile, current),
                Support = CountSupportingSamples(profile, current)
            })
            .OrderByDescending(item => item.Score)
            .ToList();

        var best = ranked[0];
        var runnerUp = ranked.Count > 1 ? ranked[1] : null;
        var margin = runnerUp is null ? double.PositiveInfinity : best.Score - runnerUp.Score;
        var pairIsConfusable = runnerUp is not null &&
            ProfilesAreTooSimilar(best.Profile, runnerUp.Profile);

        var scoreSummary = runnerUp is null
            ? $"SFace {best.Score:F3}"
            : $"SFace {best.Score:F3} / {runnerUp.Score:F3} / Δ {margin:F3}";

        MatchOverlay.Text = scoreSummary.ToUpperInvariant();

        if (best.Score < MatchThreshold || best.Support < MinimumSupportingSamples)
        {
            ClearPendingMatch();
            CameraOverlay.Text = "לא נמצאה התאמה בטוחה";
            RecognitionStatus.Text =
                $"ההתאמה חלשה או לא עקבית ({scoreSummary}; {best.Support}/12 דגימות תומכות). קוד הגיבוי נפתח."; 
            UnlockPinFallback("לא נמצאה התאמת פנים בטוחה. קוד הגיבוי נפתח.");
            return;
        }

        if (runnerUp is not null && (margin < MinimumScoreMargin || pairIsConfusable))
        {
            ClearPendingMatch();
            CameraOverlay.Text = "נדרשת הבחנה באמצעות קוד";
            RecognitionStatus.Text = pairIsConfusable
                ? $"הפרופילים של {best.Profile.Nickname} ושל {runnerUp.Profile.Nickname} דומים מדי לזיהוי פנים בטוח ({scoreSummary}). בחרו את המשתתף ברשימה והזינו את הקוד האישי שלו."
                : $"שתי ההתאמות קרובות מדי ({scoreSummary}). לא אבחר שחקן אוטומטית. בחרו את השם ברשימה והזינו את הקוד האישי.";
            ScanStatus.Text = "זיהוי הפנים לא משמש להכרעה בין המשתתפים במקרה של ספק.";
            UnlockPinFallback("הפרופילים דומים מדי או שההתאמה אינה חד־משמעית. קוד הגיבוי נפתח.");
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
            AuthenticatedViaRecoveryCode = false;
            FinishButton.IsEnabled = false;
            NotMeButton.IsEnabled = false;
        }

        CameraOverlay.Text = _matchHits >= RecognitionHitCount
            ? "נמצאה התאמה אפשרית: " + best.Profile.Nickname
            : "בודק התאמה...";
        MatchOverlay.Text = $"{_matchHits}/{RecognitionHitCount}  /  {scoreSummary.ToUpperInvariant()}";

        if (_matchHits >= RecognitionHitCount)
        {
            _pendingIdentityNickname = best.Profile.Nickname;
            AuthenticatedViaRecoveryCode = false;
            FinishButton.Content = "זה אני — המשך כ־" + best.Profile.Nickname;
            FinishButton.IsEnabled = true;
            NotMeButton.IsEnabled = true;
            RecognitionStatus.Text =
                $"התאמה אפשרית ל־{best.Profile.Nickname} ({scoreSummary}). אשרו רק אם זה אכן האדם שמול המצלמה.";
            ScanStatus.Text = "המערכת מציעה זהות בלבד. במקרה של ספק, בחרו שם ואמתו באמצעות קוד אישי.";
        }
    }

    private static double ScoreProfile(FaceProfile profile, float[] current)
    {
        if (!profile.HasFaceTemplates)
            return 0;

        var scores = profile.Samples!
            .Select(sample => CosineSimilarity(sample, current))
            .OrderBy(score => score)
            .ToArray();

        // Median across all enrollment samples: unlike the previous top-3 score,
        // a few accidental high similarities cannot dominate the identity score.
        return (scores[5] + scores[6]) / 2.0;
    }

    private static int CountSupportingSamples(FaceProfile profile, float[] current) =>
        profile.Samples!.Count(sample =>
            CosineSimilarity(sample, current) >= SupportThreshold);

    private static bool ProfilesAreTooSimilar(FaceProfile first, FaceProfile second)
    {
        if (!first.HasFaceTemplates || !second.HasFaceTemplates)
            return false;

        var firstToSecond = first.Samples!
            .Select(firstSample => second.Samples!
                .Max(secondSample => CosineSimilarity(firstSample, secondSample)))
            .Average();

        var secondToFirst = second.Samples!
            .Select(secondSample => first.Samples!
                .Max(firstSample => CosineSimilarity(secondSample, firstSample)))
            .Average();

        return Math.Max(firstToSecond, secondToFirst) >= AmbiguousProfileThreshold;
    }

    private void CaptureEnrollmentSample(float[] vector)
    {
        if (DateTime.UtcNow - _lastSampleUtc < TimeSpan.FromMilliseconds(550))
            return;

        _lastSampleUtc = DateTime.UtcNow;
        _samples.Add(vector.ToArray());
        ScanProgress.Value = _samples.Count;
        CameraOverlay.Text = "רושם תבניות פנים...";
        MatchOverlay.Text = $"ENROLLMENT CAPTURE  /  {_samples.Count} OF {EnrollmentSampleCount}";
        ScanStatus.Text = $"נקלטו {_samples.Count} מתוך {EnrollmentSampleCount} דגימות. הביטו קדימה ואז הזיזו מעט את הראש ימינה ושמאלה.";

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

        if (sameName is not null && sameName.IsReady)
        {
            StopEnrollment();
            ScanStatus.Text = "הכינוי הזה כבר רשום. בחרו כינוי אחר.";
            return;
        }

        var candidate = new FaceProfile(
            nickname,
            AverageAndNormalize(_samples),
            DateTime.UtcNow,
            _samples.Select(sample => sample.ToArray()).ToArray());

        var possibleDuplicate = _profiles
            .Where(profile => profile.HasFaceTemplates &&
                !string.Equals(profile.Nickname, nickname, StringComparison.OrdinalIgnoreCase))
            .Select(profile => new
            {
                Profile = profile,
                Score = EnrollmentOverlap(profile, candidate)
            })
            .OrderByDescending(item => item.Score)
            .FirstOrDefault();

        if (possibleDuplicate is not null && possibleDuplicate.Score >= AmbiguousProfileThreshold)
        {
            var answer = MessageBox.Show(
                $"תבניות הפנים דומות מאוד לפרופיל של {possibleDuplicate.Profile.Nickname} (ציון הפרדה {possibleDuplicate.Score:F3}). אפשר להמשיך, אבל המערכת תדרוש קוד אישי כדי להבדיל ביניכם ולא תכריע לפי הפנים בלבד. להמשיך?",
                "נמצאו פרופילים דומים",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
            {
                StopEnrollment();
                ScanStatus.Text = "הרישום בוטל. אפשר לשנות תאורה ולנסות שוב.";
                return;
            }
        }

        var recoveryCode = FaceProfilePin.CreateRecoveryCode();
        var credentials = FaceProfilePin.Create(recoveryCode);
        var profile = candidate with
        {
            PinSalt = credentials.Salt,
            PinHash = credentials.Hash
        };

        _profiles.RemoveAll(item =>
            string.Equals(item.Nickname, nickname, StringComparison.OrdinalIgnoreCase));
        _profiles.Add(profile);
        _store.Save(_profiles);
        RefreshTeamList();
        StopEnrollment();

        _candidateNickname = nickname;
        _pendingIdentityNickname = nickname;
        _matchHits = RecognitionHitCount;
        FinishButton.Content = "סיום רישום הצוות והמשך";
        FinishButton.IsEnabled = true;
        NotMeButton.IsEnabled = false;
        RecognitionStatus.Text = $"נוצר פרופיל עבור {nickname}. זיהוי הפנים הוא אמצעי האימות הראשי.";
        ScanStatus.Text = "הפרופיל נשמר. לחצו „רישום פנים” כדי להוסיף משתתף נוסף, או „סיום רישום הצוות” כשתסיימו. קוד הגיבוי נוצר אוטומטית.";
        MessageBox.Show(this, $"הרישום של {nickname} הושלם.\n\nקוד הגיבוי: {recoveryCode}\n\nשמרו אותו. משתמשים בו רק אם זיהוי הפנים נכשל.", "קוד גיבוי", MessageBoxButton.OK, MessageBoxImage.Information);
        CameraOverlay.Text = "PROFILE CREATED";
        MatchOverlay.Text = "12 FACE TEMPLATES  /  FACE-FIRST";
        ScanProgress.Value = EnrollmentSampleCount;
        _samples.Clear();
    }

    private static double EnrollmentOverlap(FaceProfile existing, FaceProfile candidate)
    {
        var fromExisting = existing.Samples!
            .Select(sample => candidate.Samples!.Max(other => CosineSimilarity(sample, other)))
            .Average();

        var fromCandidate = candidate.Samples!
            .Select(sample => existing.Samples!.Max(other => CosineSimilarity(sample, other)))
            .Average();

        return Math.Max(fromExisting, fromCandidate);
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
            profile.IsReady &&
            string.Equals(profile.Nickname, nickname, StringComparison.OrdinalIgnoreCase)))
        {
            ScanStatus.Text = "הכינוי כבר רשום בפרופיל פעיל. בחרו כינוי אחר.";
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

    private void MissionClock_TimeChanged(object? sender, EventArgs e) => UpdateMissionClockBadge();

    private void MissionClock_TimeExpired(object? sender, EventArgs e)
    {
        UpdateMissionClockBadge();
        FinishButton.IsEnabled = false;
        VerifySelectedButton.IsEnabled = false;
        VerificationPinBox.IsEnabled = false;
        RecognitionStatus.Text = "00:00 — הזמן להצלת המחשב אזל. האימות ננעל.";
        ScanStatus.Text = "קראו למפעיל המשחק.";
    }

    private void UpdateMissionClockBadge()
    {
        if (MissionClockBadge is null || MissionClockText is null)
            return;

        if (!_missionClock.IsStarted)
        {
            MissionClockBadge.Visibility = Visibility.Collapsed;
            return;
        }

        MissionClockBadge.Visibility = Visibility.Visible;
        var seconds = Math.Max(0, (int)Math.Ceiling(_missionClock.Remaining.TotalSeconds));
        MissionClockText.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        MissionClockText.Foreground = seconds <= 300
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 105, 117))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(242, 209, 142));
    }

    private void UnlockPinFallback(string message)
    {
        if (_pinFallbackUnlocked)
            return;

        _pinFallbackUnlocked = true;
        VerificationPinBox.IsEnabled = true;
        VerifySelectedButton.IsEnabled = true;
        ScanStatus.Text = message;
        VerificationPinBox.Focus();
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
        if (_missionClock.IsExpired || _missionClock.Remaining <= TimeSpan.Zero)
        {
            RecognitionStatus.Text = "הזמן אזל. האימות הסתיים והמבצע ננעל.";
            return;
        }

        if (string.IsNullOrWhiteSpace(_pendingIdentityNickname))
        {
            ScanStatus.Text = "תחילה יש לזהות משתתף או לאמת קוד אישי.";
            return;
        }

        AuthenticatedNickname = _pendingIdentityNickname;
        DialogResult = true;
        Close();
    }

    private void NotMeButton_Click(object sender, RoutedEventArgs e)
    {
        _cameraTimer.Stop();
        ClearPendingMatch();
        AuthenticatedViaRecoveryCode = false;
        TeamList.SelectedItem = null;
        VerificationPinBox.Clear();
        RecognitionStatus.Text = "זיהוי הפנים לא הצליח או אינו חד־משמעי. בחרו את המשתתף והשתמשו בקוד הגיבוי שלו.";
        UnlockPinFallback("קוד הגיבוי נפתח כי זיהוי הפנים נכשל או לא היה חד־משמעי.");
        CameraOverlay.Text = "MANUAL IDENTITY CHECK";
        MatchOverlay.Text = "SELECT PROFILE  /  ENTER PIN";
        VerificationPinBox.Focus();
    }

    private void VerifySelectedButton_Click(object sender, RoutedEventArgs e)
    {
        if (_missionClock.IsExpired)
        {
            RecognitionStatus.Text = "הזמן אזל. קוד הגיבוי אינו יכול לפתוח את המבצע.";
            return;
        }

        if (!_pinFallbackUnlocked)
        {
            RecognitionStatus.Text = "קוד הגיבוי נעול. תחילה יש לנסות זיהוי פנים.";
            return;
        }

        if (TeamList.SelectedItem is not FaceProfile selected)
        {
            RecognitionStatus.Text = "בחרו תחילה משתתף מרשימת חברי הצוות.";
            return;
        }

        var pin = VerificationPinBox.Password;
        if (!FaceProfilePin.Verify(pin, selected))
        {
            if (MissionClockService.Instance.IsStarted)
                MissionClockService.Instance.ApplyPenalty(TimeSpan.FromSeconds(30));
            VerificationPinBox.Clear();
            RecognitionStatus.Text = "הקוד האישי אינו נכון — נגרעו 30 שניות מזמן המבצע. נסו שוב.";
            VerificationPinBox.Focus();
            return;
        }

        _pendingIdentityNickname = selected.Nickname;
        _candidateNickname = selected.Nickname;
        _cameraTimer.Stop();
        AuthenticatedViaRecoveryCode = true;
        FinishButton.Content = "הקוד אומת — המשך כ־" + selected.Nickname;
        FinishButton.IsEnabled = true;
        NotMeButton.IsEnabled = false;
        VerificationPinBox.Clear();
        AuthenticatedNickname = selected.Nickname;
        AuthenticatedViaRecoveryCode = true;
        RecognitionStatus.Text = $"אימות הגיבוי הצליח עבור {selected.Nickname}.";
        ScanStatus.Text = "הזהות אומתה באמצעות קוד הגיבוי כי זיהוי הפנים לא הצליח.";
        CameraOverlay.Text = "PIN VERIFIED";
        MatchOverlay.Text = "MANUAL IDENTITY  /  VERIFIED";
    }

    private void DeleteProfiles_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "למחוק לצמיתות את כל פרופילי הפנים והקודים האישיים השמורים במחשב הזה?",
            "מחיקת פרופילי צוות",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
            return;

        _profiles.Clear();
        _store.DeleteAll();
        ClearPendingMatch();
        RefreshTeamList();
        VerificationPinBox.Clear();
        RecognitionStatus.Text = "מאגר פרופילי הצוות נמחק.";
        ScanStatus.Text = "נדרש לרשום מחדש את חברי הצוות ולהגדיר לכל אחד קוד אישי.";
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
        _isClosing = true;
        _cameraTimer.Stop();
        _cameraTimer.Tick -= CameraTimer_Tick;
        _missionClock.TimeChanged -= MissionClock_TimeChanged;
        _missionClock.TimeExpired -= MissionClock_TimeExpired;

        if (_cameraFrameTask is { IsCompleted: false } activeTask)
        {
            // Do not return from ShowDialog until the native camera worker has
            // released its Mat/VideoCapture handles. The next player's auth
            // window must never overlap the previous camera session.
            e.Cancel = true;
            if (Interlocked.CompareExchange(ref _closeContinuationScheduled, 1, 0) == 0)
            {
                _ = activeTask.ContinueWith(
                    _ =>
                    {
                        if (!Dispatcher.HasShutdownStarted)
                            Dispatcher.BeginInvoke(new Action(Close));
                        else
                            DisposeCameraResources();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
            return;
        }

        DisposeCameraResources();
    }
}
