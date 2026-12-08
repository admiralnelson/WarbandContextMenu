using SandBox.View.Map;
using SandBox.View.Map.Managers;
using SandBox.View.Map.Visuals;
using SandBox.ViewModelCollection.Nameplate;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using WarbandContextMenu;
using WarbandContextMenuTests.Driver;
using WarbandContextMenuTests.Runner;
using static WarbandContextMenuTests.Tests.MenuKit;
using Point = WarbandContextMenuTests.Driver.InputDriver.Point;

namespace WarbandContextMenuTests.Tests;

/// <summary>Base for the multi-step end-to-end tests that run in the new campaign.</summary>
internal abstract class CampaignTest : ITest
{
    public abstract string Name { get; }
    public TestSetup Setup => TestSetup.NewCampaign;
    public virtual double TimeoutSeconds => 120;
    public abstract IEnumerable<Step> CreateSteps(RunContext ctx);
}

/// <summary>Fits the cursor mapping; every later test needs it.</summary>
internal sealed class InputCalibrationTest : CampaignTest
{
    public override string Name => "input_calibration";

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        yield return Reset();
        foreach (Step s in InputDriver.Calibrate(ctx))
            yield return s;
        yield return Step.Once("host_registered", () =>
        {
            ctx.True("host_registered", ContextMenuHost.Instance != null);
            GauntletLayer? layer = Host.MenuGauntletLayer;
            ctx.True("host_layer_sorted", layer != null && TaleWorlds.ScreenSystem.ScreenManager.SortedLayers.Contains(layer));
        });
    }
}

/// <summary>Map helpers: projection, an empty terrain spot under the cursor, party and settlement targets.</summary>
internal static class MapKit
{
    public static string LastProjection = "";

    /// <summary>
    /// World point to screen, the way vanilla nameplates place themselves (PartyNameplateVM.RefreshPosition):
    /// WorldToScreenInsideUsableArea returns Gauntlet coordinates, and w &gt; 0 means in front of the camera.
    /// </summary>
    public static Point? Project(Vec3 world)
    {
        Camera? camera = Map.MapCameraView?.Camera;
        if (camera == null)
            return null;
        float x = 0, y = 0, w = 0;
        MBWindowManager.WorldToScreenInsideUsableArea(camera, world, ref x, ref y, ref w);
        Point p = InputDriver.ScreenOfGauntlet(x, y);
        LastProjection = $"world={world.x:0.##},{world.y:0.##},{world.z:0.##} gauntlet={x:0.#},{y:0.#} w={w:0.###} screen={p}";
        if (w <= 0)
            return null;
        return InputDriver.IsOnScreen(p) ? p : null;
    }

    /// <summary>
    /// Puts the main party at <paramref name="where"/> (null: leave it) and snaps the camera onto it with the default
    /// distance. Instant and deterministic, unlike FastMoveCameraToPosition, which only starts a camera animation.
    /// </summary>
    public static Step SnapCamera(string name, Func<CampaignVec2>? where = null) => InputDriver.Act(name, () =>
    {
        MobileParty.MainParty.SetMoveModeHold();
        if (where != null)
            MobileParty.MainParty.Position = where();
        Map.MapCameraView.ResetCamera(true, true);
    }, 1.5);

    /// <summary>Whether the terrain under the cursor accepts a move order, computed like MapScreen.HandleMouse.</summary>
    public static bool CursorTerrainNavigable()
    {
        SceneView? view = Map.SceneLayer?.SceneView;
        if (view == null)
            return false;
        Vec3 near = Vec3.Zero, far = Vec3.Zero;
        view.TranslateMouse(ref near, ref far, -1f);
        PathFaceRecord face = PathFaceRecord.NullFaceRecord;
        Map.GetCursorIntersectionPoint(ref near, ref far, out _, out Vec3 _, ref face, out bool onLand, (BodyFlags)79617);
        Map.GetCursorIntersectionPoint(ref near, ref far, out _, out Vec3 hit, ref face, out bool _, (BodyFlags)79633);
        return face.IsValid() && Helpers.NavigationHelper.CanPlayerNavigateToPosition(new CampaignVec2(hit.AsVec2, onLand), out _);
    }

    public static bool AnyGauntletHover() =>
        LayersOf(Map).Any(l => l.UIContext?.EventManager?.HoveredWidget != null);

    /// <summary>
    /// Moves the cursor over a grid of points until one is plain terrain: nothing hovered in 3D and no Gauntlet widget
    /// (nameplate, map bar) under it. Reports the point through <paramref name="found"/>.
    /// </summary>
    public static Step FindEmptySpot(RunContext ctx, string name, Action<Point> found, Point? awayFrom = null,
        bool navigable = false)
    {
        var candidates = new List<Point>();
        int index = -1;
        bool moved = false;
        return new Step(name, () =>
        {
            if (candidates.Count == 0)
            {
                InputDriver.Rect c = InputDriver.ClientRect();
                double[] fx = { 0.30, 0.70, 0.40, 0.60, 0.25, 0.75, 0.35, 0.65 };
                double[] fy = { 0.40, 0.55, 0.32, 0.62 };
                foreach (double y in fy)
                    foreach (double x in fx)
                    {
                        var p = new Point(c.Left + (int)(c.Width * x), c.Top + (int)(c.Height * y));
                        if (awayFrom is { } a && Math.Abs(a.X - p.X) + Math.Abs(a.Y - p.Y) < 250)
                            continue;
                        candidates.Add(p);
                    }
            }
            if (moved)
            {
                moved = false;
                if (Map.CurrentVisualOfTooltip == null && !AnyGauntletHover() && (!navigable || CursorTerrainNavigable()))
                {
                    found(candidates[index]);
                    ctx.Info(name, candidates[index].ToString());
                    return StepResult.Done;
                }
            }
            index++;
            if (index >= candidates.Count)
                return StepResult.Fail("no empty terrain spot found on screen");
            Point next = candidates[index];
            SetCursor(next);
            moved = true;
            return StepResult.Wait(0.35);
        }, 30);
    }

    public static void SetCursor(Point p) => InputDriver.SetCursor(p);

    /// <summary>Hovers a party until vanilla (3D) or a nameplate reports it under the cursor.</summary>
    public static Step HoverParty(RunContext ctx, string name, Func<MobileParty> party) => HoverEntity(ctx, name,
        () => MobilePartyVisualManager.Current.GetVisualOfEntity(party().Party)?.GetVisualPosition(),
        () =>
        {
            MobileParty p = party();
            if (Map.CurrentVisualOfTooltip is MapEntityVisual<PartyBase> v && v.MapEntity == p.Party)
                return true;
            return LayersOf(Map).Any(l => l.UIContext?.EventManager?.HoveredWidget is { } w
                                          && BoundViewModel.Find<PartyNameplateVM>(w)?.Party == p);
        });

    public static Step HoverSettlement3D(RunContext ctx, string name, Func<Settlement> settlement) => HoverEntity(ctx, name,
        () => SettlementVisualManager.Current.GetSettlementVisual(settlement())?.GetVisualPosition(),
        () => Map.CurrentVisualOfTooltip is MapEntityVisual<PartyBase> v && v.MapEntity?.Settlement == settlement()
              || LayersOf(Map).Any(l => l.UIContext?.EventManager?.HoveredWidget is { } w
                                        && BoundViewModel.Find<SettlementNameplateVM>(w)?.Settlement == settlement()));

    private static Step HoverEntity(RunContext ctx, string name, Func<Vec3?> world, Func<bool> hovered)
    {
        int[][] offsets = { new[] { 0, 0 }, new[] { 0, -6 }, new[] { 0, 6 }, new[] { 0, -12 }, new[] { 6, 0 }, new[] { -6, 0 }, new[] { 0, -20 }, new[] { 0, 12 } };
        int i = -1;
        bool moved = false;
        return new Step(name, () =>
        {
            if (moved)
            {
                moved = false;
                if (hovered())
                {
                    ctx.Info(name, "hovered", ("offset", $"{offsets[i][0]},{offsets[i][1]}"), ("projection", LastProjection));
                    return StepResult.Done;
                }
            }
            i++;
            if (i >= offsets.Length)
                return StepResult.Fail("could not hover the target: " + LastProjection
                                       + " tooltip=" + (Map.CurrentVisualOfTooltip?.GetType().Name ?? "null"));
            Vec3? pos = world();
            if (pos == null)
                return StepResult.Fail("target has no visual");
            Point? p = Project(pos.Value);
            if (p == null)
                return StepResult.Fail("target is off screen: " + LastProjection);
            SetCursor(new Point(p.Value.X + offsets[i][0], p.Value.Y + offsets[i][1]));
            moved = true;
            return StepResult.Wait(0.35);
        }, 30);
    }
}

/// <summary>Tap on empty terrain opens "Go to here"; clicking it gives the main party a move order.</summary>
internal sealed class MapTerrainTest : CampaignTest
{
    public override string Name => "map_terrain_go";

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        Point spot = default;
        yield return Reset();
        yield return MapKit.SnapCamera("snap_camera");
        yield return MapKit.FindEmptySpot(ctx, "empty_spot", p => spot = p, navigable: true);
        foreach (Step s in InputDriver.RightClick("tap"))
            yield return s;
        yield return ExpectOpen(ctx, "terrain_menu", "map-terrain", Labels.GoToHere);
        yield return Step.Once("go_enabled", () => ctx.True("go_to_here_enabled", RowEnabled(Labels.GoToHere),
            ("gate", MapMenuActions.LastGate)));
        foreach (Step s in ClickRow(ctx, Labels.GoToHere))
            yield return s;
        yield return Step.Once("move_order", () =>
        {
            ctx.Equal("default_behavior", AiBehavior.GoToPoint.ToString(), MobileParty.MainParty.DefaultBehavior.ToString());
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
            MobileParty.MainParty.SetMoveModeHold();
        });
    }
}

/// <summary>Holding the right button (camera rotate) must not open the menu.</summary>
internal sealed class MapHoldTest : CampaignTest
{
    public override string Name => "map_hold_no_menu";

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        int before = 0;
        yield return Reset();
        yield return MapKit.FindEmptySpot(ctx, "empty_spot", _ => { });
        yield return Step.Once("count", () => before = Host.OpenCount);
        foreach (Step s in InputDriver.RightHold("hold", 0.7))
            yield return s;
        yield return Step.Once("no_menu", () =>
        {
            ctx.True("menu_not_opened", Host.OpenCount == before && !Host.IsOpen, ("open_count", Host.OpenCount));
        });
    }
}

/// <summary>A left click outside an open map menu closes it and does not reach the map (no move order).</summary>
internal sealed class MapClickOutsideTest : CampaignTest
{
    public override string Name => "map_click_outside";

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        Point first = default;
        yield return Reset();
        yield return Step.Once("hold_party", () => MobileParty.MainParty.SetMoveModeHold());
        yield return MapKit.FindEmptySpot(ctx, "empty_spot", p => first = p);
        foreach (Step s in InputDriver.RightClick("tap"))
            yield return s;
        yield return ExpectOpen(ctx, "terrain_menu", "map-terrain");
        foreach (Step s in InputDriver.MoveTo("away", () =>
                 {
                     InputDriver.Rect c = InputDriver.ClientRect();
                     int x = first.X < c.Left + c.Width / 2 ? c.Left + (int)(c.Width * 0.75) : c.Left + (int)(c.Width * 0.25);
                     return new Point(x, c.Top + (int)(c.Height * 0.5));
                 }))
            yield return s;
        foreach (Step s in InputDriver.LeftClick("outside", 0.6))
            yield return s;
        yield return Step.Once("closed_no_move", () =>
        {
            ctx.True("menu_closed", !Host.IsOpen);
            ctx.Equal("still_holding", AiBehavior.Hold.ToString(), MobileParty.MainParty.DefaultBehavior.ToString());
        });
    }
}

/// <summary>Tap on a party: Follow gives an escort order, then the same menu offers Stop following.</summary>
internal sealed class MapPartyFollowTest : CampaignTest
{
    public override string Name => "map_party_follow";
    public override double TimeoutSeconds => 180;

    private MobileParty? _target;

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        yield return Reset();
        yield return Step.Once("pick_party", () =>
        {
            CampaignVec2 me = MobileParty.MainParty.Position;
            _target = MobileParty.All
                .Where(p => p != null && p.IsActive && !p.IsMainParty && p.CurrentSettlement == null && !p.IsCurrentlyAtSea
                            && p.AttachedTo == null && p.Army == null && !p.IsGarrison && !p.IsMilitia
                            && (p.IsVillager || p.IsCaravan || p.IsLordParty || p.IsBandit))
                .OrderByDescending(p => p.IsVisible)
                .ThenBy(p => p.Position.DistanceSquared(me))
                .FirstOrDefault() ?? throw new InvalidOperationException("no party on the map to follow");
            // Put the main party next to the target and snap the camera to it: the target is then on screen and spotted.
            MobileParty.MainParty.SetMoveModeHold();
            MobileParty.MainParty.Position = _target.Position + new Vec2(1.2f, 0.9f);
            Map.MapCameraView.ResetCamera(true, true);
            ctx.Info("target", _target.StringId, ("name", _target.Name?.ToString()), ("visible", _target.IsVisible));
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.StoppablePlay; // let visibility update
        });
        yield return InputDriver.Act("let_time_run", () => { }, 1.5);
        yield return Step.Once("pause", () =>
        {
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
            MobileParty.MainParty.SetMoveModeHold();
            ctx.True("target_visible", _target!.IsVisible && _target.IsActive);
        });
        yield return InputDriver.Act("snap_again", () => Map.MapCameraView.ResetCamera(true, true), 1.5);
        yield return MapKit.HoverParty(ctx, "hover_target", () => _target!);
        foreach (Step s in InputDriver.RightClick("tap"))
            yield return s;
        yield return ExpectOpen(ctx, "party_menu", "map-party", Labels.Follow, Labels.GoToHere);
        yield return Step.Once("target_matches", () =>
        {
            ctx.True("menu_target_is_party", ReferenceEquals(Host.LastRequest?.Target, _target),
                ("target", (Host.LastRequest?.Target as MobileParty)?.StringId));
            ctx.True("follow_enabled", RowEnabled(Labels.Follow));
            bool prominent = _target!.LeaderHero != null;
            ctx.Info("prominent", prominent);
            if (prominent)
                ctx.True("encyclopedia_row", RowIndex(Labels.OpenInEncyclopedia) >= 0);
        });
        foreach (Step s in ClickRow(ctx, Labels.Follow))
            yield return s;
        yield return Step.Once("escorting", () =>
        {
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
            ctx.Equal("default_behavior", AiBehavior.EscortParty.ToString(), MobileParty.MainParty.DefaultBehavior.ToString());
            ctx.True("target_party", MobileParty.MainParty.TargetParty == _target);
        });
        yield return MapKit.HoverParty(ctx, "hover_again", () => _target!);
        foreach (Step s in InputDriver.RightClick("tap_again"))
            yield return s;
        yield return ExpectOpen(ctx, "party_menu_following", "map-party", Labels.StopFollowing);
        foreach (Step s in ClickRow(ctx, Labels.StopFollowing))
            yield return s;
        yield return Step.Once("stopped", () =>
        {
            ctx.True("not_escorting", MobileParty.MainParty.DefaultBehavior != AiBehavior.EscortParty,
                ("behavior", MobileParty.MainParty.DefaultBehavior.ToString()));
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
        });
    }
}

/// <summary>
/// Right-click a settlement nameplate (a Gauntlet widget whose vanilla right-click opens the encyclopedia): our menu
/// opens instead and the encyclopedia does not; Mark / Unmark location toggles the tracker; Open in encyclopedia works.
/// Then a tap on the 3D settlement opens the same menu and Go to here sends the party there.
/// </summary>
internal sealed class MapSettlementTest : CampaignTest
{
    public override string Name => "map_settlement";
    public override double TimeoutSeconds => 180;

    private Settlement? _town;
    private Widget? _plate;

    public override IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        _ctx = ctx;
        yield return Reset();
        yield return Step.Once("pick_town", () =>
        {
            CampaignVec2 me = MobileParty.MainParty.Position;
            _town = Settlement.All.Where(s => s.IsTown).OrderBy(s => s.GatePosition.DistanceSquared(me)).First();
            if (Campaign.Current.VisualTrackerManager.CheckTracked(_town))
                Campaign.Current.VisualTrackerManager.RemoveTrackedObject(_town, true);
            ctx.Info("town", _town.StringId, ("name", _town.Name?.ToString()));
        });
        // Stand a little away from the gate and snap the camera there, so the town and its nameplate are on screen.
        yield return MapKit.SnapCamera("snap_near_town", () => _town!.GatePosition + new Vec2(2.5f, -2.0f));
        foreach (Step s in RightClickNameplate("nameplate_click"))
            yield return s;
        yield return ExpectOpen(ctx, "nameplate_menu", "map-settlement", Labels.GoToHere, Labels.MarkLocation,
            Labels.OpenInEncyclopedia);
        yield return Step.Once("vanilla_suppressed", () =>
            ctx.True("encyclopedia_not_opened_by_right_click", !Map.EncyclopediaScreenManager.IsEncyclopediaOpen));
        foreach (Step s in ClickRow(ctx, Labels.MarkLocation))
            yield return s;
        yield return Step.Once("tracked", () =>
            ctx.True("settlement_tracked", Campaign.Current.VisualTrackerManager.CheckTracked(_town!)));

        foreach (Step s in RightClickNameplate("nameplate_click2"))
            yield return s;
        yield return ExpectOpen(ctx, "nameplate_menu_tracked", "map-settlement", Labels.UnmarkLocation);
        foreach (Step s in ClickRow(ctx, Labels.UnmarkLocation))
            yield return s;
        yield return Step.Once("untracked", () =>
            ctx.True("settlement_untracked", !Campaign.Current.VisualTrackerManager.CheckTracked(_town!)));

        foreach (Step s in RightClickNameplate("nameplate_click3"))
            yield return s;
        yield return ExpectOpen(ctx, "nameplate_menu_again", "map-settlement", Labels.OpenInEncyclopedia);
        foreach (Step s in ClickRow(ctx, Labels.OpenInEncyclopedia, 1.0))
            yield return s;
        yield return WaitFor("encyclopedia_open", () => Map.EncyclopediaScreenManager.IsEncyclopediaOpen, 10);
        yield return InputDriver.Act("close_encyclopedia", () => Map.EncyclopediaScreenManager.CloseEncyclopedia(), 1.0);
        yield return WaitFor("encyclopedia_closed", () => !Map.EncyclopediaScreenManager.IsEncyclopediaOpen, 10);

        // The 3D model: tap it and send the party there.
        yield return Step.Once("hold_party", () => MobileParty.MainParty.SetMoveModeHold());
        yield return MapKit.HoverSettlement3D(ctx, "hover_town", () => _town!);
        foreach (Step s in InputDriver.RightClick("town_tap"))
            yield return s;
        yield return ExpectOpen(ctx, "settlement_menu", "map-settlement", Labels.GoToHere);
        yield return Step.Once("go_enabled", () => ctx.True("go_to_town_enabled", RowEnabled(Labels.GoToHere)));
        foreach (Step s in ClickRow(ctx, Labels.GoToHere))
            yield return s;
        yield return Step.Once("travelling", () =>
        {
            Campaign.Current.TimeControlMode = CampaignTimeControlMode.Stop;
            ctx.Equal("default_behavior", AiBehavior.GoToSettlement.ToString(), MobileParty.MainParty.DefaultBehavior.ToString());
            ctx.True("target_settlement", MobileParty.MainParty.TargetSettlement == _town);
            MobileParty.MainParty.SetMoveModeHold();
        });
    }

    /// <summary>
    /// Finds the town's nameplate capsule now (nameplates move with the camera), logs where it is, moves there and
    /// right-clicks. The capsule (name + banner) is the largest hit-testable button of the nameplate.
    /// </summary>
    private IEnumerable<Step> RightClickNameplate(string name)
    {
        yield return Reset(name + ":reset");
        yield return WaitFor(name + ":find", () =>
        {
            _plate = LayersOf(Map).SelectMany(Walk)
                .Where(w => w is ButtonWidget && Usable(w) && !w.DoNotAcceptEvents
                            && BoundViewModel.Find<SettlementNameplateVM>(w)?.Settlement == _town)
                .OrderByDescending(w => w.Size.X * w.Size.Y)
                .FirstOrDefault();
            return _plate != null;
        }, 10);
        yield return InputDriver.Act(name + ":move", () => InputDriver.SetCursor(InputDriver.ScreenOfWidget(_plate!)), 0.4);
        yield return Step.Once(name + ":where", () =>
        {
            Widget? hovered = LayersOf(Map).Select(l => l.UIContext?.EventManager?.HoveredWidget).FirstOrDefault(w => w != null);
            _ctx?.Info(name, _plate!.Id, ("pos", $"{_plate.GlobalPosition.X:0},{_plate.GlobalPosition.Y:0}"),
                ("size", $"{_plate.Size.X:0},{_plate.Size.Y:0}"), ("screen", InputDriver.ScreenOfWidget(_plate).ToString()),
                ("hovered", hovered == null ? "none" : hovered.GetType().Name + "#" + hovered.Id),
                ("tooltip", Map.CurrentVisualOfTooltip?.GetType().Name ?? "null"));
        });
        foreach (Step s in InputDriver.RightClick(name, 0.8))
            yield return s;
    }

    private RunContext? _ctx;
}
