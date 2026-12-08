using System.Diagnostics;
using TaleWorlds.MountAndBlade;
using WarbandContextMenuTests.Runner;
using WarbandContextMenuTests.Tests;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandContextMenuTests;

/// <summary>
/// In-game test harness (docs/TESTING.md). Does nothing unless WARBANDCONTEXTMENU_TEST_JOB names a job.txt, so a stray
/// deploy is harmless. With a job it runs the selected tests from OnApplicationTick, writes JSON lines and a done
/// marker, ends the game and quits. The runner and drivers are ported from Ironflesh's IronfleshTests.
/// </summary>
public sealed class WarbandContextMenuTestsSubModule : MBSubModuleBase
{
    private readonly Stopwatch _clock = new();
    private RunContext? _ctx;
    private TestRunner? _runner;
    private bool _menuSeenOnce;
    private bool _tickFaulted;

    /// <summary>Every in-game test, in run order within its setup group (TESTING §4).</summary>
    private static IReadOnlyList<ITest> Registry() => new ITest[]
    {
        // Main menu, before any game.
        new HarnessLoadedTest(),
        // New campaign, driven with real mouse input (docs/TESTING.md §4).
        new InputCalibrationTest(),
        new MapTerrainTest(),
        new MapHoldTest(),
        new MapClickOutsideTest(),
        new MapPartyFollowTest(),
        new MapSettlementTest(),
        new TownPortraitTest(),
        new InventoryTradeTest(),
        new SaveLoadTest(),
    };

    protected override void OnSubModuleLoad()
    {
        base.OnSubModuleLoad();
        try
        {
            Job? job = Job.FromEnvironment();
            if (job == null)
            {
                Debug.Print($"{ResultWriter.LogPrefix} loaded, {Job.EnvVar} not set: idle");
                return;
            }

            _clock.Start();
            var writer = new ResultWriter(job.ResultFile, _clock);
            _ctx = new RunContext(job, writer);
            writer.Write("loaded", ("job", job.Path), ("profile", job.Profile),
                ("assembly", typeof(WarbandContextMenuTestsSubModule).Assembly.Location));
            _runner = new TestRunner(_ctx, _clock, Registry());
        }
        catch (Exception ex)
        {
            // Without a usable job there is nowhere to write results: stay idle, the runner script times out.
            Debug.Print($"{ResultWriter.LogPrefix} job load failed: {ex}");
            _ctx = null;
            _runner = null;
        }
    }

    /// <summary>
    /// Fires every time the main menu becomes root, including after EndGame (Module.cs:452-462, 689-717). Never
    /// starts a game here. Focus loss must not pause the game, so it is changed in memory only (never saved).
    /// </summary>
    public override void OnInitialState()
    {
        base.OnInitialState();
        if (_ctx == null)
            return;

        try
        {
            if (!_menuSeenOnce)
            {
                _menuSeenOnce = true;
                BannerlordConfig.StopGameOnFocusLost = false;   // never BannerlordConfig.Save()
            }
            _ctx.AtMenu = true;
            _ctx.Stage("main_menu");
        }
        catch (Exception ex)
        {
            Debug.Print($"{ResultWriter.LogPrefix} OnInitialState failed: {ex}");
        }
    }

    protected override void OnApplicationTick(float dt)
    {
        base.OnApplicationTick(dt);
        if (_runner == null || _runner.Finished || _tickFaulted)
            return;

        // The runner catches step exceptions itself; this guard only covers a bug in the runner, because an
        // exception leaving OnApplicationTick reaches native code.
        try
        {
            _runner.Tick();
        }
        catch (Exception ex)
        {
            _tickFaulted = true;
            Debug.Print($"{ResultWriter.LogPrefix} runner fault: {ex}");
            try
            {
                _ctx!.Writer.Write("fail", ("test", "(runner)"), ("step", "(tick)"), ("msg", ex.Message),
                    ("exception", ex.ToString()));
                ResultWriter.WriteDone(_ctx.Job.DoneFile, false);
            }
            catch
            {
                // nothing else to do; the runner script's timeout is the backstop
            }
        }
    }
}
