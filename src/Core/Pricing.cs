using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoUndercut.Core;

public enum UndercutMode
{
    FixedAmount,
    Percentage,
}

public sealed class UndercutSettings
{
    public const int MinDelayMs = 1000;
    public const int MaxDelayMs = 5000;
    public const int DefaultDelayMs = 1000;
    public const int DelayStepMs = 100;

    public UndercutMode Mode { get; set; } = UndercutMode.FixedAmount;
    public int FixedAmount { get; set; } = 1;
    public int Percentage { get; set; } = 1;
    public bool SkipExpensive { get; set; }
    public int ExpensiveThreshold { get; set; } = 1_000_000;
    public bool DropProtection { get; set; } = true;
    public int MaxDropPercent { get; set; } = 50;

    public int DropProtectionFrom { get; set; } = 5_000;
    public int DelayMs { get; set; } = DefaultDelayMs;
    public bool LogToChat { get; set; }

    public static readonly IReadOnlyList<int> AutoRunChoices = [30, 60, 90, 120, 150, 180, 210, 240, 270, 300];

    public bool AutoRun { get; set; }
    public int AutoRunMinutes { get; set; } = 30;

    public int AutoRunChoice => Enumerable.Range(0, AutoRunChoices.Count).MinBy(i => Math.Abs(AutoRunChoices[i] - AutoRunMinutes));

    public static string DurationLabel(int minutes)
        => minutes < 60 ? $"{minutes} min"
            : minutes % 60 == 0 ? $"{minutes / 60} h"
            : $"{minutes / 60} h {minutes % 60} min";

    public HashSet<string> ExcludedRetainers { get; set; } = [];

    public void Clamp()
    {
        FixedAmount = Math.Max(FixedAmount, 1);
        Percentage = Math.Clamp(Percentage, 1, 99);
        ExpensiveThreshold = Math.Max(ExpensiveThreshold, 1);
        DelayMs = Math.Clamp((DelayMs + (DelayStepMs / 2)) / DelayStepMs * DelayStepMs, MinDelayMs, MaxDelayMs);
        AutoRunMinutes = AutoRunChoices[AutoRunChoice];
        MaxDropPercent = Math.Clamp(MaxDropPercent, 1, 99);
        DropProtectionFrom = Math.Max(DropProtectionFrom, 0);
    }
}

public readonly record struct Listing(long UnitPrice, bool IsHq, ulong RetainerId);

public static class Pricing
{
    public static bool IsTooExpensive(UndercutSettings settings, long currentPrice)
        => settings.SkipExpensive && currentPrice > settings.ExpensiveThreshold;

    public static bool IsDropTooBig(UndercutSettings settings, long currentPrice, long newPrice)
        => settings.DropProtection
            && currentPrice >= settings.DropProtectionFrom
            && (currentPrice - newPrice) * 100 > currentPrice * settings.MaxDropPercent;

    public static Listing? Cheapest(IEnumerable<Listing> listings, bool hqOnly, IReadOnlySet<ulong> ownRetainers)
    {
        Listing? best = null;
        foreach (var listing in listings)
        {
            if (hqOnly && !listing.IsHq)
                continue;

            if (best is not { } current
                || listing.UnitPrice < current.UnitPrice
                || (listing.UnitPrice == current.UnitPrice && ownRetainers.Contains(listing.RetainerId)))
                best = listing;
        }

        return best;
    }

    public static long NewPrice(UndercutSettings settings, Listing cheapest, IReadOnlySet<ulong> ownRetainers)
    {
        if (ownRetainers.Contains(cheapest.RetainerId))
            return cheapest.UnitPrice;

        var price = settings.Mode == UndercutMode.FixedAmount
            ? cheapest.UnitPrice - settings.FixedAmount
            : cheapest.UnitPrice * (100 - settings.Percentage) / 100;

        return Math.Max(price, 1);
    }
}
