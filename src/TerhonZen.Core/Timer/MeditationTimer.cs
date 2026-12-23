#nullable enable
using System;

namespace TerhonZen.Core.Timer;

public sealed class MeditationTimer
{
    public static readonly int[] PresetsMinutes = { 0, 5, 10, 15, 20, 30, 45, 60 };

    public int TotalMinutes { get; private set; }
    public int RemainingSeconds { get; private set; }
    public bool IsRunning => TotalMinutes > 0 && RemainingSeconds > 0;
    public double Progress => TotalMinutes <= 0 ? 0.0 : Math.Clamp((double)RemainingSeconds / (TotalMinutes * 60.0), 0.0, 1.0);

    public string FormattedRemaining =>
        $"{RemainingSeconds / 60:D2}:{RemainingSeconds % 60:D2}";

    public void SetMinutes(int minutes)
    {
        if (minutes <= 0)
        {
            TotalMinutes = 0;
            RemainingSeconds = 0;
            return;
        }
        TotalMinutes = minutes;
        RemainingSeconds = minutes * 60;
    }

    /// <summary>Advances one second. Returns true on the exact tick the timer completes.</summary>
    public bool TickOneSecond()
    {
        if (!IsRunning) return false;
        RemainingSeconds--;
        if (RemainingSeconds <= 0)
        {
            RemainingSeconds = 0;
            TotalMinutes = 0;
            return true;
        }
        return false;
    }

    public void Cancel()
    {
        TotalMinutes = 0;
        RemainingSeconds = 0;
    }
}
