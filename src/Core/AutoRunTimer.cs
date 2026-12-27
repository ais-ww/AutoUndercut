namespace AutoUndercut.Core;

/// <summary>
/// Says when an automatic run is due. It counts only after a run over all retainers has finished,
/// so nothing ever starts that you did not start yourself first.
/// </summary>
public sealed class AutoRunTimer
{
    private long? since;

    /// <summary>A run over all retainers went through to the end: count from here.</summary>
    public void RunCompleted(long now) => since = now;

    /// <summary>Forgets the count. The next one starts after your next run.</summary>
    public void Cancel() => since = null;

    /// <param name="listOpen">The retainer list is on screen. Closing it cancels the count.</param>
    /// <param name="otherBusy">AutoRetainer is working: it moves between windows, so the count goes on.</param>
    /// <returns>True once, when a run should start.</returns>
    public bool Tick(UndercutSettings settings, bool running, bool listOpen, bool otherBusy, long now)
    {
        if (!settings.AutoRun || running || (!listOpen && !otherBusy))
        {
            since = null;
            return false;
        }

        if (since is not { } start || otherBusy || now - start < Interval(settings))
            return false;

        since = null;
        return true;
    }

    /// <summary>Null when nothing is being counted down.</summary>
    public long? RemainingMs(UndercutSettings settings, long now)
        => settings.AutoRun && since is { } start ? System.Math.Max(start + Interval(settings) - now, 0) : null;

    private static long Interval(UndercutSettings settings) => settings.AutoRunMinutes * 60_000L;
}
