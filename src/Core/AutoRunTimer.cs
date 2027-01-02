namespace AutoUndercut.Core;

public sealed class AutoRunTimer
{
    private long? since;

    public void RunCompleted(long now) => since = now;

    public void Cancel() => since = null;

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

    public long? RemainingMs(UndercutSettings settings, long now)
        => settings.AutoRun && since is { } start ? System.Math.Max(start + Interval(settings) - now, 0) : null;

    private static long Interval(UndercutSettings settings) => settings.AutoRunMinutes * 60_000L;
}
