using AutoUndercut.Core;

var failures = 0;

void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
    if (!ok)
        failures++;
}

var own = new HashSet<ulong> { 7 };
var fixed3 = new UndercutSettings { FixedAmount = 3 };
var tenPercent = new UndercutSettings { Mode = UndercutMode.Percentage, Percentage = 10 };

Check("a wrapped name ends up on one line", ItemName.Clean("Approved Grade 4 Artisanal \r\nSkybuilders' Cocoon") == "Approved Grade 4 Artisanal Skybuilders' Cocoon");
Check("the HQ icon is not part of the name", ItemName.Clean("Rinascita Pendulums \uE03C") == "Rinascita Pendulums");
Check("fixed amount", Pricing.NewPrice(fixed3, new Listing(1000, false, 1), own) == 997);
Check("percentage", Pricing.NewPrice(tenPercent, new Listing(1000, false, 1), own) == 900);
Check("percentage on a huge price does not overflow", Pricing.NewPrice(tenPercent, new Listing(999_999_999, false, 1), own) == 899_999_999);
Check("never below 1 gil", Pricing.NewPrice(fixed3, new Listing(2, false, 1), own) == 1);
Check("own retainer is matched", Pricing.NewPrice(fixed3, new Listing(1000, false, 7), own) == 1000);
Check("own retainer wins a tie", Pricing.Cheapest([new(50, false, 1), new(50, false, 7)], false, own)?.RetainerId == 7);
Check("HQ compares with HQ only", Pricing.Cheapest([new(10, false, 1), new(80, true, 2)], true, own)?.UnitPrice == 80);
Check("threshold off by default", !Pricing.IsTooExpensive(new UndercutSettings(), 5_000_000));
Check("5M is above a 4M threshold", Pricing.IsTooExpensive(new UndercutSettings { SkipExpensive = true, ExpensiveThreshold = 4_000_000 }, 5_000_000));

var guard = new UndercutSettings { DropProtection = true, MaxDropPercent = 30 };
Check("drop protection is on by default at 50%", new UndercutSettings() is { DropProtection: true, MaxDropPercent: 50 });
Check("it can be switched off", !Pricing.IsDropTooBig(new UndercutSettings { DropProtection = false }, 100_000, 1));
Check("a drop of exactly the limit is allowed", !Pricing.IsDropTooBig(guard, 100_000, 70_000));
Check("a bigger drop is refused", Pricing.IsDropTooBig(guard, 100_000, 69_999));
Check("a cheap item is updated even after a big drop", !Pricing.IsDropTooBig(guard, 100, 49));
Check("protection starts at exactly 5,000", Pricing.IsDropTooBig(guard, 5_000, 1) && !Pricing.IsDropTooBig(guard, 4_999, 1));
Check("raising the price is never refused", !Pricing.IsDropTooBig(guard, 100_000, 500_000));

var low = new UndercutSettings { DelayMs = 100 };
low.Clamp();
Check("delay cannot go under 1000 ms", low.DelayMs == 1000);
Check("delay starts at 1000 ms", new UndercutSettings().DelayMs == 1000);
var high = new UndercutSettings { DelayMs = 60_000 };
high.Clamp();
Check("delay cannot go over 5000 ms", high.DelayMs == 5000);
var odd = new UndercutSettings { DelayMs = 3224 };
odd.Clamp();
Check("delay moves in steps of 100 ms", odd.DelayMs == 3200);
Check("chat log is off by default", !new UndercutSettings().LogToChat);

{
    var answers = new AnswerFilter();
    var all = true;
    // The game's numbers start over, here every 256 searches.
    for (var search = 0; search < 1000; search++)
    {
        all &= answers.Accept(search % 256) && answers.Accept(search % 256);
        answers.Close();
    }

    Check("answers are still heard after the request numbers start over", all);
    answers.Accept(5);
    answers.Close();
    Check("a late answer to the previous search is ignored", !answers.Accept(5) && answers.Accept(6));
    answers.Close();
    answers.Close();
    Check("closing twice keeps the last number", !answers.Accept(6));
}

{
    int Snapped(int minutes)
    {
        var s = new UndercutSettings { AutoRunMinutes = minutes };
        s.Clamp();
        return s.AutoRunMinutes;
    }

    Check("automatic run starts at 30 minutes", new UndercutSettings().AutoRunMinutes == 30);
    Check("from 30 minutes to 5 hours, in half hours", Snapped(1) == 30 && Snapped(100) == 90 && Snapped(9999) == 300);
    Check("the time reads in hours", UndercutSettings.DurationLabel(30) == "30 min" && UndercutSettings.DurationLabel(120) == "2 h" && UndercutSettings.DurationLabel(270) == "4 h 30 min");
}

{
    var off = new UndercutSettings { AutoRunMinutes = 10 };
    var on = new UndercutSettings { AutoRun = true, AutoRunMinutes = 10 };
    var timer = new AutoRunTimer();
    timer.RunCompleted(0);
    Check("automatic run is off by default", !new UndercutSettings().AutoRun && !timer.Tick(off, false, true, false, 600_000) && timer.RemainingMs(off, 0) is null);
    Check("nothing is counted before your first run", !timer.Tick(on, false, true, false, 0) && !timer.Tick(on, false, true, false, 9_000_000) && timer.RemainingMs(on, 0) is null);

    timer.RunCompleted(10_000_000);
    Check("after a run it waits the interval", !timer.Tick(on, false, true, false, 10_599_999) && timer.RemainingMs(on, 10_300_000) == 300_000 && timer.Tick(on, false, true, false, 10_600_000));
    Check("and starts only once", !timer.Tick(on, false, true, false, 20_000_000));

    timer.RunCompleted(20_000_000);
    Check("closing the retainer list cancels the count", !timer.Tick(on, false, false, false, 20_000_001) && !timer.Tick(on, false, true, false, 30_000_000));

    timer.RunCompleted(30_000_000);
    timer.Cancel();
    Check("Stop timer cancels the count", !timer.Tick(on, false, true, false, 40_000_000));

    timer.RunCompleted(40_000_000);
    Check("it never starts while AutoRetainer works", !timer.Tick(on, false, false, true, 41_000_000) && timer.Tick(on, false, true, false, 41_000_001));
}

{
    var game = new FakeGame([new(5000, false, 1000)]);
    var run = game.Run(new UndercutSettings { FixedAmount = 1 });
    Check("all retainers: every listing updated", run.Updated == 2 && game.Confirmed.SequenceEqual([4999L, 4999L]));
    Check("one search per listing", game.SearchTimes.Count == 2);
    Check("waits the delay between items", game.SearchTimes[1] - game.SearchTimes[0] >= 1000);
    Check("the summary is announced on its own", game.Announcements is ["Done. 2 updated, 0 skipped."] && game.Messages.Count == 2);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { SameItem = true };
    var run = game.Run(new UndercutSettings { FixedAmount = 1 });
    Check("nothing left to wait for at the end", game.ClosedAt - game.ConfirmedAt[1] < 1500);
    Check("a second listing of an item gets the price without a new search", run.Updated == 2 && game.SearchTimes.Count == 1 && game.Confirmed.SequenceEqual([4999L, 4999L]));
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { SameItem = true };
    game.Run(new UndercutSettings());
    Check("the same item again follows at once", game.ConfirmedAt[1] - game.ConfirmedAt[0] < 1500);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { SameItem = true };
    game.Run(new UndercutSettings());
    Check("no search window is left open after a reused price", !game.SearchWindowOpen);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { SameItem = true, Retainers = [new(0, "Alpha"), new(1, "Beta")] };
    game.Run(new UndercutSettings());
    Check("the next retainer looks at the market again", game.SearchTimes.Count == 2);
    Check("and searches stay the delay apart", game.SearchTimes[1] - game.SearchTimes[0] >= 1000);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { SameItem = true, BlockedSearches = 3 };
    var run = game.Run(new UndercutSettings());
    Check("a search that was never answered is not remembered", run.Skipped == 1 && run.Updated == 1 && game.SearchTimes.Count == 4);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { BlockedSearches = 1 };
    var run = game.Run(new UndercutSettings());
    Check("a blocked search is retried and succeeds", run.Updated == 2 && game.SearchTimes.Count == 3);
    var wait = game.SearchTimes[1] - game.SearchTimes[0];
    Check("a refusal is noticed early, then waits the full delay", wait >= UndercutRun.RefusedConfirmMs + 1000 && wait < UndercutRun.SearchTimeoutMs + 1000);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { BlockedSearches = 3 };
    var run = game.Run(new UndercutSettings());
    Check("after 3 attempts only that item is skipped", run.Skipped == 1 && run.Updated == 1 && game.SearchTimes.Count == 4);
}

{
    var game = new FakeGame([]);
    var run = game.Run(new UndercutSettings());
    Check("empty market leaves prices alone", run.Skipped == 2 && game.Confirmed.Count == 0);
    Check("an empty answer is retried", game.SearchTimes.Count == 6);
}

{
    var game = new FakeGame([]) { ShowsNoItemsFound = true, BlockedSearches = 99 };
    var run = game.Run(new UndercutSettings());
    Check("\"No items found\" is not retried", game.SearchTimes.Count == 2 && run.Skipped == 2 && game.Confirmed.Count == 0);
    Check("and says there is nothing to compare with", game.Messages.All(m => m.EndsWith("nothing to compare with on the market board.")));
}

{
    var game = new FakeGame([new(5000, false, 1000)]);
    var run = game.Run(new UndercutSettings { SkipExpensive = true, ExpensiveThreshold = 4000 });
    Check("expensive items are not even searched", run.Skipped == 2 && game.SearchTimes.Count == 0);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { MenuNeverOpens = true };
    var run = game.Run(new UndercutSettings());
    Check("a window that never opens stops the run", run.Finished && game.Announcements is [var why] && why.StartsWith("Stopped:"));
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { WrongMenus = 2 };
    var run = game.Run(new UndercutSettings());
    Check("an interrupted item menu is opened again", run.Updated == 2 && run.Skipped == 0);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { WrongMenus = 3 };
    var run = game.Run(new UndercutSettings());
    Check("a menu without Adjust Price skips only that item", run.Updated == 1 && run.Skipped == 1);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { AutoRetainerWorks = (0, 20_000) };
    var run = game.Run(new UndercutSettings());
    Check("waits until AutoRetainer is done", game.OpenedAt[0] >= 20_000 && run.Updated == 2);
    Check("says it paused and resumed", game.Messages.Contains("Paused while AutoRetainer works.") && game.Messages.Contains("AutoRetainer is done, carrying on."));
    Check("releases AutoRetainer at the end", !game.Held);
    Check("Marketbuddy is paused for the run, and released at the end", game.PauseCalls.SequenceEqual([true, false]));
}

{
    var game = new FakeGame([new(5000, false, 1000)]);
    var run = new UndercutRun(game, new UndercutSettings(), RunScope.AllRetainers, () => 0, game.Messages.Add, game.Announcements.Add);
    run.Tick();
    var held = game.Held;
    run.Stop();
    Check("holds AutoRetainer while working, releases it on Stop", held && !game.Held);
    Check("Stop releases Marketbuddy too", game.PauseCalls.SequenceEqual([true, false]));
}

{
    var game = new FakeGame([new(1000, false, 1000)]);
    var run = game.Run(new UndercutSettings { DropProtection = true, MaxDropPercent = 30 });
    Check("a very low listing leaves your price alone", run.Skipped == 2 && run.Updated == 0 && game.Confirmed.Count == 0);
}

{
    var game = new FakeGame([new(100_000, false, 1000)]);
    var run = game.Run(new UndercutSettings());
    Check("a price is never raised", run.Updated == 0 && run.Skipped == 0 && game.Confirmed.Count == 0);
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { Retainers = [new(0, "Alpha"), new(1, "Beta"), new(2, "Gamma")] };
    game.Run(new UndercutSettings());
    Check("every retainer by default", game.Opened.SequenceEqual([0, 1, 2]));
}

{
    var game = new FakeGame([new(5000, false, 1000)]) { Retainers = [new(0, "Alpha"), new(1, "Beta"), new(2, "Gamma")] };
    game.Run(new UndercutSettings { ExcludedRetainers = ["Alpha", "Gamma"] });
    Check("unticked retainers are not opened", game.Opened.SequenceEqual([1]));
}

{
    var game = new FakeGame([new(5000, false, 1000)]);
    var run = game.Run(new UndercutSettings { ExcludedRetainers = ["Alpha"] });
    Check("with none selected it says so and does nothing", game.Opened.Count == 0 && game.Announcements.Contains("No retainer is selected in Settings.") && run.Finished);
}

Console.WriteLine(failures == 0 ? "All passed." : $"{failures} failed.");
return failures;

/// <summary>A pretend game with one retainer selling two items at 5000 gil.</summary>
internal sealed class FakeGame(Listing[] market) : IMarketGame
{
    private enum Screen { RetainerList, RetainerMenu, SellList, ItemMenu, PriceWindow }

    private Screen screen = Screen.RetainerList;
    private bool searchAnswered;
    private long time;

    public int BlockedSearches { get; set; }
    public bool MenuNeverOpens { get; set; }
    public int WrongMenus { get; set; }
    public bool SameItem { get; set; }

    /// <summary>Pretend Marketbuddy: a search window opens together with the price window.</summary>
    public bool SearchWindowOpen { get; private set; }
    private int listing;
    public List<long> Confirmed { get; } = [];
    public List<long> SearchTimes { get; } = [];
    public List<string> Messages { get; } = [];
    public List<string> Announcements { get; } = [];

    /// <summary>Pretend AutoRetainer: works during these moments.</summary>
    public (long From, long To) AutoRetainerWorks { get; set; } = (-1, -1);
    public bool Held { get; private set; }
    public List<long> OpenedAt { get; } = [];
    public bool OtherAutomationBusy => time >= AutoRetainerWorks.From && time < AutoRetainerWorks.To;
    public bool OtherAutomationPending => false;
    public void HoldOtherAutomation(bool hold) => Held = hold;
    public List<bool> PauseCalls { get; } = [];
    public void PausePriceHelper(bool pause) => PauseCalls.Add(pause);

    public UndercutRun Run(UndercutSettings settings)
    {
        var run = new UndercutRun(this, settings, RunScope.AllRetainers, () => time, Messages.Add, Announcements.Add);
        for (var frame = 0; frame < 100_000 && !run.Finished; frame++)
        {
            run.Tick();
            time += 16;
        }

        return run;
    }

    public bool RetainerListReady => screen == Screen.RetainerList;
    public List<RetainerEntry> Retainers { get; set; } = [new(0, "Alpha")];
    public List<int> Opened { get; } = [];
    public IReadOnlyList<RetainerEntry> ActiveRetainers() => Retainers;
    public IReadOnlySet<ulong> OwnRetainerIds() => new HashSet<ulong> { 7 };
    public void OpenRetainer(int index)
    {
        OpenedAt.Add(time);
        Opened.Add(index);
        screen = Screen.RetainerMenu;
    }
    public void AdvanceDialog() { }
    public bool RetainerMenuReady => screen == Screen.RetainerMenu && !MenuNeverOpens;
    public void OpenSellList() => screen = Screen.SellList;
    public bool SellListReady => screen == Screen.SellList;
    public int ListingCount => 2;
    public void OpenListingMenu(int index)
    {
        listing = index;
        screen = Screen.ItemMenu;
    }
    public bool ListingMenuReady => screen == Screen.ItemMenu;

    public bool ChooseAdjustPrice()
    {
        if (WrongMenus-- > 0)
        {
            screen = Screen.SellList;
            return false;
        }

        screen = Screen.PriceWindow;
        SearchWindowOpen = true;
        return true;
    }

    public bool PriceWindowReady => screen == Screen.PriceWindow;
    public bool PriceWindowClosed => screen != Screen.PriceWindow;
    public ListedItem ReadListedItem() => new(SameItem ? "Fire Crystal" : $"Item {listing}", false, 5000);

    public void StartSearch()
    {
        SearchTimes.Add(time);
        searchAnswered = BlockedSearches-- <= 0;
    }

    public SearchResult? Search => searchAnswered ? new SearchResult(market, true) : null;
    public bool ShowsNoItemsFound { get; set; }
    public bool NothingListed => ShowsNoItemsFound;
    public bool SearchRefused => !ShowsNoItemsFound && !searchAnswered;
    public void CloseSearch()
    {
        searchAnswered = false;
        SearchWindowOpen = false;
    }

    public List<long> ConfirmedAt { get; } = [];
    public long ClosedAt { get; private set; }

    public void ConfirmPrice(long price)
    {
        ConfirmedAt.Add(time);
        Confirmed.Add(price);
        screen = Screen.SellList;
    }

    public void CancelPrice() => screen = Screen.SellList;
    public void CloseSellList()
    {
        ClosedAt = time;
        screen = Screen.RetainerMenu;
    }
    public void CloseRetainer() => screen = Screen.RetainerList;
}
