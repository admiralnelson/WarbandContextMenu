using System.Reflection;
using Helpers;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;

namespace WarbandContextMenu;

/// <summary>
/// Inventory / trade screen. Right-click an item in either list for Preview / Buy / Buy x10 / Buy all / Sell /
/// Sell x10 / Sell all (+ the vanilla Encyclopedia concept page, which right-click used to open), or an equipped item for
/// Preview / Buy / Sell. The words follow the screen mode the way vanilla's own hints do: Buy/Sell when trading,
/// Take/Give when looting or using a stash, Take/Discard in the plain inventory.
///
/// Every transfer goes through <c>SPItemVM.ExecuteBuy/ExecuteSell(n)</c> with the Shift/Ctrl stack modifiers cleared,
/// so the amount is exactly n (vanilla clamps it again to the source stock). One transfer per click: a second buy in
/// the same frame can be dropped by vanilla's equipment-target check.
/// </summary>
internal sealed class InventoryMenuProvider : WidgetMenuProvider
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    // ExecuteConcept (vanilla right-click) is null-guarded on these two fields, so clearing them while our menu is open
    // makes a right-click release that still reaches the row harmless. They are restored when the menu closes.
    private static readonly FieldInfo? TradeGoodConcept = typeof(SPItemVM).GetField("_tradeGoodConceptObj", Private);
    private static readonly FieldInfo? ItemConcept = typeof(SPItemVM).GetField("_itemConceptObj", Private);

    public override string Name => "inventory";

    public override bool IsEnabled(ContextMenuConfig config) => config.InventoryEnabled;

    public override MenuRequest? TryCreate(WidgetProbe probe, ContextMenuConfig config)
    {
        if (probe.Layer.Name != "InventoryScreen")
            return null;
        SPInventoryVM? screen = probe.Layer.GetMovieIdentifier("Inventory")?.DataSource as SPInventoryVM
                                ?? BoundViewModel.Find<SPInventoryVM>(probe.Hovered, 64);
        SPItemVM? item = BoundViewModel.Find<SPItemVM>(probe.Hovered);
        // The item tooltip can open under the cursor (seen on equipped items in a small window), so the hovered widget
        // is the tooltip. Look for the item widget under the cursor geometrically instead, skipping the tooltip.
        if (item == null && IsInsideTooltip(probe.Hovered))
            item = ItemUnderCursor(probe);
        if (item == null || string.IsNullOrEmpty(item.StringId))
            return null;
        InventoryState? state = GameStateManager.Current?.ActiveState as InventoryState;
        InventoryLogic? logic = state?.InventoryLogic;
        if (screen == null || logic == null || screen.ItemPreview?.IsSelected == true)
            return null;

        InventoryWords words = InventoryWords.For(state!.InventoryMode);
        EquipmentElement element = item.ItemRosterElement.EquipmentElement;
        int otherStock = logic.FindItemFromSide(InventoryLogic.InventorySide.OtherInventory, element)?.Amount ?? 0;
        int playerStock = logic.FindItemFromSide(InventoryLogic.InventorySide.PlayerInventory, element)?.Amount ?? 0;
        bool transferable = item.IsTransferable;
        bool equipped = item.InventorySide is InventoryLogic.InventorySide.BattleEquipment
            or InventoryLogic.InventorySide.CivilianEquipment or InventoryLogic.InventorySide.StealthEquipment;

        bool StillHere() => ReferenceEquals(GameStateManager.Current?.ActiveState, state)
                            && !string.IsNullOrEmpty(item.StringId);

        void Buy(int amount)
        {
            if (!StillHere() || amount < 1) return;
            screen.IsFiveStackModifierActive = false;
            screen.IsEntireStackModifierActive = false;
            item.ExecuteBuy(amount);
        }

        void Sell(int amount)
        {
            if (!StillHere() || amount < 1) return;
            screen.IsFiveStackModifierActive = false;
            screen.IsEntireStackModifierActive = false;
            item.ExecuteSell(amount);
        }

        bool canBuy = transferable && otherStock >= 1;
        // An equipped item is sold straight from its slot (vanilla slot popup: ExecuteSellSingle), always one unit.
        bool canSell = transferable && (equipped || playerStock >= 1);

        var entries = new List<MenuEntry>
        {
            new(Labels.Preview, true, () => { if (StillHere()) item.ExecutePreviewItem(); }),
            new(words.Buy, canBuy, () => Buy(1)),
        };
        if (!equipped)
        {
            entries.Add(new MenuEntry(words.Buy + " x10", canBuy && otherStock >= 2, () => Buy(Math.Min(10, CurrentStock(logic, InventoryLogic.InventorySide.OtherInventory, element)))));
            entries.Add(new MenuEntry(words.BuyAll, canBuy, () => Buy(CurrentStock(logic, InventoryLogic.InventorySide.OtherInventory, element))));
        }
        entries.Add(new MenuEntry(words.Sell, canSell, () => Sell(1)));
        if (!equipped)
        {
            entries.Add(new MenuEntry(words.Sell + " x10", canSell && playerStock >= 2, () => Sell(Math.Min(10, CurrentStock(logic, InventoryLogic.InventorySide.PlayerInventory, element)))));
            entries.Add(new MenuEntry(words.SellAll, canSell, () => Sell(CurrentStock(logic, InventoryLogic.InventorySide.PlayerInventory, element))));
            entries.Add(new MenuEntry(Labels.Encyclopedia, true, () => { if (StillHere()) item.ExecuteConcept(); }));
        }

        object? savedTrade = TradeGoodConcept?.GetValue(item);
        object? savedItem = ItemConcept?.GetValue(item);
        TradeGoodConcept?.SetValue(item, null);
        ItemConcept?.SetValue(item, null);

        return new MenuRequest(Name, entries)
        {
            Target = item,
            IsStillValid = StillHere,
            // The concept fields go back before a row action runs (the host closes first), so the Encyclopedia row works.
            OnClosed = () =>
            {
                TradeGoodConcept?.SetValue(item, savedTrade);
                ItemConcept?.SetValue(item, savedItem);
            },
        };
    }

    /// <summary>
    /// The last-drawn visible item widget whose rectangle contains the cursor, ignoring the tooltip subtree (the same
    /// order Gauntlet hit-tests in: later siblings are on top).
    /// </summary>
    private static SPItemVM? ItemUnderCursor(WidgetProbe probe)
    {
        var events = probe.Layer.UIContext?.EventManager;
        TaleWorlds.GauntletUI.BaseTypes.Widget? root = probe.Layer.UIContext?.Root;
        if (events == null || root == null)
            return null;
        var mouse = events.MousePosition;
        SPItemVM? found = null;

        void Visit(TaleWorlds.GauntletUI.BaseTypes.Widget w)
        {
            if (!w.IsVisible || w.Id is "InventoryTooltip" or "TargetItemTooltip")
                return;
            var pos = w.GlobalPosition;
            var size = w.Size;
            bool inside = mouse.X >= pos.X && mouse.Y >= pos.Y && mouse.X <= pos.X + size.X && mouse.Y <= pos.Y + size.Y;
            if (inside && size.X > 1 && size.Y > 1 && BoundViewModel.Find<SPItemVM>(w, 1) is { } vm
                && !string.IsNullOrEmpty(vm.StringId))
                found = vm;
            for (int i = 0; i < w.ChildCount; i++)
                Visit(w.GetChild(i));
        }

        Visit(root);
        return found;
    }

    private static bool IsInsideTooltip(TaleWorlds.GauntletUI.BaseTypes.Widget? w)
    {
        for (int depth = 0; w != null && depth < 24; w = w.ParentWidget, depth++)
            if (w.Id is "InventoryTooltip" or "TargetItemTooltip")
                return true;
        return false;
    }

    /// <summary>Read the stock again at click time: the amount may have changed while the menu was open.</summary>
    private static int CurrentStock(InventoryLogic logic, InventoryLogic.InventorySide side, EquipmentElement element) =>
        logic.FindItemFromSide(side, element)?.Amount ?? 0;

    /// <summary>Vanilla's per-mode words (SPItemVM.UpdateHintTexts, SPInventoryVM.SetBuyAllHint/SetSellAllHint).</summary>
    private readonly struct InventoryWords
    {
        private InventoryWords(string buy, string sell, string buyAll, string sellAll)
        {
            Buy = buy;
            Sell = sell;
            BuyAll = buyAll;
            SellAll = sellAll;
        }

        public string Buy { get; }
        public string Sell { get; }
        public string BuyAll { get; }
        public string SellAll { get; }

        public static InventoryWords For(InventoryScreenHelper.InventoryMode mode) => mode switch
        {
            InventoryScreenHelper.InventoryMode.Trade => new InventoryWords(
                Text("str_inventory_buy", "Buy"), Text("str_inventory_sell", "Sell"),
                Text("str_inventory_buy_all", "Buy All"), Text("str_inventory_sell_all", "Sell All")),
            InventoryScreenHelper.InventoryMode.Warehouse => new InventoryWords(
                Text("str_inventory_buy", "Buy"), Text("str_inventory_sell", "Sell"),
                Text("str_inventory_take_all", "Take All"), Text("str_inventory_sell_all", "Sell All")),
            InventoryScreenHelper.InventoryMode.Loot or InventoryScreenHelper.InventoryMode.Stash => new InventoryWords(
                Text("str_take", "Take"), Text("str_give", "Give"),
                Text("str_inventory_take_all", "Take All"), Text("str_inventory_give_all", "Give All")),
            _ => new InventoryWords(
                Text("str_take", "Take"), Text("str_inventory_discard", "Discard"),
                Text("str_inventory_take_all", "Take All"), Text("str_inventory_discard_all", "Discard All")),
        };

        private static string Text(string id, string fallback)
        {
            try
            {
                string s = GameTexts.FindText(id)?.ToString() ?? "";
                return string.IsNullOrEmpty(s) || s.StartsWith("ERROR", StringComparison.Ordinal) ? fallback : s;
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }
}
