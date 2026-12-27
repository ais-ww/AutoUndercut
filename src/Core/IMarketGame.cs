using System.Collections.Generic;

namespace AutoUndercut.Core;

/// <summary>A retainer as shown in the retainer list, at position <see cref="Index"/>.</summary>
public readonly record struct RetainerEntry(int Index, string Name);

public readonly record struct ListedItem(string Name, bool IsHq, long CurrentPrice);

/// <summary>What has arrived so far for the current price search.</summary>
public readonly record struct SearchResult(IReadOnlyList<Listing> Listings, bool Complete);

/// <summary>Everything the run needs from the game. Every call happens on the framework thread.</summary>
public interface IMarketGame
{
    /// <summary>AutoRetainer is in the middle of its own work.</summary>
    bool OtherAutomationBusy { get; }

    /// <summary>AutoRetainer has retainers it could start on.</summary>
    bool OtherAutomationPending { get; }

    /// <summary>While held, AutoRetainer does not start anything.</summary>
    void HoldOtherAutomation(bool hold);

    /// <summary>While paused, Marketbuddy leaves the price windows alone.</summary>
    void PausePriceHelper(bool pause);

    bool RetainerListReady { get; }
    IReadOnlyList<RetainerEntry> ActiveRetainers();
    IReadOnlySet<ulong> OwnRetainerIds();
    void OpenRetainer(int index);

    /// <summary>Clicks through the retainer's speech bubble, if one is showing.</summary>
    void AdvanceDialog();

    bool RetainerMenuReady { get; }
    void OpenSellList();
    bool SellListReady { get; }
    int ListingCount { get; }
    void OpenListingMenu(int index);
    bool ListingMenuReady { get; }

    /// <summary>Returns false, and closes the menu, when the listing has no price to adjust.</summary>
    bool ChooseAdjustPrice();

    bool PriceWindowReady { get; }
    bool PriceWindowClosed { get; }
    ListedItem ReadListedItem();
    void StartSearch();

    /// <summary>Null until the server has answered.</summary>
    SearchResult? Search { get; }

    /// <summary>The results window says "No items found.".</summary>
    bool NothingListed { get; }

    /// <summary>The results window says "Please wait and try your search again.".</summary>
    bool SearchRefused { get; }

    void CloseSearch();
    void ConfirmPrice(long price);
    void CancelPrice();
    void CloseSellList();
    void CloseRetainer();
}
