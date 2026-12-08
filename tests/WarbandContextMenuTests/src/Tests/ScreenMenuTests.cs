using System.IO;
using Helpers;
using SandBox.ViewModelCollection.SaveLoad;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.ViewModelCollection.GameMenu.Overlay;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade.ViewModelCollection.Inquiries;
using TaleWorlds.ScreenSystem;
using WarbandContextMenu;
using WarbandContextMenuTests.Driver;
using WarbandContextMenuTests.Runner;
using static WarbandContextMenuTests.Tests.MenuKit;

namespace WarbandContextMenuTests.Tests;

internal static class TownKit
{
    public static Settlement NearestTown()
    {
        CampaignVec2 me = MobileParty.MainParty.Position;
        return Settlement.All.Where(s => s.IsTown).OrderBy(s => s.GatePosition.DistanceSquared(me)).First();
    }

    /// <summary>Puts the main party at the town gate and opens the town menu, like arriving there.</summary>
    public static IEnumerable<Step> EnterTown(RunContext ctx, Func<Settlement> town)
    {
        yield return Step.Once("enter_town", () =>
        {
            Settlement s = town();
            if (MobileParty.MainParty.CurrentSettlement == s)
                return;
            MobileParty.MainParty.SetMoveModeHold();
            MobileParty.MainParty.Position = s.GatePosition;
            EncounterManager.StartSettlementEncounter(MobileParty.MainParty, s);
            ctx.Info("town", s.StringId, ("name", s.Name?.ToString()));
        });
        yield return WaitFor("in_town_menu", () => MobileParty.MainParty.CurrentSettlement == town() && Map.IsInMenu, 20);
        yield return InputDriver.Act("settle", () => { }, 1.0);
    }
}

/// <summary>
/// Settlement overlay portraits: right-click a hero portrait (vanilla right-click opens the encyclopedia) opens our
/// menu instead, with Talk / Visit / Open in encyclopedia; Escape closes only our menu; Open in encyclopedia works;
/// Talk starts the map conversation.
/// </summary>
internal sealed class TownPortraitTest : CampaignTest
{
    public override string Name => "town_portraits";
    public override double TimeoutSeconds => 180;

    private Settlement? _town;
    private Widget? _portrait;
    private Hero? _hero;

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        yield return Reset();
        yield return Step.Once("pick_town", () => _town = TownKit.NearestTown());
        foreach (Step s in TownKit.EnterTown(ctx, () => _town!))
            yield return s;
        yield return WaitFor("find_portrait", () =>
        {
            foreach (GauntletLayer layer in LayersOf(Map))
                foreach (Widget w in Walk(layer))
                {
                    if (w is not ButtonWidget || !Usable(w))
                        continue;
                    GameMenuPartyItemVM? vm = BoundViewModel.Find<GameMenuPartyItemVM>(w);
                    Hero? hero = vm?.Character?.IsHero == true ? vm.Character.HeroObject : null;
                    if (hero != null && hero != Hero.MainHero && !hero.IsPrisoner)
                    {
                        _portrait = w;
                        _hero = hero;
                        return true;
                    }
                }
            return false;
        }, 15);
        yield return Step.Once("portrait_info", () => ctx.Info("hero", _hero!.StringId, ("name", _hero.Name?.ToString())));

        foreach (Step s in OpenOnPortrait("open1"))
            yield return s;
        yield return ExpectOpen(ctx, "portrait_menu", "portrait", Labels.Talk, Labels.Visit, Labels.OpenInEncyclopedia);
        yield return Step.Once("vanilla_suppressed", () =>
        {
            ctx.True("encyclopedia_not_opened_by_right_click", !Map.EncyclopediaScreenManager.IsEncyclopediaOpen);
            ctx.True("vanilla_popup_not_opened", !Map.IsOverlayContextMenuEnabled);
            ctx.True("talk_enabled", RowEnabled(Labels.Talk));
            ctx.Info("visit_enabled", RowEnabled(Labels.Visit));
        });
        foreach (Step s in InputDriver.Key("escape", InputDriver.VkEscape, 0.6))
            yield return s;
        yield return Step.Once("escape_closed_menu_only", () =>
        {
            ctx.True("escape_closes_menu", !Host.IsOpen);
            ctx.True("still_in_town_menu", Map.IsInMenu && MobileParty.MainParty.CurrentSettlement == _town);
        });

        foreach (Step s in OpenOnPortrait("open2"))
            yield return s;
        yield return ExpectOpen(ctx, "portrait_menu2", "portrait", Labels.OpenInEncyclopedia);
        foreach (Step s in ClickRow(ctx, Labels.OpenInEncyclopedia, 1.0))
            yield return s;
        yield return WaitFor("encyclopedia_open", () => Map.EncyclopediaScreenManager.IsEncyclopediaOpen, 10);
        yield return InputDriver.Act("close_encyclopedia", () => Map.EncyclopediaScreenManager.CloseEncyclopedia(), 1.0);
        yield return WaitFor("encyclopedia_closed", () => !Map.EncyclopediaScreenManager.IsEncyclopediaOpen, 10);

        foreach (Step s in OpenOnPortrait("open3"))
            yield return s;
        yield return ExpectOpen(ctx, "portrait_menu3", "portrait", Labels.Talk);
        foreach (Step s in ClickRow(ctx, Labels.Talk, 1.0))
            yield return s;
        yield return WaitFor("conversation_started", () => Campaign.Current.ConversationManager.IsConversationInProgress, 15);
        yield return Step.Once("conversation_ok", () => ctx.True("talk_starts_conversation", true));
        yield return InputDriver.Act("end_conversation", () => Campaign.Current.ConversationManager.EndConversation(), 1.5);
        yield return WaitFor("conversation_ended", () => !Campaign.Current.ConversationManager.IsConversationInProgress, 15);
        yield return InputDriver.Act("settle", () => { }, 1.0);
    }

    private IEnumerable<Step> OpenOnPortrait(string name)
    {
        yield return Reset(name + ":reset");
        foreach (Step s in InputDriver.MoveTo(name, () => InputDriver.ScreenOfWidget(_portrait!)))
            yield return s;
        foreach (Step s in InputDriver.RightClick(name, 0.8))
            yield return s;
    }
}

/// <summary>
/// Trade screen in the town: right-click a merchant row (vanilla right-click opens the concept page) opens our menu;
/// Buy / Sell / Buy x10 / Sell all move the right amounts; Escape closes only the menu (the trade screen stays open);
/// an equipped item gets Preview / Buy / Sell. All transactions are reset at the end.
/// </summary>
internal sealed class InventoryTradeTest : CampaignTest, ITestCleanup
{
    /// <summary>Always leave the trade screen with every transaction undone, whatever state the test stopped in.</summary>
    public IEnumerable<Step> CreateCleanupSteps(RunContext ctx)
    {
        yield return Step.Once("close_inventory", () =>
        {
            InputDriver.ReleaseAll();
            ContextMenuHost.Instance?.Close();
            if (Layer("InventoryScreen") != null)
                Screen?.ExecuteResetAndCompleteTranstactionsWithoutInquiry();
        });
        yield return WaitFor("inventory_gone", () => Layer("InventoryScreen") == null, 15);
    }

    public override string Name => "inventory_trade";
    public override double TimeoutSeconds => 240;

    private Settlement? _town;
    private Widget? _row;
    private SPItemVM? _item;
    private EquipmentElement _element;
    private int _playerBefore, _otherBefore;
    private ScreenBase? _inventoryScreen;

    private static InventoryLogic Logic =>
        (GameStateManager.Current?.ActiveState as InventoryState)?.InventoryLogic
        ?? throw new InvalidOperationException("not in the inventory");

    private int Player => Logic.FindItemFromSide(InventoryLogic.InventorySide.PlayerInventory, _element)?.Amount ?? 0;
    private int Other => Logic.FindItemFromSide(InventoryLogic.InventorySide.OtherInventory, _element)?.Amount ?? 0;

    private static SPInventoryVM? Screen =>
        Layer("InventoryScreen")?.GetMovieIdentifier("Inventory")?.DataSource as SPInventoryVM;

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        yield return Reset();
        yield return Step.Once("pick_town", () => _town = TownKit.NearestTown());
        foreach (Step s in TownKit.EnterTown(ctx, () => _town!))
            yield return s;
        yield return Step.Once("open_trade", () =>
            InventoryScreenHelper.OpenScreenAsTrade(_town!.ItemRoster, _town.Town));
        yield return WaitFor("inventory_ready", () => Screen != null && Layer("InventoryScreen") != null, 20);
        yield return InputDriver.Act("settle", () => _inventoryScreen = ScreenManager.TopScreen, 1.5);
        int seen = 0, seenLeft = 0;
        yield return new Step("find_row", () =>
        {
            GauntletLayer layer = Layer("InventoryScreen")!;
            seen = seenLeft = 0;
            Widget? best = null;
            SPItemVM? bestVm = null;
            foreach (Widget w in Walk(layer))
            {
                SPItemVM? vm = DirectVm<SPItemVM>(w);
                if (vm == null)
                    continue;
                seen++;
                if (vm.InventorySide != InventoryLogic.InventorySide.OtherInventory || !vm.IsTransferable || !Usable(w))
                    continue;
                seenLeft++;
                if (vm.ItemCount >= 3 && (bestVm == null || vm.ItemCount > bestVm.ItemCount))
                {
                    best = w;
                    bestVm = vm;
                }
            }
            if (best == null)
                return StepResult.Continue;
            _row = best;
            _item = bestVm;
            _element = bestVm!.ItemRosterElement.EquipmentElement;
            return StepResult.Done;
        }, 10);
        yield return Step.Once("rows_seen", () => ctx.Info("rows_seen", seen, ("left_usable", seenLeft)));
        yield return Step.Once("stock_before", () =>
        {
            _playerBefore = Player;
            _otherBefore = Other;
            ctx.Info("item", _item!.StringId, ("player", _playerBefore), ("other", _otherBefore));
        });

        // Buy one
        foreach (Step s in OpenOnRow("buy"))
            yield return s;
        yield return Step.Once("menu_rows", () =>
        {
            ContextMenuHost host = Host;
            ctx.Equal("surface", "inventory", host.LastRequest?.Surface);
            ctx.Equal("row_count", 8, host.LastRequest?.Entries.Count ?? 0,
                ("rows", host.LastRequest?.Entries.Select(e => e.Label).ToArray()));
            ctx.True("screen_unchanged_after_right_click", ReferenceEquals(ScreenManager.TopScreen, _inventoryScreen));
        });
        foreach (Step s in ClickRowAt(ctx, 1)) // Buy
            yield return s;
        int expected = 0;
        yield return Step.Once("bought_one", () =>
        {
            ctx.Equal("buy_one", _playerBefore + 1, Player);
            expected = Player + Math.Min(10, Other); // what Buy x10 must give
        });

        // Buy x10 (needs at least 2 left on the merchant's side to be enabled)
        foreach (Step s in OpenOnRow("buy10"))
            yield return s;
        foreach (Step s in ClickRowAt(ctx, 2)) // Buy x10
            yield return s;
        yield return Step.Once("bought_ten", () =>
        {
            ctx.Equal("buy_ten", expected, Player);
            expected = Player - 1;
        });

        // Sell one
        foreach (Step s in OpenOnRow("sell", InventoryLogic.InventorySide.PlayerInventory))
            yield return s;
        foreach (Step s in ClickRowAt(ctx, 4)) // Sell
            yield return s;
        yield return Step.Once("sold_one", () => ctx.Equal("sell_one", expected, Player));

        // Sell all
        foreach (Step s in OpenOnRow("sellall", InventoryLogic.InventorySide.PlayerInventory))
            yield return s;
        foreach (Step s in ClickRowAt(ctx, 6)) // Sell all
            yield return s;
        yield return Step.Once("sold_all", () =>
        {
            ctx.Equal("sell_all_player", 0, Player);
            ctx.Equal("sell_all_other", _otherBefore + _playerBefore, Other);
        });

        // Escape closes only the menu (on any visible merchant row: the test item may have scrolled out of view)
        yield return Step.Once("pick_any_row", () =>
        {
            SPItemVM? any = Walk(Layer("InventoryScreen")!)
                .Where(Usable).Select(DirectVm<SPItemVM>)
                .FirstOrDefault(vm => vm != null && vm.InventorySide == InventoryLogic.InventorySide.OtherInventory);
            if (any == null)
                throw new InvalidOperationException("no visible merchant row for the Escape check");
            _element = any.ItemRosterElement.EquipmentElement;
        });
        foreach (Step s in OpenOnRow("escape"))
            yield return s;
        foreach (Step s in InputDriver.Key("escape", InputDriver.VkEscape, 0.8))
            yield return s;
        yield return Step.Once("escape_menu_only", () =>
        {
            ctx.True("escape_closes_menu", !Host.IsOpen);
            ctx.True("trade_screen_still_open", ReferenceEquals(ScreenManager.TopScreen, _inventoryScreen));
        });

        // Equipped item
        Widget? slot = null;
        yield return new Step("find_equipped", () =>
        {
            GauntletLayer layer = Layer("InventoryScreen")!;
            slot = Walk(layer).FirstOrDefault(w =>
                DirectVm<SPItemVM>(w) is { } vm && !string.IsNullOrEmpty(vm.StringId) && Usable(w)
                && vm.InventorySide is InventoryLogic.InventorySide.BattleEquipment
                    or InventoryLogic.InventorySide.CivilianEquipment);
            if (slot == null)
                ctx.Info("equipped_item", "none visible");
            return StepResult.Done;
        });
        foreach (Step s in EquippedSteps(ctx, () => slot))
            yield return s;

        yield return Step.Once("reset_and_close", () =>
        {
            Host.Close();
            Screen?.ExecuteResetAndCompleteTranstactionsWithoutInquiry();
        });
        yield return WaitFor("inventory_closed", () => Layer("InventoryScreen") == null, 15);
        yield return InputDriver.Act("settle_after", () => { }, 1.0);
    }

    private IEnumerable<Step> EquippedSteps(RunContext ctx, Func<Widget?> slot)
    {
        yield return Reset("equipped:reset");
        yield return InputDriver.Act("equipped:move", () =>
        {
            Widget? w = slot();
            if (w != null)
                InputDriver.SetCursor(InputDriver.ScreenOfWidget(w));
        }, 0.35);
        yield return InputDriver.Act("equipped:rdown", () => { if (slot() != null) InputDriver.PressRight(true); }, 0.06);
        yield return InputDriver.Act("equipped:rup", () => { if (slot() != null) InputDriver.PressRight(false); }, 0.8);
        yield return Step.Once("equipped:check", () =>
        {
            if (slot() == null)
                return;
            Widget s = slot()!;
            Widget? hovered = Layer("InventoryScreen")?.UIContext?.EventManager?.HoveredWidget;
            SPItemVM? viaHover = BoundViewModel.Find<SPItemVM>(hovered);
            string chain = "";
            for (Widget? w = hovered; w != null && chain.Length < 600; w = w.ParentWidget)
                chain += w.GetType().Name + "#" + w.Id + " > ";
            ctx.Info("equipped_diag", DirectVm<SPItemVM>(s)?.StringId,
                ("slot", s.GetType().Name + "#" + s.Id), ("slot_screen", InputDriver.ScreenOfWidget(s).ToString()),
                ("hovered_chain", chain), ("vm_via_hover", viaHover?.StringId),
                ("vm_side", viaHover?.InventorySide.ToString()), ("open_count", Host.OpenCount));
            ctx.Equal("equipped_surface", "inventory", Host.LastRequest?.Surface);
            ctx.Equal("equipped_rows", 3, Host.IsOpen ? Host.LastRequest!.Entries.Count : 0,
                ("rows", Host.LastRequest?.Entries.Select(e => e.Label).ToArray()));
            Host.Close();
        });
    }

    /// <summary>
    /// Right-clicks the row of the test item, found again now: after a transfer the row may have moved, or exist only
    /// on the other list. Buy rows use the merchant's list while it still has the item, Sell rows the player's list.
    /// </summary>
    private IEnumerable<Step> OpenOnRow(string name, InventoryLogic.InventorySide prefer = InventoryLogic.InventorySide.OtherInventory)
    {
        yield return Reset(name + ":reset");
        yield return WaitFor(name + ":find", () =>
        {
            GauntletLayer layer = Layer("InventoryScreen")!;
            Widget? hit = null;
            foreach (Widget w in Walk(layer))
            {
                SPItemVM? vm = DirectVm<SPItemVM>(w);
                if (vm == null || !Usable(w) || !vm.ItemRosterElement.EquipmentElement.IsEqualTo(_element))
                    continue;
                if (vm.InventorySide == prefer)
                {
                    hit = w;
                    break;
                }
                if (vm.InventorySide is InventoryLogic.InventorySide.OtherInventory or InventoryLogic.InventorySide.PlayerInventory)
                    hit ??= w;
            }
            _row = hit;
            return hit != null;
        }, 5);
        foreach (Step s in InputDriver.MoveTo(name, () => InputDriver.ScreenOfWidget(_row!)))
            yield return s;
        foreach (Step s in InputDriver.RightClick(name, 0.8))
            yield return s;
        yield return new Step(name + ":open", () => Host.IsOpen && Host.LastRequest?.Surface == "inventory"
            ? StepResult.Done
            : StepResult.Fail("inventory menu did not open"), 5);
    }

    private static IEnumerable<Step> ClickRowAt(RunContext ctx, int index)
    {
        string label = "";
        yield return new Step("row_label", () =>
        {
            var entries = Host.LastRequest!.Entries;
            if (index >= entries.Count)
                return StepResult.Fail($"row {index} missing");
            label = entries[index].Label;
            return entries[index].Enabled ? StepResult.Done : StepResult.Fail($"row \"{label}\" is disabled");
        });
        yield return new Step("rows_built", () => Host.RowButtons().Count > index ? StepResult.Done : StepResult.Continue, 5);
        foreach (Step s in InputDriver.MoveTo("row" + index, () => InputDriver.ScreenOfWidget(Host.RowButtons()[index]), 0.3))
            yield return s;
        foreach (Step s in InputDriver.LeftClick("row" + index, 0.8))
            yield return s;
        yield return Step.Once("row_closed" + index, () => ctx.True("row_closes_menu:" + index, !Host.IsOpen));
    }
}

/// <summary>
/// Save / load screen: the search box gets the text-box menu (Paste, Clear), and a save made by this run gets
/// Load / Delete / Open save folder; Delete with the vanilla confirmation removes the file. Only the save named
/// <c>wcm_test_&lt;run&gt;</c> is ever deleted.
/// </summary>
internal sealed class SaveLoadTest : CampaignTest, ITestCleanup
{
    public override string Name => "saveload_textbox_delete";
    public override double TimeoutSeconds => 240;

    private string _saveName = "";
    private string? _clipboardBefore;
    private EditableTextWidget? _search;
    private Widget? _row;

    private static SaveLoadVM? Vm => Layer("SaveLoadScreen")?.GetMovieIdentifier("SaveLoadScreen")?.DataSource as SaveLoadVM;

    private static bool Idle(SaveLoadVM? vm) =>
        vm != null && !vm.IsBusyWithAnAction && !vm.IsLoadingSaves && !vm.IsRefreshingSaves;

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        yield return Reset();
        // Saving runs from MapState's tick, so no other game state (inventory, conversation) may be on top.
        yield return WaitFor("map_state", () => GameStateManager.Current?.ActiveState is MapState
                                               && !Campaign.Current.ConversationManager.IsConversationInProgress, 20);
        yield return Step.Once("save", () =>
        {
            string run = Path.GetFileName(Path.GetDirectoryName(ctx.Job.Path)) ?? "run";
            _saveName = "wcm_test_" + run;
            Campaign.Current.SaveHandler.SaveAs(_saveName);
            ctx.Info("save_name", _saveName, ("file", SaveFile(_saveName)));
        });
        yield return WaitFor("saved", () => !Campaign.Current.SaveHandler.IsSaving && File.Exists(SaveFile(_saveName)), 90);
        yield return InputDriver.Act("save_settle", () => { }, 1.0);
        yield return Step.Once("open_saveload", () => Map.OpenSaveLoad(false));
        yield return WaitFor("saveload_ready", () => Idle(Vm), 60);
        yield return InputDriver.Act("settle", () => { }, 1.5);

        // Text box: Paste, then Clear.
        yield return WaitFor("find_search", () =>
        {
            _search = Walk(Layer("SaveLoadScreen")!).OfType<EditableTextWidget>().FirstOrDefault(Usable);
            return _search != null;
        }, 10);
        yield return Step.Once("set_clipboard", () =>
        {
            _clipboardBefore = Input.GetClipboardText();
            Input.SetClipboardText("wcmpaste");
        });
        foreach (Step s in InputDriver.MoveTo("search", () => InputDriver.ScreenOfWidget(_search!)))
            yield return s;
        foreach (Step s in InputDriver.RightClick("search", 0.6))
            yield return s;
        yield return ExpectOpen(ctx, "textbox_menu", "textbox", Labels.Cut, Labels.Copy, Labels.Paste, Labels.SelectAll, Labels.Clear);
        yield return Step.Once("paste_enabled", () => ctx.True("paste_enabled", RowEnabled(Labels.Paste)));
        foreach (Step s in ClickRow(ctx, Labels.Paste))
            yield return s;
        yield return Step.Once("pasted", () => ctx.True("paste_inserts_text", (_search!.RealText ?? "").Contains("wcmpaste"),
            ("text", _search.RealText)));
        foreach (Step s in InputDriver.MoveTo("search2", () => InputDriver.ScreenOfWidget(_search!)))
            yield return s;
        foreach (Step s in InputDriver.RightClick("search2", 0.6))
            yield return s;
        yield return ExpectOpen(ctx, "textbox_menu2", "textbox", Labels.Clear);
        foreach (Step s in ClickRow(ctx, Labels.Clear))
            yield return s;
        yield return Step.Once("cleared", () => ctx.True("clear_empties_box", string.IsNullOrEmpty(_search!.RealText),
            ("text", _search.RealText)));
        yield return InputDriver.Act("filter_settle", () => { }, 1.0);

        // Our save row.
        yield return WaitFor("find_row", () =>
        {
            _row = Walk(Layer("SaveLoadScreen")!).FirstOrDefault(w =>
                DirectVm<SavedGameVM>(w)?.Save?.Name == _saveName && w is ButtonWidget && Usable(w));
            return _row != null;
        }, 15);
        foreach (Step s in InputDriver.MoveTo("row", () => InputDriver.ScreenOfWidget(_row!)))
            yield return s;
        foreach (Step s in InputDriver.RightClick("row", 0.6))
            yield return s;
        yield return ExpectOpen(ctx, "save_menu", "saveload", Labels.Load, Labels.Delete, Labels.OpenSaveFolder);
        yield return Step.Once("target_is_our_save", () =>
            ctx.Equal("menu_save", _saveName, (Host.LastRequest?.Target as SavedGameVM)?.Save?.Name));
        foreach (Step s in ClickRow(ctx, Labels.Delete, 0.8))
            yield return s;
        yield return WaitFor("confirm_popup", () => Popup() != null, 10);
        yield return InputDriver.Act("confirm_delete", () => Popup()!.ExecuteAffirmativeAction(), 1.0);
        yield return WaitFor("save_deleted", () => !File.Exists(SaveFile(_saveName)), 15);
        yield return Step.Once("deleted", () => ctx.True("delete_removes_save", !File.Exists(SaveFile(_saveName))));
        yield return WaitFor("idle_again", () => Idle(Vm), 30);
        yield return Step.Once("close_saveload", () => Vm?.ExecuteDone());
        yield return WaitFor("back_on_map", () => Layer("SaveLoadScreen") == null, 15);
    }

    private static string SaveFile(string name) =>
        TaleWorlds.SaveSystem.FileDriver.GetSaveFilePath(name + ".sav").FileFullPath;

    private static SingleQueryPopUpVM? Popup() =>
        Layer("QueryManager")?.GetMovieIdentifier("SingleQueryPopup")?.DataSource as SingleQueryPopUpVM;

    public IEnumerable<Step> CreateCleanupSteps(RunContext ctx)
    {
        yield return Step.Once("cleanup", () =>
        {
            Host.Close();
            if (_clipboardBefore != null)
                Input.SetClipboardText(_clipboardBefore);
            if (_saveName.StartsWith("wcm_test_", StringComparison.Ordinal) && File.Exists(SaveFile(_saveName)))
                MBSaveLoad.DeleteSaveGame(_saveName);
            if (Layer("SaveLoadScreen") != null)
                Vm?.ExecuteDone();
        });
    }
}
