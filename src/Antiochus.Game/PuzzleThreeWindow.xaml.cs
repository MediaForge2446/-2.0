using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class PuzzleThreeWindow : Window
{
    private const int MazeWidth = 31;
    private const int MazeHeight = 19;
    private const int TileSize = 26;
    private const int TrapPenaltySeconds = 12;

    private readonly FaceProfileStore _store = new();
    private readonly SoundService _sound = new();
    private readonly List<FaceProfile> _players;
    private readonly HashSet<string> _verified = new(StringComparer.OrdinalIgnoreCase);
    private readonly MissionClockService _missionClock = MissionClockService.Instance;

    private bool[,] _walls = new bool[MazeWidth, MazeHeight];
    private readonly List<Cell> _relayCells = [];
    private readonly HashSet<Cell> _collectedRelays = [];
    private readonly Dictionary<Cell, FrameworkElement> _relayMarkers = [];
    private readonly Dictionary<Cell, FrameworkElement> _hazardMarkers = [];
    private readonly HashSet<Cell> _hazards = [];
    private readonly Cell _startCell = new(1, 1);
    private Cell _playerCell = new(1, 1);
    private Cell _checkpoint = new(1, 1);
    private Cell _exitCell;
    private Ellipse? _playerMarker;
    private Border? _exitMarker;

    private int _moves;
    private bool _missionStarted;
    private bool _solved;
    private bool _backupMode;
    private bool _teamComplete;
    private bool _allowClose;
    private DateTime _lastMoveUtc = DateTime.MinValue;

    private readonly record struct Cell(int X, int Y);

    public bool WasSolved => _solved;

    public PuzzleThreeWindow()
    {
        InitializeComponent();
        _players = _store.Load().Where(player => player.HasFaceTemplates).ToList();
        PlayerBox.ItemsSource = _players;
        if (_players.Count > 0)
            PlayerBox.SelectedIndex = 0;

        _missionClock.TimeChanged += MissionClock_TimeChanged;
        _missionClock.TimeExpired += MissionClock_TimeExpired;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_players.Count == 0)
        {
            MessageBox.Show(this,
                "לא נמצאו פרופילי פנים תקינים. חזרו להכרת הצוות ורשמו את המשתתפים.",
                "ANTIOCHUS 2.0", MessageBoxButton.OK, MessageBoxImage.Warning);
            _allowClose = true;
            DialogResult = false;
            Close();
            return;
        }

        TeamStatus.Text = $"0 מתוך {_players.Count} אומתו";
        FaceAuthButton.IsEnabled = true;
        PlayerPinBox.IsEnabled = false;
        BackupButton.IsEnabled = false;
        ContinueAfterTeamButton.IsEnabled = false;
        BuildMaze();
        UpdateRemainingTime();
        UpdateRelayDisplay();
        MissionStateText.Text = "AUTHENTICATION REQUIRED";
        MazeStatusText.Text = "אמתו את כל חברי הצוות כדי להיכנס למבוך.";
        if (_missionClock.IsExpired || _missionClock.Remaining <= TimeSpan.Zero) ShowTimeout();
    }

    private void PlayerBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_teamComplete || PlayerBox.SelectedItem is not FaceProfile selected)
            return;

        _backupMode = false;
        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = false;
        BackupButton.IsEnabled = false;
        BackupButton.Content = "קוד גיבוי — נעול עד כשל בזיהוי פנים";
        FaceAuthButton.IsEnabled = !_verified.Contains(selected.Nickname);
        TeamStatus.Text = _verified.Contains(selected.Nickname)
            ? $"{selected.Nickname} כבר אומת."
            : "בחרו משתתף והתחילו באימות פנים.";
    }

    private void FaceAuthButton_Click(object sender, RoutedEventArgs e)
    {
        if (_missionClock.Remaining <= TimeSpan.Zero ||
            PlayerBox.SelectedItem is not FaceProfile selected ||
            _verified.Contains(selected.Nickname))
            return;

        var authWindow = new TeamSetupWindow(authenticationOnly: true) { Owner = this };
        var result = authWindow.ShowDialog();

        if (result == true &&
            string.Equals(authWindow.AuthenticatedNickname, selected.Nickname, StringComparison.OrdinalIgnoreCase))
        {
            _backupMode = false;
            PlayerPinBox.Clear();
            PlayerPinBox.IsEnabled = false;
            BackupButton.IsEnabled = false;
            MarkPlayerVerified(selected, authWindow.AuthenticatedViaRecoveryCode ? "קוד גיבוי" : "זיהוי פנים");
            return;
        }

        _backupMode = true;
        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = true;
        BackupButton.IsEnabled = true;
        BackupButton.Content = "אימות באמצעות קוד גיבוי";
        TeamStatus.Text = result == true
            ? $"זוהו פנים של {authWindow.AuthenticatedNickname}, אך נבחר {selected.Nickname}. קוד הגיבוי נפתח."
            : "זיהוי הפנים נכשל או אינו חד־משמעי. כעת אפשר להשתמש בקוד הגיבוי.";
        _ = _sound.PlayAsync("glitch", 0.38);
    }

    private void BackupButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_backupMode || PlayerBox.SelectedItem is not FaceProfile selected)
            return;

        if (!FaceProfilePin.Verify(PlayerPinBox.Password, selected))
        {
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(30));
            TeamStatus.Text = "קוד גיבוי שגוי — נגרעו 30 שניות. בדקו את הקוד ונסו שוב.";
            PlayerPinBox.Clear();
            PlayerPinBox.Focus();
            return;
        }

        _backupMode = false;
        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = false;
        BackupButton.IsEnabled = false;
        BackupButton.Content = "קוד גיבוי — נעול עד כשל בזיהוי פנים";
        MarkPlayerVerified(selected, "קוד גיבוי");
    }

    private void MarkPlayerVerified(FaceProfile player, string method)
    {
        if (!_verified.Add(player.Nickname))
            return;

        PlayerPinBox.Clear();
        PlayerPinBox.IsEnabled = false;
        BackupButton.IsEnabled = false;
        FaceAuthButton.IsEnabled = false;
        TeamStatus.Text = $"{_verified.Count} מתוך {_players.Count} אומתו — {player.Nickname} ({method})";

        if (_verified.Count == _players.Count)
        {
            _teamComplete = true;
            PlayerBox.IsEnabled = false;
            FaceAuthButton.IsEnabled = false;
            ContinueAfterTeamButton.IsEnabled = true;
            TeamStatus.Text = "כל חברי הצוות אומתו. המבוך מוכן.";
            _ = _sound.PlayAsync("success", 0.68);
        }
        else
        {
            var nextIndex = _players.FindIndex(candidate => !_verified.Contains(candidate.Nickname));
            if (nextIndex >= 0)
                PlayerBox.SelectedIndex = nextIndex;
            _ = _sound.PlayAsync("confirm", 0.55);
        }
    }

    private void ContinueAfterTeamButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_teamComplete)
            return;

        TeamGateOverlay.Visibility = Visibility.Collapsed;
        BriefingOverlay.Visibility = Visibility.Visible;
        MissionStateText.Text = "TEAM VERIFIED / READY";
        _ = _sound.PlayAsync("riser", 0.42);
    }

    private void BeginMazeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_teamComplete || _missionStarted)
            return;
        if (_missionClock.IsExpired || _missionClock.Remaining <= TimeSpan.Zero) { ShowTimeout(); return; }

        _missionClock.StartIfNeeded();
        BriefingOverlay.Visibility = Visibility.Collapsed;
        _missionStarted = true;
        MissionStateText.Text = "MAZE ACTIVE / 03 RELAYS REQUIRED";
        MazeStatusText.Text = "התחלתם. מצאו את שלושת ממסרי האנרגיה.";
        MazeCanvas.Focus();
        _ = _sound.PlayAsync("turbine", 0.48);
        _ = _sound.PlayAsync("riser", 0.3);
    }

    private void BuildMaze()
    {
        _walls = new bool[MazeWidth, MazeHeight];
        _relayCells.Clear();
        _collectedRelays.Clear();
        _relayMarkers.Clear();
        _hazardMarkers.Clear();
        _hazards.Clear();
        _moves = 0;
        _playerCell = _startCell;
        _checkpoint = _startCell;
        _lastMoveUtc = DateTime.MinValue;

        for (var x = 0; x < MazeWidth; x++)
        for (var y = 0; y < MazeHeight; y++)
            _walls[x, y] = true;

        var random = new Random(20261208);
        var stack = new Stack<Cell>();
        _walls[_startCell.X, _startCell.Y] = false;
        stack.Push(_startCell);

        var directions = new[] { (Dx: 0, Dy: -1), (Dx: 1, Dy: 0), (Dx: 0, Dy: 1), (Dx: -1, Dy: 0) };

        while (stack.Count > 0)
        {
            var current = stack.Peek();
            var choices = new List<(Cell Next, int Dx, int Dy)>();

            foreach (var direction in directions)
            {
                var next = new Cell(current.X + direction.Dx * 2, current.Y + direction.Dy * 2);
                if (next.X <= 0 || next.X >= MazeWidth - 1 ||
                    next.Y <= 0 || next.Y >= MazeHeight - 1)
                    continue;

                if (_walls[next.X, next.Y])
                    choices.Add((next, direction.Dx, direction.Dy));
            }

            if (choices.Count == 0)
            {
                stack.Pop();
                continue;
            }

            var choice = choices[random.Next(choices.Count)];
            _walls[current.X + choice.Dx, current.Y + choice.Dy] = false;
            _walls[choice.Next.X, choice.Next.Y] = false;
            stack.Push(choice.Next);
        }

        // The original depth-first maze is a tree (one route only). Open
        // deliberate cross-passages before placing objectives so each sector
        // offers choices instead of forcing the team through one corridor.
        OpenAlternatePassages(random);

        var reachable = GetDistancesFrom(_startCell);
        _exitCell = reachable
            .Where(pair => pair.Key.X % 2 == 1 && pair.Key.Y % 2 == 1 && pair.Key != _startCell)
            .OrderByDescending(pair => pair.Value)
            .First().Key;

        // Put all three relays on a verified safe backbone from start to exit.
        // The shortest path is always clear of hazards; the red traps are only
        // placed in optional side branches and can never block the objective route.
        var safeRoute = FindShortestPath(_startCell, _exitCell);
        if (safeRoute.Count < 16)
            throw new InvalidOperationException("Generated maze route is too short for three relay checkpoints.");

        var relayIndices = new[]
        {
            safeRoute.Count / 4,
            safeRoute.Count / 2,
            (safeRoute.Count * 3) / 4
        };

        foreach (var index in relayIndices.Distinct())
            _relayCells.Add(safeRoute[index]);

        if (_relayCells.Count != 3)
            throw new InvalidOperationException("Generated maze could not place three distinct relays.");

        var safeRouteCells = safeRoute.ToHashSet();
        var cellsAdjacentToSafeRoute = new HashSet<Cell>();
        var directionsForSafety = new[] { (Dx: 0, Dy: -1), (Dx: 1, Dy: 0), (Dx: 0, Dy: 1), (Dx: -1, Dy: 0) };
        foreach (var routeCell in safeRoute)
        foreach (var direction in directionsForSafety)
            cellsAdjacentToSafeRoute.Add(new Cell(routeCell.X + direction.Dx, routeCell.Y + direction.Dy));

        var hazardCandidates = reachable.Keys
            .Where(cell => !safeRouteCells.Contains(cell))
            .Where(cell => !cellsAdjacentToSafeRoute.Contains(cell))
            .Where(cell => cell != _startCell && cell != _exitCell && !_relayCells.Contains(cell))
            .OrderBy(cell => (cell.X * 17 + cell.Y * 31) % 101)
            .Take(4);

        foreach (var hazard in hazardCandidates)
            _hazards.Add(hazard);

        DrawMaze();
        UpdateRelayDisplay();
        UpdateExitVisual();
        CheckpointText.Text = "LAST SIGNAL  /  START";
        MovesText.Text = "MOVES  /  000";
    }

    private void OpenAlternatePassages(Random random)
    {
        var candidates = new List<Cell>();
        for (var x = 1; x < MazeWidth - 1; x++)
        for (var y = 1; y < MazeHeight - 1; y++)
        {
            if (!_walls[x, y])
                continue;

            var joinsHorizontalCorridors = !_walls[x - 1, y] && !_walls[x + 1, y];
            var joinsVerticalCorridors = !_walls[x, y - 1] && !_walls[x, y + 1];
            if (joinsHorizontalCorridors || joinsVerticalCorridors)
                candidates.Add(new Cell(x, y));
        }

        // Shuffle deterministically so every launch produces the same map.
        for (var i = candidates.Count - 1; i > 0; i--)
        {
            var swapIndex = random.Next(i + 1);
            (candidates[i], candidates[swapIndex]) = (candidates[swapIndex], candidates[i]);
        }

        var opened = Math.Min(20, candidates.Count);
        for (var i = 0; i < opened; i++)
        {
            var passage = candidates[i];
            _walls[passage.X, passage.Y] = false;
        }

        if (opened < 12)
            throw new InvalidOperationException("Maze generation did not create enough alternate passages.");
    }

    private List<Cell> FindShortestPath(Cell start, Cell target)
    {
        var previous = new Dictionary<Cell, Cell> { [start] = start };
        var queue = new Queue<Cell>();
        queue.Enqueue(start);
        var directions = new[] { (Dx: 0, Dy: -1), (Dx: 1, Dy: 0), (Dx: 0, Dy: 1), (Dx: -1, Dy: 0) };

        while (queue.Count > 0 && !previous.ContainsKey(target))
        {
            var current = queue.Dequeue();
            foreach (var direction in directions)
            {
                var next = new Cell(current.X + direction.Dx, current.Y + direction.Dy);
                if (next.X < 0 || next.X >= MazeWidth || next.Y < 0 || next.Y >= MazeHeight)
                    continue;
                if (_walls[next.X, next.Y] || previous.ContainsKey(next))
                    continue;

                previous[next] = current;
                queue.Enqueue(next);
            }
        }

        if (!previous.ContainsKey(target))
            throw new InvalidOperationException("Generated maze contains an unreachable exit.");

        var path = new List<Cell>();
        var cursor = target;
        while (cursor != start)
        {
            path.Add(cursor);
            cursor = previous[cursor];
        }
        path.Add(start);
        path.Reverse();
        return path;
    }

    private Dictionary<Cell, int> GetDistancesFrom(Cell origin)
    {
        var distances = new Dictionary<Cell, int> { [origin] = 0 };
        var queue = new Queue<Cell>();
        queue.Enqueue(origin);
        var directions = new[] { (Dx: 0, Dy: -1), (Dx: 1, Dy: 0), (Dx: 0, Dy: 1), (Dx: -1, Dy: 0) };

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var direction in directions)
            {
                var next = new Cell(current.X + direction.Dx, current.Y + direction.Dy);
                if (next.X < 0 || next.X >= MazeWidth || next.Y < 0 || next.Y >= MazeHeight)
                    continue;
                if (_walls[next.X, next.Y] || distances.ContainsKey(next))
                    continue;

                distances[next] = distances[current] + 1;
                queue.Enqueue(next);
            }
        }

        return distances;
    }

    private void DrawMaze()
    {
        MazeCanvas.Children.Clear();
        _relayMarkers.Clear();
        _hazardMarkers.Clear();

        for (var y = 0; y < MazeHeight; y++)
        for (var x = 0; x < MazeWidth; x++)
        {
            var isWall = _walls[x, y];
            var tile = new Rectangle
            {
                Width = TileSize,
                Height = TileSize,
                Fill = isWall
                    ? new SolidColorBrush((x + y) % 2 == 0 ? Color.FromRgb(24, 49, 72) : Color.FromRgb(19, 41, 62))
                    : new SolidColorBrush((x + y) % 2 == 0 ? Color.FromRgb(8, 23, 39) : Color.FromRgb(10, 28, 46)),
                Stroke = new SolidColorBrush(isWall ? Color.FromRgb(42, 74, 101) : Color.FromRgb(17, 39, 59)),
                StrokeThickness = 0.45
            };
            Canvas.SetLeft(tile, x * TileSize);
            Canvas.SetTop(tile, y * TileSize);
            MazeCanvas.Children.Add(tile);
        }

        foreach (var hazard in _hazards)
        {
            var marker = CreateMarker("×", "#702A3C", "#FF7B91", 24);
            _hazardMarkers[hazard] = marker;
            AddMarker(marker, hazard);
        }

        var relayLabels = new[] { "A", "B", "C" };
        var relayFills = new[] { "#1B5964", "#5A492B", "#453568" };
        var relayBorders = new[] { "#72E6D2", "#E8C47D", "#B8A1FF" };

        for (var i = 0; i < _relayCells.Count; i++)
        {
            var marker = CreateMarker(relayLabels[i], relayFills[i], relayBorders[i], 24);
            _relayMarkers[_relayCells[i]] = marker;
            AddMarker(marker, _relayCells[i]);
        }

        _exitMarker = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#632B35")),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F08B8B")),
            BorderThickness = new Thickness(2),
            Child = new TextBlock
            {
                Text = "E",
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        AddMarker(_exitMarker, _exitCell);

        _playerMarker = new Ellipse
        {
            Width = 19,
            Height = 19,
            Fill = new SolidColorBrush(Color.FromRgb(115, 219, 255)),
            Stroke = Brushes.White,
            StrokeThickness = 1.2,
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(71, 205, 255),
                BlurRadius = 19,
                ShadowDepth = 0,
                Opacity = 0.95
            }
        };
        Canvas.SetZIndex(_playerMarker, 20);
        MazeCanvas.Children.Add(_playerMarker);
        PlacePlayerMarker();
    }

    private static Border CreateMarker(string label, string fill, string border, double size)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fill)),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(border)),
            BorderThickness = new Thickness(1.7),
            Effect = new DropShadowEffect
            {
                Color = (Color)ColorConverter.ConvertFromString(border),
                BlurRadius = 13,
                ShadowDepth = 0,
                Opacity = 0.85
            },
            Child = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private void AddMarker(FrameworkElement marker, Cell cell)
    {
        Canvas.SetLeft(marker, cell.X * TileSize + (TileSize - marker.Width) / 2);
        Canvas.SetTop(marker, cell.Y * TileSize + (TileSize - marker.Height) / 2);
        Canvas.SetZIndex(marker, 10);
        MazeCanvas.Children.Add(marker);
    }

    private void PlacePlayerMarker()
    {
        if (_playerMarker is null)
            return;

        Canvas.SetLeft(_playerMarker, _playerCell.X * TileSize + (TileSize - _playerMarker.Width) / 2);
        Canvas.SetTop(_playerMarker, _playerCell.Y * TileSize + (TileSize - _playerMarker.Height) / 2);
    }

    private void UpdateRelayDisplay()
    {
        RelayCounterText.Text = $"{_collectedRelays.Count} / 3";
        RelayProgress.Value = _collectedRelays.Count;
        RelayOneStatus.Text = _collectedRelays.Contains(_relayCells.ElementAtOrDefault(0))
            ? "פעיל ✓" : "ממתין לאיסוף";
        RelayTwoStatus.Text = _collectedRelays.Contains(_relayCells.ElementAtOrDefault(1))
            ? "פעיל ✓" : "ממתין לאיסוף";
        RelayThreeStatus.Text = _collectedRelays.Contains(_relayCells.ElementAtOrDefault(2))
            ? "פעיל ✓" : "ממתין לאיסוף";
        UpdateExitVisual();
    }

    private void UpdateExitVisual()
    {
        if (_exitMarker is null)
            return;

        var open = _collectedRelays.Count == 3;
        _exitMarker.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(open ? "#1A6652" : "#632B35"));
        _exitMarker.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(open ? "#86F2D4" : "#F08B8B"));
    }

    private void MovePlayer(int dx, int dy)
    {
        if (!_missionStarted || _solved || TimeoutOverlay.Visibility == Visibility.Visible || _missionClock.Remaining <= TimeSpan.Zero)
            return;

        var now = DateTime.UtcNow;
        if ((now - _lastMoveUtc).TotalMilliseconds < 180)
            return;
        _lastMoveUtc = now;

        var next = new Cell(_playerCell.X + dx, _playerCell.Y + dy);
        if (next.X < 0 || next.X >= MazeWidth || next.Y < 0 || next.Y >= MazeHeight ||
            _walls[next.X, next.Y])
        {
            MazeStatusText.Text = "אין מעבר בכיוון הזה. חפשו נתיב פתוח במבוך.";
            _ = _sound.PlayAsync("confirm", 0.18);
            return;
        }

        _playerCell = next;
        _moves++;
        MovesText.Text = $"MOVES  /  {_moves:000}";
        PlacePlayerMarker();

        if (_hazards.Remove(next))
        {
            if (_hazardMarkers.TryGetValue(next, out var hazardMarker))
                MazeCanvas.Children.Remove(hazardMarker);

            // A trap is a one-time time penalty, never a forced rollback.
            // Keep the player exactly where they stepped so the team never
            // has to replay an already-cleared corridor.
            _missionClock.ApplyPenalty(TimeSpan.FromSeconds(TrapPenaltySeconds));
            MazeStatusText.Text = "מלכודת נוטרלה. 12 שניות נגרעו — אתם נשארים במקום ויכולים להמשיך.";
            _ = _sound.PlayAsync("glitch", 0.5);
            Flash(true);
        }

        if (_relayCells.Contains(next) && _collectedRelays.Add(next))
        {
            _checkpoint = next;
            CheckpointText.Text = $"LAST SIGNAL  /  RELAY {_collectedRelays.Count}";
            if (_relayMarkers.TryGetValue(next, out var relayMarker))
                MazeCanvas.Children.Remove(relayMarker);

            UpdateRelayDisplay();
            MazeStatusText.Text = $"ממסר {_collectedRelays.Count} מתוך 3 הופעל! ההתקדמות נשמרה.";
            _ = _sound.PlayAsync("reveal", 0.48);
            _ = _sound.PlayAsync("success", 0.54);
            Flash(false);

            if (_collectedRelays.Count == 3)
                MazeStatusText.Text = "כל הממסרים פעילים. שער היציאה נדלק — מצאו אותו!";
        }

        if (next == _exitCell)
        {
            if (_collectedRelays.Count == 3)
                CompletePuzzle();
            else
                MazeStatusText.Text = $"השער נעול. חסרים עוד {3 - _collectedRelays.Count} ממסרים.";
        }
    }

    private void MissionClock_TimeChanged(object? sender, EventArgs e) => UpdateRemainingTime();

    private void MissionClock_TimeExpired(object? sender, EventArgs e)
    {
        if (!_solved)
            ShowTimeout();
    }

    private void UpdateRemainingTime()
    {
        var totalSeconds = Math.Max(0, (int)Math.Ceiling(_missionClock.Remaining.TotalSeconds));
        CountdownText.Text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
        CountdownText.Foreground = totalSeconds <= 300
            ? Brushes.Salmon
            : new SolidColorBrush(Color.FromRgb(244, 210, 142));
        TimeProgress.Value = totalSeconds;
        TimeHintText.Text = totalSeconds <= 300
            ? "חמש הדקות האחרונות של המבצע! אספו את כל הממסרים והגיעו לשער."
            : "מלכודת אדומה גורעת 12 שניות מהשעון הכללי של המבצע.";
    }

    private void ShowTimeout()
    {
        TimeoutOverlay.Visibility = Visibility.Visible;
        MissionStateText.Text = "TIME EXPIRED / FIREWALL LOCKDOWN";
        MazeStatusText.Text = "הזמן הכולל אזל. המבצע ננעל — קראו למפעיל.";
        _ = _sound.PlayAsync("impact", 0.6);
    }

    private void ReturnButton_Click(object sender, RoutedEventArgs e)
    {
        _allowClose = true;
        DialogResult = false;
        Close();
    }

    private void CompletePuzzle()
    {
        if (_solved)
            return;
        if (_missionClock.Remaining <= TimeSpan.Zero)
        {
            ShowTimeout();
            return;
        }

        _solved = true;
        MissionStateText.Text = "CORE RESTORED / MAZE-SEAL-03 ACQUIRED";
        MazeStatusText.Text = "כל הממסרים חוברו ושער היציאה נפתח.";
        _ = _sound.PlayAsync("reveal", 0.7);
        _ = _sound.PlayAsync("success", 0.86);
        Flash(false);
        SolvedOverlay.Visibility = Visibility.Visible;
        SolvedOverlay.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(650))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase
                {
                    EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
                }
            });
    }

    private void ExitMissionButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || _solved || _missionClock.Remaining <= TimeSpan.Zero)
            return;

        var answer = MessageBox.Show(this,
            "היציאה תחזיר למסך הראשי. השעון ימשיך לרדת, והמסלול במבוך יאופס כשתפתחו אותו שוב. לצאת?",
            "יציאה מ-NEURAL MAZE", MessageBoxButton.YesNo, MessageBoxImage.Warning);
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

    private void Flash(bool error)
    {
        ScreenFlash.Background = new SolidColorBrush(error
            ? Color.FromArgb(150, 255, 55, 75)
            : Color.FromArgb(170, 111, 255, 218));
        ScreenFlash.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0.68, 0, TimeSpan.FromMilliseconds(480))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase
                {
                    EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
                }
            });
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

        if (App.IsTestMode)
        {
            if (e.Key == Key.F1)
            {
                MessageBox.Show(this,
                    "קיצורי בדיקה של NEURAL MAZE:\nF6 — דילוג על אימות הצוות\nF7 — איסוף הממסר הבא\nF8 — סימון החידה כפתורה\nF10 — פתיחת חידה 3 מתוך המסך הראשי",
                    "ANTIOCHUS 2.0 — TEST MODE", MessageBoxButton.OK, MessageBoxImage.Information);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.F6)
            {
                foreach (var player in _players)
                    _verified.Add(player.Nickname);
                _teamComplete = true;
                TeamStatus.Text = "מצב בדיקות: אימות הצוות דולג.";
                TeamGateOverlay.Visibility = Visibility.Collapsed;
                BriefingOverlay.Visibility = Visibility.Visible;
                MissionStateText.Text = "TEST MODE / READY";
                e.Handled = true;
                return;
            }

            if (e.Key == Key.F7)
            {
                if (!_missionStarted)
                {
                    if (!_teamComplete)
                    {
                        foreach (var player in _players)
                            _verified.Add(player.Nickname);
                        _teamComplete = true;
                        TeamGateOverlay.Visibility = Visibility.Collapsed;
                    }
                    BriefingOverlay.Visibility = Visibility.Collapsed;
                    _missionStarted = true;
                    _missionClock.StartIfNeeded();
                }

                var nextRelay = _relayCells.FirstOrDefault(cell => !_collectedRelays.Contains(cell));
                if (nextRelay != default)
                {
                    _playerCell = nextRelay;
                    PlacePlayerMarker();
                    _ = _collectedRelays.Add(nextRelay);
                    _checkpoint = nextRelay;
                    if (_relayMarkers.TryGetValue(nextRelay, out var marker))
                        MazeCanvas.Children.Remove(marker);
                    UpdateRelayDisplay();
                    MazeStatusText.Text = "מצב בדיקות: הממסר הבא הופעל.";
                }
                else
                {
                    _playerCell = _exitCell;
                    PlacePlayerMarker();
                    CompletePuzzle();
                }
                e.Handled = true;
                return;
            }

            if (e.Key == Key.F8)
            {
                CompletePuzzle();
                e.Handled = true;
                return;
            }
        }

        if (!_missionStarted || _solved ||
            e.OriginalSource is TextBox or PasswordBox or ComboBox)
            return;

        var direction = e.Key switch
        {
            Key.Up or Key.W => (Dx: 0, Dy: -1),
            Key.Right or Key.D => (Dx: 1, Dy: 0),
            Key.Down or Key.S => (Dx: 0, Dy: 1),
            Key.Left or Key.A => (Dx: -1, Dy: 0),
            _ => (Dx: 0, Dy: 0)
        };

        if (direction.Dx != 0 || direction.Dy != 0)
        {
            MovePlayer(direction.Dx, direction.Dy);
            e.Handled = true;
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _missionClock.TimeChanged -= MissionClock_TimeChanged;
        _missionClock.TimeExpired -= MissionClock_TimeExpired;
        _sound.StopAll();
        _sound.Dispose();
    }
}