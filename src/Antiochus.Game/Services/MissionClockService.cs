using System.Diagnostics;
using System.Windows.Threading;

namespace Antiochus.Game.Services;

/// <summary>
/// One monotonic countdown shared by every mission window in the current game run.
/// The remaining time is derived from Stopwatch, so UI stalls do not pause the clock.
/// </summary>
public sealed class MissionClockService
{
    public static readonly TimeSpan InitialDuration = TimeSpan.FromHours(1);
    public static MissionClockService Instance { get; } = new();

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private TimeSpan _remaining = InitialDuration;
    private long _anchorTimestamp;
    private bool _started;
    private bool _expired;

    public event EventHandler? TimeChanged;
    public event EventHandler? TimeExpired;

    public TimeSpan Remaining
    {
        get
        {
            if (!_started || _expired)
                return _remaining;

            var elapsed = Stopwatch.GetElapsedTime(_anchorTimestamp);
            var result = _remaining - elapsed;
            return result > TimeSpan.Zero ? result : TimeSpan.Zero;
        }
    }

    public bool IsStarted => _started;
    public bool IsExpired => _expired;
    public bool IsRunning => _timer.IsEnabled;

    private MissionClockService()
    {
        _timer.Tick += (_, _) =>
        {
            if (!_started || _expired)
                return;

            if (Remaining <= TimeSpan.Zero)
            {
                Expire();
                return;
            }

            TimeChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Starts the one-hour operation clock once. Later calls never reset it.</summary>
    public void StartIfNeeded()
    {
        if (_expired || Remaining <= TimeSpan.Zero)
            return;

        if (!_started)
        {
            _started = true;
            _anchorTimestamp = Stopwatch.GetTimestamp();
        }

        if (!_timer.IsEnabled)
            _timer.Start();

        TimeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Subtracts a penalty from the shared remaining time.</summary>
    public void ApplyPenalty(TimeSpan penalty)
    {
        if (!_started || _expired || penalty <= TimeSpan.Zero)
            return;

        var current = Remaining;
        _remaining = penalty >= current ? TimeSpan.Zero : current - penalty;
        _anchorTimestamp = Stopwatch.GetTimestamp();
        TimeChanged?.Invoke(this, EventArgs.Empty);

        if (_remaining <= TimeSpan.Zero)
            Expire();
    }

    /// <summary>Developer-only utility used by test shortcuts; not exposed in normal play.</summary>
    public void AddTimeForTesting(TimeSpan amount)
    {
        if (amount <= TimeSpan.Zero)
            return;

        var current = _expired ? TimeSpan.Zero : Remaining;
        _remaining = current + amount;
        _anchorTimestamp = Stopwatch.GetTimestamp();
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
        _anchorTimestamp = Stopwatch.GetTimestamp();
        _started = false;
        _expired = false;
        TimeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Expire()
    {
        if (_expired)
            return;

        _remaining = TimeSpan.Zero;
        _anchorTimestamp = Stopwatch.GetTimestamp();
        _expired = true;
        _timer.Stop();
        TimeChanged?.Invoke(this, EventArgs.Empty);
        TimeExpired?.Invoke(this, EventArgs.Empty);
    }
}
