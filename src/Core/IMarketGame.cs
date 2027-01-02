using System.Collections.Generic;

namespace AutoUndercut.Core;

public readonly record struct RetainerEntry(int Index, string Name);

public readonly record struct ListedItem(string Name, bool IsHq, long CurrentPrice);

public readonly record struct SearchResult(IReadOnlyList<Listing> Listings, bool Complete);

public interface IMarketGame
{
    bool OtherAutomationBusy { get; }

    bool OtherAutomationPending { get; }

    void HoldOtherAutomation(bool hold);

    void PausePriceHelper(bool pause);

    bool RetainerListReady { get; }
    IReadOnlyList<RetainerEntry> ActiveRetainers();
    IReadOnlySet<ulong> OwnRetainerIds();
    void OpenRetainer(int index);

    void AdvanceDialog();

    bool RetainerMenuReady { get; }
    void OpenSellList();
    bool SellListReady { get; }
    int ListingCount { get; }
    void OpenListingMenu(int index);
    bool ListingMenuReady { get; }

    bool ChooseAdjustPrice();

    bool PriceWindowReady { get; }
    bool PriceWindowClosed { get; }
    ListedItem ReadListedItem();
    void StartSearch();

    SearchResult? Search { get; }

    bool NothingListed { get; }

    bool SearchRefused { get; }

    void CloseSearch();
    void ConfirmPrice(long price);
    void CancelPrice();
    void CloseSellList();
    void CloseRetainer();
}
