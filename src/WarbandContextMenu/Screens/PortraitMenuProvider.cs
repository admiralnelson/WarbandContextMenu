using SandBox.View.Map;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Issues;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Locations;
using TaleWorlds.CampaignSystem.ViewModelCollection;
using TaleWorlds.CampaignSystem.ViewModelCollection.GameMenu.Events;
using TaleWorlds.CampaignSystem.ViewModelCollection.GameMenu.Overlay;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace WarbandContextMenu;

/// <summary>
/// Character portraits in the game-menu overlays: the strip at the top right of a town / castle / village menu, and
/// the army and encounter overlays that use the same portrait. A hero gets Talk / Visit / Open in encyclopedia / one
/// row per related quest; a party or settlement portrait gets Open in encyclopedia.
///
/// Left-click stays vanilla (its popup has Conversation, Quick conversation, Join army, ...). Right-click used to open
/// the encyclopedia directly; that is now the "Open in encyclopedia" row.
/// </summary>
internal sealed class PortraitMenuProvider : WidgetMenuProvider
{
    // Ids SettlementAccessModel.CanMainHeroAccessLocation understands; anything else hits a FailedAssert there.
    private static readonly HashSet<string> AccessCheckedLocations = new(StringComparer.Ordinal)
    {
        "center", "arena", "tavern", "lordshall", "prison", "house_1", "house_2", "house_3", "port",
    };

    public override string Name => "portrait";

    public override bool IsEnabled(ContextMenuConfig config) => config.PortraitsEnabled;

    public override MenuRequest? TryCreate(WidgetProbe probe, ContextMenuConfig config)
    {
        if (Campaign.Current == null || MapScreen.Instance == null || !ReferenceEquals(probe.Screen, MapScreen.Instance)
            || MapScreen.Instance.IsOverlayContextMenuEnabled)
            return null;
        GameMenuPartyItemVM? vm = BoundViewModel.Find<GameMenuPartyItemVM>(probe.Hovered);
        if (vm == null)
            return null;

        Hero? hero = vm.Character?.IsHero == true ? vm.Character.HeroObject : null;
        var entries = new List<MenuEntry>();
        if (hero != null && hero != Hero.MainHero)
        {
            entries.Add(new MenuEntry(Labels.Talk, CanTalk(hero), () => Talk(vm, hero)));
            Location? location = VisitLocation(hero, out bool canVisit);
            entries.Add(new MenuEntry(Labels.Visit, canVisit, () => Visit(hero, location)));
        }
        entries.Add(new MenuEntry(Labels.OpenInEncyclopedia, vm.EncyclopediaCursorEffect == "RightClickLink",
            vm.ExecuteOpenEncyclopedia));
        if (hero != null)
            AddQuestRows(hero, entries);

        return new MenuRequest(Name, entries)
        {
            Target = vm,
            IsStillValid = () => MapScreen.Instance != null && !MapScreen.Instance.IsOverlayContextMenuEnabled
                                 && (hero == null || hero.IsAlive),
        };
    }

    private static bool InSettlementMenuContext() =>
        PlayerEncounter.Current != null || LocationComplex.Current != null || Campaign.Current.CurrentMenuContext != null;

    private static bool CanTalk(Hero hero)
    {
        if (hero.IsPrisoner || !hero.IsAlive || !InSettlementMenuContext())
            return false;
        if (Game.Current?.GameStateManager?.ActiveState is not MapState)
            return false; // ConversationManager.OpenMapConversation casts ActiveState to MapState without a check
        bool allowed = true;
        // Same permission hook vanilla raises before its Quick conversation row (story / naval tutorials veto it).
        Game.Current.EventManager.TriggerEvent(new SettlementOverylayQuickTalkPermissionEvent(hero,
            (ok, _) => allowed &= ok));
        return allowed;
    }

    /// <summary>Vanilla Quick conversation (GameMenuOverlay.ExecuteTroopAction): talk on the map, no scene load.</summary>
    private static void Talk(GameMenuPartyItemVM vm, Hero hero)
    {
        if (!CanTalk(hero) || vm.Character == null)
            return;
        CampaignMapConversation.OpenConversation(
            new ConversationCharacterData(CharacterObject.PlayerCharacter, null, false, false, false, true),
            new ConversationCharacterData(vm.Character, null, false, false, false, true));
    }

    /// <summary>
    /// The location the hero is in, the way vanilla's Conversation row finds it (alleys map to the town centre), plus
    /// whether the player may walk in without a menu step (bribe, closed arena, village outside the centre).
    /// </summary>
    private static Location? VisitLocation(Hero hero, out bool canVisit)
    {
        canVisit = false;
        if (hero.IsPrisoner || !hero.IsAlive || PlayerEncounter.LocationEncounter == null)
            return null;
        LocationComplex? complex = LocationComplex.Current;
        Location? location = complex?.GetLocationOfCharacter(hero);
        if (location == null)
            return null;
        if (location.StringId == "alley")
            location = complex!.GetLocationWithId("center");
        if (location == null)
            return null;

        Settlement? settlement = Settlement.CurrentSettlement ?? PlayerEncounter.LocationEncounter.Settlement;
        if (settlement == null)
            return null;
        if (settlement.IsVillage)
        {
            canVisit = location.StringId == "village_center";
            return location;
        }
        if (AccessCheckedLocations.Contains(location.StringId))
        {
            canVisit = Campaign.Current.Models.SettlementAccessModel.CanMainHeroAccessLocation(
                settlement, location.StringId, out bool disabled, out TextObject _) && !disabled;
            return location;
        }
        canVisit = true; // other indoor locations: vanilla's own Conversation row enters them without a check
        return location;
    }

    /// <summary>Open the location's scene with the player at its normal spawn point (no forced conversation).</summary>
    private static void Visit(Hero hero, Location? location)
    {
        if (location == null || PlayerEncounter.LocationEncounter == null || !hero.IsAlive)
            return;
        PlayerEncounter.LocationEncounter.CreateAndOpenMissionController(location, null, null, null);
    }

    private static void AddQuestRows(Hero hero, List<MenuEntry> entries)
    {
        var quests = new List<QuestBase>();
        foreach (QuestBase q in CampaignUIHelper.GetQuestsRelatedToHero(hero))
            if (q != null && !quests.Contains(q))
                quests.Add(q);
        IssueBase? issue = hero.Issue;
        if (issue?.IssueQuest != null && !quests.Contains(issue.IssueQuest))
            quests.Add(issue.IssueQuest);

        bool canOpen = CanOpenQuestLog();
        if (quests.Count == 1)
        {
            QuestBase q = quests[0];
            entries.Add(new MenuEntry(Labels.OpenRelatedQuest, canOpen, () => OpenQuest(q)));
        }
        else
        {
            foreach (QuestBase q in quests)
                entries.Add(new MenuEntry(Labels.QuestPrefix + Shorten(q.Title?.ToString() ?? "?", 26), canOpen,
                    () => OpenQuest(q)));
        }

        // An issue the player solves through a companion appears in the quest log as the issue itself.
        if (quests.Count == 0 && issue != null && issue.IsSolvingWithAlternative)
            entries.Add(new MenuEntry(Labels.OpenRelatedQuest, canOpen, () => OpenIssue(issue)));
    }

    private static bool CanOpenQuestLog()
    {
        INavigationHandler? nav = MapScreen.Instance?.NavigationHandler;
        return nav != null && nav.GetPermission(MapNavigationItemType.Quest).IsAuthorized;
    }

    private static void OpenQuest(QuestBase quest) => MapScreen.Instance?.NavigationHandler?.OpenQuests(quest);

    private static void OpenIssue(IssueBase issue) => MapScreen.Instance?.NavigationHandler?.OpenQuests(issue);

    private static string Shorten(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 1) + "…";
}
