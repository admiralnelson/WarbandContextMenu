using Helpers;
using SandBox.View.Map;
using SandBox.ViewModelCollection.Nameplate;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.ViewModelCollection;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace WarbandContextMenu;

/// <summary>
/// Builds the campaign-map menus and runs their orders through the same public calls vanilla's map clicks use
/// (MapScreen.HandleLeftMouseButtonClick, MobilePartyVisual/SettlementVisual.OnMapClick, MapState.ProcessTravel):
/// <list type="bullet">
/// <item>Party: Follow (vanilla Alt+click, an escort order that persists), Go to here (vanilla click: approach and
/// meet the party), and Open in encyclopedia for a hero-led party.</item>
/// <item>Settlement: Go to here (travel and enter), Mark / Unmark location (vanilla tracker, saved with the game),
/// Open in encyclopedia.</item>
/// <item>Terrain: Go to here.</item>
/// </list>
/// Rows are greyed with the vanilla rules and checked again at click time, because the campaign keeps running while
/// the menu is open.
/// </summary>
internal static class MapMenuActions
{
    public static MenuRequest? ForParty(MobileParty? party, string surface)
    {
        if (party == null || party.IsMainParty || !party.IsActive || !party.IsVisible)
            return null;

        bool following = MobileParty.MainParty?.DefaultBehavior == AiBehavior.EscortParty
                         && MobileParty.MainParty.TargetParty == party;
        var entries = new List<MenuEntry>
        {
            following
                ? new MenuEntry(Labels.StopFollowing, true, StopFollowing)
                : new MenuEntry(Labels.Follow, CanReachParty(party, out _), () => OrderParty(party, follow: true)),
            new(Labels.GoToHere, CanReachParty(party, out _), () => OrderParty(party, follow: false)),
        };

        Hero? leader = party.LeaderHero;
        if (leader != null && HasEncyclopediaPage(leader))
            entries.Add(new MenuEntry(Labels.OpenInEncyclopedia, true, () => OpenEncyclopedia(leader.EncyclopediaLink)));

        return new MenuRequest(surface, entries)
        {
            Target = party,
            IsStillValid = () => party.IsActive && MapStillUsable(),
        };
    }

    public static MenuRequest? ForSettlement(Settlement? settlement, SettlementNameplateVM? nameplate, string surface)
    {
        if (settlement == null)
            return null;
        bool tracked = Campaign.Current.VisualTrackerManager.CheckTracked(settlement);
        var entries = new List<MenuEntry>
        {
            new(Labels.GoToHere, CanReachSettlement(settlement, out _, out _), () => OrderSettlement(settlement)),
            new(tracked ? Labels.UnmarkLocation : Labels.MarkLocation, true, () => ToggleTrack(settlement, nameplate)),
        };
        if (settlement.IsFortification || settlement.IsVillage) // the only settlement types with a page
            entries.Add(new MenuEntry(Labels.OpenInEncyclopedia, true, () => OpenEncyclopedia(settlement.EncyclopediaLink)));

        return new MenuRequest(surface, entries)
        {
            Target = settlement,
            IsStillValid = MapStillUsable,
        };
    }

    public static MenuRequest ForTerrain(CampaignVec2 point, bool faceValid)
    {
        bool canGo = Gate(faceValid, "no navigation face under the cursor") && CanReachPoint(point);
        var entries = new List<MenuEntry>
        {
            new(Labels.GoToHere, canGo, () => OrderPoint(point)),
        };
        return new MenuRequest("map-terrain", entries)
        {
            Target = point,
            IsStillValid = MapStillUsable,
        };
    }

    // ---------------------------------------------------------------- gates

    private static bool MapStillUsable()
    {
        MapScreen? map = MapScreen.Instance;
        return Campaign.Current != null && map != null && ReferenceEquals(TaleWorlds.ScreenSystem.ScreenManager.TopScreen, map)
               && !map.IsInMenu;
    }

    /// <summary>Why the last move row was greyed ("" when it was enabled); for the log and the in-game tests.</summary>
    internal static string LastGate { get; private set; } = "";

    private static bool Gate(bool ok, string reason)
    {
        if (!ok)
            LastGate = reason;
        return ok;
    }

    /// <summary>The gates every vanilla map order passes (MapScreen.cs:1581-1639, CampaignUIHelper.cs:2143).</summary>
    private static bool CanGiveOrders()
    {
        LastGate = "";
        MapScreen? map = MapScreen.Instance;
        if (!Gate(Campaign.Current != null && map != null && MobileParty.MainParty != null && map.MapState != null, "no map"))
            return false;
        if (!Gate(!map!.MapState!.AtMenu, "at menu") || !Gate(PartyBase.MainParty.MapEvent == null, "in map event"))
            return false;
        if (!Gate(map.MapCameraView == null || map.MapCameraView.ProcessCameraInput, "camera input off"))
            return false;
        bool ok = CampaignUIHelper.GetMapScreenActionIsEnabledWithReason(out TextObject? reason);
        return Gate(ok, "map action disabled: " + reason?.ToString());
    }

    private static bool PathExists(CampaignVec2 target)
    {
        try
        {
            int to = target.Face.FaceIndex;
            int from = MobileParty.MainParty.CurrentNavigationFace.FaceIndex;
            return MapScreen.Instance!.MapScene.DoesPathExistBetweenFaces(to, from, false);
        }
        catch (Exception)
        {
            return true; // let the vanilla order decide
        }
    }

    private static bool CanReachParty(MobileParty party, out MobileParty.NavigationType nav)
    {
        nav = default;
        return CanGiveOrders()
               && party.IsCurrentlyAtSea == MobileParty.MainParty.IsCurrentlyAtSea
               && NavigationHelper.CanPlayerNavigateToPosition(party.Position, out nav)
               && PathExists(party.Position);
    }

    private static bool CanReachSettlement(Settlement settlement, out MobileParty.NavigationType nav, out bool port)
    {
        nav = default;
        port = false;
        if (!CanGiveOrders() || !settlement.IsVisible)
            return false;
        NavigationHelper.GetInteractionDataForMainParty(settlement, out bool canNavigate, out nav, out port);
        return canNavigate && PathExists(port ? settlement.PortPosition : settlement.GatePosition);
    }

    private static bool CanReachPoint(CampaignVec2 point) =>
        CanGiveOrders()
        && Gate(!MobileParty.MainParty.IsInNavalAutoTravel, "naval auto travel")
        && Gate(NavigationHelper.CanPlayerNavigateToPosition(point, out _),
            $"cannot navigate to {point.X:0.##},{point.Y:0.##} (land {point.IsOnLand}, face {point.Face.FaceIndex})");

    // ---------------------------------------------------------------- orders

    private static void OrderParty(MobileParty party, bool follow)
    {
        if (!party.IsActive || !party.IsVisible || !CanReachParty(party, out MobileParty.NavigationType nav))
            return;
        if (follow)
            MobileParty.MainParty.SetMoveEscortParty(party, nav, false);
        else
            MobileParty.MainParty.SetMoveEngageParty(party, nav);
        AfterOrder();
    }

    private static void StopFollowing()
    {
        if (MobileParty.MainParty?.DefaultBehavior == AiBehavior.EscortParty)
            MobileParty.MainParty.SetMoveModeHold();
    }

    private static void OrderSettlement(Settlement settlement)
    {
        if (!CanReachSettlement(settlement, out MobileParty.NavigationType nav, out bool port))
            return;
        MobileParty.MainParty.SetMoveGoToSettlement(settlement, nav, port);
        AfterOrder();
    }

    private static void OrderPoint(CampaignVec2 point)
    {
        if (!CanReachPoint(point))
            return;
        MapScreen.Instance!.MapState.ProcessTravel(point); // handles embark / disembark like a vanilla click
        AfterOrder();
    }

    /// <summary>
    /// What vanilla does after a map click (MapScreen.HandleClickTimeChange, private): clear the no-path flag and let
    /// time run. With the default double-click option (0) a single click always returns to normal speed; with the
    /// other options fast-forward is kept.
    /// </summary>
    private static void AfterOrder()
    {
        MobileParty.MainParty.ForceAiNoPathMode = false;
        Campaign campaign = Campaign.Current;
        if (BannerlordConfig.MapDoubleClickBehavior == 0
            || campaign.TimeControlMode != CampaignTimeControlMode.StoppableFastForward)
            campaign.TimeControlMode = CampaignTimeControlMode.StoppablePlay;
    }

    private static void ToggleTrack(Settlement settlement, SettlementNameplateVM? nameplate)
    {
        if (nameplate != null)
        {
            nameplate.ExecuteTrack(); // also keeps the nameplate's own "tracked manually" flag in step
            return;
        }
        VisualTrackerManager tracker = Campaign.Current.VisualTrackerManager;
        if (tracker.CheckTracked(settlement))
            tracker.RemoveTrackedObject(settlement);
        else
            tracker.RegisterObject(settlement);
    }

    // ---------------------------------------------------------------- encyclopedia

    private static bool HasEncyclopediaPage(Hero hero)
    {
        try
        {
            return Campaign.Current.EncyclopediaManager.GetPageOf(typeof(Hero)).IsValidEncyclopediaItem(hero);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void OpenEncyclopedia(string? link)
    {
        if (!string.IsNullOrEmpty(link))
            Campaign.Current.EncyclopediaManager.GoToLink(link);
    }
}
