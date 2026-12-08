using System.Diagnostics;
using SandBox.View.Map;
using SandBox.View.Map.Visuals;
using SandBox.ViewModelCollection.Nameplate;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameState;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Engine;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.ScreenSystem;

namespace WarbandContextMenu;

/// <summary>The 3D campaign-map menu, kept behind an interface so the host never loads SandBox types directly.</summary>
internal interface IMapMenuSource
{
    /// <summary>Called on every early tick while no menu is open. Returns a request when a right-click tap completes.</summary>
    MenuRequest? Tick(ScreenLayer? mouseOwner, ContextMenuConfig config, bool mayOpen);

    void Reset();
}

internal static class MapMenuSourceFactory
{
    public static IMapMenuSource Create() => new MapMenuSource();
}

/// <summary>
/// Right-click on the 3D map (PLAN §3.1). Holding or dragging the right button rotates the camera, so the menu opens
/// only on a quick tap: the press and release must be within <c>mapTapMaxMilliseconds</c> with less than
/// <c>mapTapMaxMovementPixels</c> of mouse movement. The target (party, settlement or terrain point) is taken on the
/// press frame, from the visual vanilla is hovering (<c>MapScreen.CurrentVisualOfTooltip</c>) or from the same cursor
/// ray vanilla uses for move orders. The cursor is frozen while the button is held, so the target cannot drift.
/// </summary>
internal sealed class MapMenuSource : IMapMenuSource
{
    private const BodyFlags LandProbeFlags = (BodyFlags)79617; // BodyFlags.CommonFocusRayCastExcludeFlags
    private const BodyFlags PointProbeFlags = (BodyFlags)79633; // the same plus Moveable, as MapScreen.HandleMouse

    private readonly Stopwatch _held = new();
    private bool _tracking;
    private float _moved;
    private Func<MenuRequest?>? _pending;

    public void Reset()
    {
        _tracking = false;
        _pending = null;
        _held.Reset();
    }

    public MenuRequest? Tick(ScreenLayer? mouseOwner, ContextMenuConfig config, bool mayOpen)
    {
        MapScreen? map = MapScreen.Instance;
        if (!config.MapEnabled || Campaign.Current == null || map == null || !ReferenceEquals(ScreenManager.TopScreen, map))
        {
            Reset();
            return null;
        }

        if (Input.IsKeyPressed(InputKey.RightMouseButton))
        {
            Reset();
            if (!ReferenceEquals(mouseOwner, map.SceneLayer) || IsBlocked(map))
                return null;
            if (config.MapRequiresCtrl && !Input.IsKeyDown(InputKey.LeftControl) && !Input.IsKeyDown(InputKey.RightControl))
                return null;
            _pending = CaptureTarget(map);
            if (_pending == null)
                return null;
            _tracking = true;
            _moved = 0f;
            _held.Restart();
            return null;
        }

        if (!_tracking)
            return null;

        if (Input.IsKeyDown(InputKey.RightMouseButton))
        {
            _moved += Math.Abs(Input.GetMouseMoveX()) + Math.Abs(Input.GetMouseMoveY());
            return null;
        }

        Func<MenuRequest?>? pending = _pending;
        long heldMs = _held.ElapsedMilliseconds;
        float moved = _moved;
        Reset();
        if (!Input.IsKeyReleased(InputKey.RightMouseButton) || pending == null || !mayOpen)
            return null;
        if (!ContextMenuRules.IsTap(heldMs, moved, config.MapTapMaxMilliseconds, config.MapTapMaxMovementPixels))
            return null;
        if (IsBlocked(map))
            return null;
        return pending();
    }

    /// <summary>Screen states where vanilla itself ignores map clicks or another popup owns the map (PLAN §6).</summary>
    private static bool IsBlocked(MapScreen map)
    {
        if (!map.IsReady || map.IsInMenu || map.IsEscapeMenuOpened || map.IsInBattleSimulation || map.IsInTownManagement
            || map.IsInHideoutTroopManage || map.IsInArmyManagement || map.IsInRecruitment || map.IsInCampaignOptions
            || map.IsMarriageOfferPopupActive || map.IsMapCheatsActive || map.IsMapIncidentActive
            || map.IsHeirSelectionPopupActive || map.IsOverlayContextMenuEnabled)
            return true;
        MapState? state = map.MapState;
        if (state == null || state.AtMenu || state.MapConversationActive)
            return true;
        if (map.MapCameraView != null && map.MapCameraView.CameraAnimationInProgress)
            return true;
        if (Campaign.Current.SaveHandler.IsSaving || MobileParty.MainParty == null || !PartyBase.MainParty.IsValid)
            return true;
        return InformationManager.IsAnyInquiryActive();
    }

    /// <summary>Resolve the target now; the returned function builds the menu on release (state may have moved on).</summary>
    private static Func<MenuRequest?>? CaptureTarget(MapScreen map)
    {
        if (map.CurrentVisualOfTooltip is MapEntityVisual<PartyBase> visual && visual.IsVisibleOrFadingOut()
            && !visual.IsMainEntity)
        {
            PartyBase entity = visual.MapEntity;
            if (visual.IsMobileEntity && entity?.MobileParty != null)
            {
                MobileParty party = entity.MobileParty;
                return () => MapMenuActions.ForParty(party, "map-party");
            }
            if (!visual.IsMobileEntity && entity?.Settlement != null)
            {
                var settlement = entity.Settlement;
                return () => MapMenuActions.ForSettlement(settlement, null, "map-settlement");
            }
        }

        if (!TryCursorPoint(map, out CampaignVec2 point, out bool faceValid))
            return null;
        return () => MapMenuActions.ForTerrain(point, faceValid);
    }

    /// <summary>The terrain point under the cursor, computed exactly like MapScreen.HandleMouse (MapScreen.cs:1434-1439).</summary>
    private static bool TryCursorPoint(MapScreen map, out CampaignVec2 point, out bool faceValid)
    {
        point = default;
        faceValid = false;
        SceneView? view = map.SceneLayer?.SceneView;
        if (view == null)
            return false;
        Vec3 near = Vec3.Zero;
        Vec3 far = Vec3.Zero;
        view.TranslateMouse(ref near, ref far, -1f);
        PathFaceRecord face = PathFaceRecord.NullFaceRecord;
        map.GetCursorIntersectionPoint(ref near, ref far, out _, out Vec3 _, ref face, out bool isOnLand, LandProbeFlags);
        map.GetCursorIntersectionPoint(ref near, ref far, out _, out Vec3 hit, ref face, out bool _, PointProbeFlags);
        point = new CampaignVec2(hit.AsVec2, isOnLand);
        faceValid = face.IsValid();
        return true;
    }
}

/// <summary>
/// Settlement and party nameplates on the map are Gauntlet widgets above the 3D scene, so a right-click on one never
/// reaches the scene. They get the same menu as the 3D settlement / party, opened on the press like other screen
/// menus (that also stops the vanilla right-click on a settlement nameplate, which opened the encyclopedia).
/// </summary>
internal sealed class SettlementNameplateMenuProvider : WidgetMenuProvider
{
    public override string Name => "nameplate";

    public override bool IsEnabled(ContextMenuConfig config) => config.MapEnabled;

    public override MenuRequest? TryCreate(WidgetProbe probe, ContextMenuConfig config)
    {
        MapScreen? map = MapScreen.Instance;
        if (Campaign.Current == null || map == null || !ReferenceEquals(probe.Screen, map) || map.IsInMenu
            || map.IsOverlayContextMenuEnabled)
            return null;

        SettlementNameplateVM? settlementPlate = BoundViewModel.Find<SettlementNameplateVM>(probe.Hovered);
        if (settlementPlate?.Settlement != null)
            return MapMenuActions.ForSettlement(settlementPlate.Settlement, settlementPlate, "map-settlement");

        PartyNameplateVM? partyPlate = BoundViewModel.Find<PartyNameplateVM>(probe.Hovered);
        if (partyPlate?.Party != null && !partyPlate.Party.IsMainParty)
            return MapMenuActions.ForParty(partyPlate.Party, "map-party");
        return null;
    }
}
