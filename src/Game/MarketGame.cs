using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Network.Structures;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AutoUndercut.Core;
using LuminaAddon = Lumina.Excel.Sheets.Addon;

namespace AutoUndercut.Game;

/// <summary>Talks to the game's windows and listens for market board answers.</summary>
internal sealed unsafe class MarketGame : IMarketGame, IDisposable
{
    // Row of the "Adjust Price" menu text, in whatever language the client uses.
    private const uint AdjustPriceTextRow = 959;
    private static readonly uint[] NoItemsFoundTextRows = [1959, 1978];
    private static readonly uint[] PleaseWaitTextRows = [1997, 1998];
    private const int SellItemsMenuEntry = 2;
    private const int RetainerSlots = 10;
    private const int ListingsPerBatch = 10;
    private const char HqGlyph = '\uE03C';

    private readonly IGameGui gui;
    private readonly IDataManager data;
    private readonly IMarketBoard marketBoard;
    private readonly Configuration configuration;
    private readonly AutoRetainerLink autoRetainer;
    private readonly MarketbuddyLink marketbuddy;

    private readonly List<Listing> listings = [];
    private readonly HashSet<int> finishedRequests = [];
    private bool searching;
    private bool answered;
    private bool complete;
    private int requestId;

    public MarketGame(IGameGui gui, IDataManager data, IMarketBoard marketBoard, Configuration configuration, AutoRetainerLink autoRetainer,
        MarketbuddyLink marketbuddy)
    {
        this.gui = gui;
        this.data = data;
        this.marketBoard = marketBoard;
        this.configuration = configuration;
        this.autoRetainer = autoRetainer;
        this.marketbuddy = marketbuddy;
        marketBoard.OfferingsReceived += OnOfferings;
    }

    public void Dispose() => marketBoard.OfferingsReceived -= OnOfferings;

    public bool OtherAutomationBusy => autoRetainer.Busy;
    public bool OtherAutomationPending => autoRetainer.HasWork;
    public void HoldOtherAutomation(bool hold) => autoRetainer.Hold(hold);
    public void PausePriceHelper(bool pause) => marketbuddy.Pause(pause);

    public bool RetainerListReady => Ready("RetainerList") != null;
    public bool RetainerMenuReady => Ready("SelectString") != null;
    public bool SellListReady => Ready("RetainerSellList") != null && Ready("RetainerSell") == null;
    public bool ListingMenuReady => Ready("ContextMenu") != null;

    public bool PriceWindowReady
    {
        get
        {
            var window = (AddonRetainerSell*)Ready("RetainerSell");
            return window != null && window->AskingPrice != null && window->ItemName != null && window->AskingPrice->Value > 0;
        }
    }

    public bool PriceWindowClosed => gui.GetAddonByName("RetainerSell").IsNull;

    public IReadOnlyList<RetainerEntry> ActiveRetainers()
    {
        var window = Ready("RetainerList");
        var retainers = new List<RetainerEntry>();
        if (window == null)
            return retainers;

        // Each retainer takes ten values starting at 3: the name first, "is active" ninth.
        for (var i = 0; i < RetainerSlots; i++)
        {
            var name = 3 + (i * 10);
            var active = name + 8;
            if (active >= window->AtkValuesCount)
                break;

            var text = ReadText(window->AtkValues[name]);
            if (text.Length > 0 && window->AtkValues[active].Byte != 0)
                retainers.Add(new RetainerEntry(i, text));
        }

        return retainers;
    }

    /// <summary>Your retainers' names. Empty until a summoning bell has been used since login.</summary>
    public IReadOnlyList<string> RetainerNames()
    {
        var names = new List<string>();
        var manager = RetainerManager.Instance();
        if (manager == null)
            return names;

        for (uint i = 0; i < manager->GetRetainerCount(); i++)
        {
            var retainer = manager->GetRetainerBySortedIndex(i);
            if (retainer != null && retainer->RetainerId != 0)
                names.Add(retainer->NameString);
        }

        return names;
    }

    public IReadOnlySet<ulong> OwnRetainerIds()
    {
        var manager = RetainerManager.Instance();
        var changed = false;
        for (uint i = 0; i < manager->GetRetainerCount(); i++)
        {
            var retainer = manager->GetRetainerBySortedIndex(i);
            if (retainer != null && retainer->RetainerId != 0)
                changed |= configuration.OwnRetainers.Add(retainer->RetainerId);
        }

        // Remembered between sessions, so retainers of your other characters count too.
        if (changed)
            configuration.Save();

        return configuration.OwnRetainers;
    }

    public void OpenRetainer(int index)
    {
        var window = Ready("RetainerList");
        if (window != null)
            Fire(window, Int(2), UInt((uint)index), Int(0), Int(0));
    }

    public void AdvanceDialog()
    {
        var window = Ready("Talk");
        if (window == null)
            return;

        var click = new AtkEvent
        {
            Listener = (AtkEventListener*)window,
            Target = &AtkStage.Instance()->AtkEventTarget,
            State = new AtkEventState { StateFlags = (AtkEventStateFlags)132 },
        };
        var details = default(AtkEventData);
        window->ReceiveEvent(AtkEventType.MouseDown, 0, &click, &details);
        window->ReceiveEvent(AtkEventType.MouseClick, 0, &click, &details);
        window->ReceiveEvent(AtkEventType.MouseUp, 0, &click, &details);
    }

    public void OpenSellList()
    {
        var window = Ready("SelectString");
        if (window != null)
            Fire(window, Int(SellItemsMenuEntry));
    }

    public int ListingCount
    {
        get
        {
            var container = InventoryManager.Instance()->GetInventoryContainer(InventoryType.RetainerMarket);
            if (container == null)
                return 0;

            var count = 0;
            for (var i = 0; i < container->Size; i++)
            {
                var slot = container->GetInventorySlot(i);
                if (slot != null && slot->ItemId != 0)
                    count++;
            }

            return count;
        }
    }

    public void OpenListingMenu(int index)
    {
        var window = Ready("RetainerSellList");
        if (window != null)
            Fire(window, Int(0), Int(index), Int(1));
    }

    public bool ChooseAdjustPrice()
    {
        var menu = Ready("ContextMenu");
        if (menu == null)
            return false;

        var wanted = data.GetExcelSheet<LuminaAddon>().GetRow(AdjustPriceTextRow).Text.ExtractText();

        // Value 0 is the number of entries; their texts start at value 8.
        var entries = menu->AtkValuesCount > 0 ? (int)menu->AtkValues[0].UInt : 0;
        for (var i = 0; i < entries && 8 + i < menu->AtkValuesCount; i++)
        {
            if (string.Equals(ReadText(menu->AtkValues[8 + i]), wanted, StringComparison.OrdinalIgnoreCase))
            {
                Fire(menu, Int(0), Int(i), Int(0), Int(0), Int(0));
                return true;
            }
        }

        menu->Close(true);
        return false;
    }

    public ListedItem ReadListedItem()
    {
        var window = (AddonRetainerSell*)Ready("RetainerSell");
        if (window == null)
            throw new InvalidOperationException("the price window was closed.");

        var raw = MemoryHelper.ReadSeStringNullTerminated((nint)window->ItemName->NodeText.StringPtr.Value).TextValue;
        return new ListedItem(ItemName.Clean(raw), raw.Contains(HqGlyph), window->AskingPrice->Value);
    }

    public void StartSearch()
    {
        listings.Clear();
        searching = true;
        answered = false;
        complete = false;

        var window = Ready("RetainerSell");
        if (window != null)
            Fire(window, Int(4));
    }

    public SearchResult? Search => answered ? new SearchResult(listings, complete) : null;

    public bool NothingListed => ResultsShow(NoItemsFoundTextRows);
    public bool SearchRefused => ResultsShow(PleaseWaitTextRows);

    // The message line of the results window, compared in whatever language the client uses.
    private bool ResultsShow(uint[] textRows)
    {
        var window = (AddonItemSearchResult*)Ready("ItemSearchResult");
        if (window == null || window->ErrorMessage == null || !window->ErrorMessage->AtkResNode.IsVisible())
            return false;

        var shown = MemoryHelper.ReadSeStringNullTerminated((nint)window->ErrorMessage->NodeText.StringPtr.Value).TextValue;
        var texts = data.GetExcelSheet<LuminaAddon>();
        return textRows.Any(row => shown.Trim() == texts.GetRow(row).Text.ExtractText().Trim());
    }

    public void CloseSearch()
    {
        searching = false;
        if (answered)
            finishedRequests.Add(requestId);

        var results = gui.GetAddonByName("ItemSearchResult");
        if (!results.IsNull)
            ((AtkUnitBase*)results.Address)->Close(true);
    }

    public void ConfirmPrice(long price)
    {
        var window = (AddonRetainerSell*)Ready("RetainerSell");
        if (window == null)
            throw new InvalidOperationException("the price window was closed.");

        window->AskingPrice->SetValue((int)Math.Min(price, 999_999_999));
        Fire(&window->AtkUnitBase, Int(0));
        window->AtkUnitBase.Close(true);
    }

    public void CancelPrice()
    {
        var window = Ready("RetainerSell");
        if (window == null)
            return;

        Fire(window, Int(1));
        window->Close(true);
    }

    public void CloseSellList()
    {
        var window = Ready("RetainerSellList");
        if (window != null)
            window->Close(true);
    }

    public void CloseRetainer()
    {
        var window = Ready("SelectString");
        if (window != null)
            window->Close(true);
    }

    private void OnOfferings(IMarketBoardCurrentOfferings offerings)
    {
        if (!searching || finishedRequests.Contains(offerings.RequestId))
            return;

        var batch = offerings.ItemListings;

        // A late answer about another item must never set this item's price.
        var info = InfoProxyItemSearch.Instance();
        if (batch.Count > 0 && info != null && batch[0].ItemId != info->SearchItemId)
            return;

        requestId = offerings.RequestId;
        answered = true;
        complete = batch.Count < ListingsPerBatch;
        listings.AddRange(batch.Select(l => new Listing(l.PricePerUnit, l.IsHq, l.RetainerId)));
    }

    private AtkUnitBase* Ready(string name)
    {
        var window = (AtkUnitBase*)gui.GetAddonByName(name).Address;
        return window != null && window->IsVisible && window->IsReady ? window : null;
    }

    private static string ReadText(AtkValue value)
    {
        var isText = value.Type is AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString;
        return isText && value.String.Value != null
            ? MemoryHelper.ReadSeStringNullTerminated((nint)value.String.Value).TextValue
            : string.Empty;
    }

    private static AtkValue Int(int value) => new() { Type = AtkValueType.Int, Int = value };

    private static AtkValue UInt(uint value) => new() { Type = AtkValueType.UInt, UInt = value };

    private static void Fire(AtkUnitBase* window, params AtkValue[] values)
    {
        fixed (AtkValue* first = values)
            window->FireCallback((uint)values.Length, first, true);
    }
}
