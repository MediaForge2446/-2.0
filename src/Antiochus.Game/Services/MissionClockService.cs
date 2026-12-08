using System.Windows.Threading;

namespace Antiochus.Game.Services;

/// <summary>
/// One countdown shared by every mission window in the current game run.
/// It starts once and deliberately keeps ticking while puzzle dialogs change.
/// </summary>
public sealed class MissionClockService
{
    public static readonly TimeSpan InitialDuration = TimeSpan.FromHours(1);
    public static MissionClockService Instance { get; } = new();

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private TimeSpan _remaining = InitialDuration;
    private bool _started;
    private bool _expired;

    public event EventHandler? TimeChanged;
    public event EventHandler? TimeExpired;

    public TimeSpan Remaining => _remaining;
    public bool IsStarted => _started;
    public bool IsExpired => _expired;
    public bool IsRunning => _timer.IsEnabled;

    private MissionClockService()
    {
        _timer.Tick += (_, _) =>
        {
            if (!_started || _expired)
                return;

            _remaining = _remaining > TimeSpan.FromSeconds(1)
                ? _remaining - TimeSpan.FromSeconds(1)
                : TimeSpan.Zero;

            TimeChanged?.Invoke(this, EventArgs.Empty);
            if (_remaining <= TimeSpan.Zero)
                Expire();
        };
    }

    /// <summary>Starts the one-hour operation clock once. Later calls never reset it.</summary>
    public void StartIfNeeded()
    {
        if (_expired || _remaining <= TimeSpan.Zero)
            return;

        _started = true;
        if (!_timer.IsEnabled)
            _timer.Start();

        TimeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Subtracts a penalty from the shared remaining time.</summary>
    public void ApplyPenalty(TimeSpan penalty)
    {
        if (!_started || _expired || penalty <= TimeSpan.Zero)
            return;

        _remaining = penalty >= _remaining ? TimeSpan.Zero : _remaining - penalty;
        TimeChanged?.Invoke(this, EventArgs.Empty);

        if (_remaining <= TimeSpan.Zero)
            Expire();
    }

    /// <summary>Developer-only utility used by test shortcuts; not exposed in normal play.</summary>
    public void AddTimeForTesting(TimeSpan amount)
    {
        if (amount <= TimeSpan.Zero)
            return;

        _remaining += amount;
        if (_expired)
            _expired = false;

        if (_started && !_timer.IsEnabled)
            _timer.Start();

        TimeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Developer-only utility to restart a test run from exactly one hour.</summary>
    public void ResetForTesting()
    {
        _timer.Stop();
        _remaining = InitialDuration;
        _started = false;
        _expired = false;
        TimeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Expire()
    {
        if (_expired)
            return;

        _remaining = TimeSpan.Zero;
        _expired = true;
        _timer.Stop();
        TimeChanged?.Invoke(this, EventArgs.Empty);
        TimeExpired?.Invoke(this, EventArgs.Empty);
    }
}
