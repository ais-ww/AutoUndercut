using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoUndercut.Core;

public enum RunScope
{
    AllRetainers,
    OpenSellList,
}

/// <summary>
/// One click of the button. <see cref="Tick"/> is called every frame and moves the work forward
/// without ever blocking the game.
/// </summary>
public sealed class UndercutRun
{
    public const int MaxAttempts = 3;
    public const int SearchTimeoutMs = 5000;
    public const int WindowTimeoutMs = 10000;
    public const int StepPauseMs = 300;

    // "No items found." has to stay up this long, so a window still loading is not taken for empty.
    public const int EmptyConfirmMs = 1000;

    // The server's "Please wait" has to stay up a moment too, before the search counts as refused.
    public const int RefusedConfirmMs = 1500;

    public const int ItemPauseMs = 200;

    // The delay from Settings keeps searches apart, so it is paid before a search and not after
    // every item. This much comes on top: the time the windows took when it was paid after.
    public const int SearchGapExtraMs = 800;
    private const int DialogClickMs = 250;

    // AutoRetainer picks its next retainer every 2 seconds, so shorter silences mean nothing.
    public const int QuietMs = 3000;

    private readonly IMarketGame game;
    private readonly UndercutSettings settings;
    private readonly Func<long> now;
    private readonly Action<string> log;
    private readonly Action<string> announce;
    private readonly IEnumerator<bool> steps;
    private IReadOnlySet<ulong> own = new HashSet<ulong>();
    private long? lastSearchEnd;

    public bool Finished { get; private set; }

    /// <summary>It went through to the end: not stopped, and nothing failed.</summary>
    public bool Completed { get; private set; }
    public int Updated { get; private set; }
    public int Skipped { get; private set; }

    /// <param name="log">Item by item detail.</param>
    /// <param name="announce">How the run ended: the user always sees this.</param>
    public UndercutRun(IMarketGame game, UndercutSettings settings, RunScope scope, Func<long> now, Action<string> log, Action<string> announce)
    {
        this.game = game;
        this.settings = settings;
        this.now = now;
        this.log = log;
        this.announce = announce;
        steps = (scope == RunScope.AllRetainers ? AllRetainers() : OneRetainer()).GetEnumerator();
        game.PausePriceHelper(true);
    }

    public void Tick()
    {
        if (Finished)
            return;

        try
        {
            if (!steps.MoveNext())
            {
                Completed = true;
                Finish($"Done. {Updated} updated, {Skipped} skipped.");
            }
        }
        catch (Exception e)
        {
            Finish($"Stopped: {e.Message} {Updated} updated, {Skipped} skipped.");
        }
    }

    public void Stop()
    {
        if (!Finished)
            Finish($"Stopped by you. {Updated} updated, {Skipped} skipped.");
    }

    private void Finish(string message)
    {
        Finished = true;
        game.HoldOtherAutomation(false);
        game.PausePriceHelper(false);
        announce(message);
    }

    private IEnumerable<bool> OneRetainer()
    {
        // Its list is already open, so AutoRetainer only has to be idle and held back.
        while (game.OtherAutomationBusy)
            yield return true;
        game.HoldOtherAutomation(true);

        foreach (var step in SellList())
            yield return step;
    }

    private IEnumerable<bool> AllRetainers()
    {
        foreach (var step in TakeTurn())
            yield return step;

        var chosen = game.ActiveRetainers().Where(r => !settings.ExcludedRetainers.Contains(r.Name)).ToList();
        if (chosen.Count == 0)
            announce("No retainer is selected in Settings.");

        foreach (var retainer in chosen)
        {
            // Between two retainers is the safe point to let AutoRetainer work.
            foreach (var step in TakeTurn())
                yield return step;
            foreach (var step in Require(() => game.RetainerListReady, "the retainer list was closed. Ring the bell and start again."))
                yield return step;

            game.OpenRetainer(retainer.Index);
            foreach (var step in Require(() => game.RetainerMenuReady, "the retainer menu did not open.", clickDialog: true))
                yield return step;
            foreach (var step in Sleep(StepPauseMs))
                yield return step;

            game.OpenSellList();
            foreach (var step in Require(() => game.SellListReady, "the list of items for sale did not open."))
                yield return step;
            foreach (var step in Sleep(StepPauseMs))
                yield return step;

            foreach (var step in SellList())
                yield return step;

            game.CloseSellList();
            foreach (var step in Require(() => game.RetainerMenuReady, "the retainer menu did not come back."))
                yield return step;
            foreach (var step in Sleep(StepPauseMs))
                yield return step;

            game.CloseRetainer();
            foreach (var step in Require(() => game.RetainerListReady, "the retainer list did not come back.", clickDialog: true))
                yield return step;
            foreach (var step in Sleep(StepPauseMs))
                yield return step;
        }
    }

    /// <summary>Lets AutoRetainer finish whatever it has to do, then holds it back again.</summary>
    private IEnumerable<bool> TakeTurn()
    {
        game.HoldOtherAutomation(false);

        var quietSince = now();
        var announced = false;
        while (true)
        {
            if (game.OtherAutomationBusy)
            {
                quietSince = now();
                if (!announced)
                    log("Paused while AutoRetainer works.");
                announced = true;
            }
            else if (!game.OtherAutomationPending || now() - quietSince >= QuietMs)
            {
                break;
            }

            yield return true;
        }

        if (announced)
            log("AutoRetainer is done, carrying on.");

        game.HoldOtherAutomation(true);
    }

    private IEnumerable<bool> SellList()
    {
        own = game.OwnRetainerIds();
        var count = game.ListingCount;

        // What the market showed for each item, so a second listing of it needs no new search.
        // Kept for one retainer only: the next one looks again and sees what the others now ask.
        var known = new Dictionary<(string Name, bool IsHq), Listing?>();

        for (var index = 0; index < count; index++)
        {
            foreach (var step in Listing(index, known))
                yield return step;
        }
    }

    private IEnumerable<bool> Listing(int index, Dictionary<(string Name, bool IsHq), Listing?> known)
    {
        foreach (var step in Require(() => game.SellListReady, "the list of items for sale was closed."))
            yield return step;

        // Clicking elsewhere can close or replace the item menu, so it gets a few tries.
        var opened = false;
        for (var attempt = 1; attempt <= MaxAttempts && !opened; attempt++)
        {
            game.OpenListingMenu(index);
            foreach (var step in Require(() => game.ListingMenuReady, "the item menu did not open."))
                yield return step;
            foreach (var step in Sleep(StepPauseMs))
                yield return step;

            opened = game.ChooseAdjustPrice();
            if (!opened)
            {
                foreach (var step in Sleep(StepPauseMs))
                    yield return step;
            }
        }

        if (!opened)
        {
            Skipped++;
            log($"Skipped listing {index + 1}: its price cannot be adjusted.");
            yield break;
        }

        foreach (var step in Require(() => game.PriceWindowReady, "the price window did not open."))
            yield return step;
        foreach (var step in Sleep(StepPauseMs))
            yield return step;

        var item = game.ReadListedItem();
        if (Pricing.IsTooExpensive(settings, item.CurrentPrice))
        {
            Skipped++;
            log($"{item.Name}: {item.CurrentPrice:N0} gil is above your threshold, left as it is.");
            game.CancelPrice();
            foreach (var step in ClosePriceWindow(StepPauseMs))
                yield return step;
            yield break;
        }

        var key = (item.Name, item.IsHq);
        var unanswered = false;
        if (!known.TryGetValue(key, out var cheapest))
        {
            if (lastSearchEnd is { } last)
            {
                foreach (var step in Sleep((int)(last + settings.DelayMs + SearchGapExtraMs - now())))
                    yield return step;
            }

            SearchResult? answer = null;
            // An empty answer is retried too: a blocked search can look like an empty market.
            for (var attempt = 1; attempt <= MaxAttempts && answer is not { Listings.Count: > 0 }; attempt++)
            {
                game.StartSearch();
                var deadline = now() + SearchTimeoutMs;

                long? emptySince = null;
                long? refusedSince = null;
                var empty = false;
                var refused = false;

                // Listings come in batches of ten: wait until one we can compare with shows up.
                while (now() < deadline && !empty && !refused && !IsEnough(game.Search, item.IsHq))
                {
                    var silent = game.Search is null;
                    emptySince = silent && game.NothingListed ? emptySince ?? now() : null;
                    refusedSince = silent && game.SearchRefused ? refusedSince ?? now() : null;
                    empty = now() - emptySince >= EmptyConfirmMs;
                    refused = now() - refusedSince >= RefusedConfirmMs;
                    if (!empty && !refused)
                        yield return true;
                }

                answer = game.Search;
                game.CloseSearch();
                lastSearchEnd = now();

                // Nothing on the market (yours is the only one): searching again would not change that.
                if (answer is null && empty)
                {
                    answer = new SearchResult([], true);
                    break;
                }

                if (answer is not { Listings.Count: > 0 })
                {
                    var why = refused ? "the server asked to wait" : "no prices received";
                    log($"{item.Name}: {why} (attempt {attempt} of {MaxAttempts}).");
                    if (attempt < MaxAttempts)
                    {
                        foreach (var step in Sleep(settings.DelayMs))
                            yield return step;
                    }
                }
            }

            cheapest = answer is { } result ? Pricing.Cheapest(result.Listings, item.IsHq, own) : null;
            // A search the server never answered says nothing about the market: the next one tries again.
            unanswered = answer is null;
            if (!unanswered)
                known[key] = cheapest;
        }

        if (cheapest is { } listing)
        {
            var price = Pricing.NewPrice(settings, listing, own);
            if (Pricing.IsDropTooBig(settings, item.CurrentPrice, price))
            {
                game.CancelPrice();
                Skipped++;
                log($"{item.Name}: {price:N0} gil would be more than {settings.MaxDropPercent}% down, left at {item.CurrentPrice:N0}.");
            }
            else if (price >= item.CurrentPrice)
            {
                // Prices only ever go down: if yours is already lower, it stays.
                game.CancelPrice();
                log(price == item.CurrentPrice
                    ? $"{item.Name}: already at {price:N0} gil."
                    : $"{item.Name}: yours is already lower, left at {item.CurrentPrice:N0} gil.");
            }
            else
            {
                game.ConfirmPrice(price);
                Updated++;
                log($"{item.Name}: {item.CurrentPrice:N0} -> {price:N0} gil.");
            }
        }
        else
        {
            game.CancelPrice();
            Skipped++;
            log(unanswered
                ? $"{item.Name}: skipped, the server never answered."
                : $"{item.Name}: skipped, nothing to compare with on the market board.");
        }

        foreach (var step in ClosePriceWindow(ItemPauseMs))
            yield return step;
    }

    private bool IsEnough(SearchResult? search, bool hqOnly)
        => search is { } result && (result.Complete || Pricing.Cheapest(result.Listings, hqOnly, own) is not null);

    private IEnumerable<bool> ClosePriceWindow(int pauseMs)
    {
        foreach (var step in Require(() => game.PriceWindowClosed, "the price window did not close."))
            yield return step;

        // Plugins such as Marketbuddy open a search by themselves with the price window,
        // also when this item needed none: it must not stay open.
        game.CloseSearch();

        foreach (var step in Sleep(pauseMs))
            yield return step;
    }

    private IEnumerable<bool> Sleep(int ms)
    {
        var end = now() + ms;
        while (now() < end)
            yield return true;
    }

    private IEnumerable<bool> Require(Func<bool> condition, string failure, bool clickDialog = false)
    {
        var deadline = now() + WindowTimeoutMs;
        long nextClick = 0;

        while (!condition())
        {
            if (now() >= deadline)
                throw new InvalidOperationException(failure);

            if (clickDialog && now() >= nextClick)
            {
                game.AdvanceDialog();
                nextClick = now() + DialogClickMs;
            }

            yield return true;
        }
    }
}
