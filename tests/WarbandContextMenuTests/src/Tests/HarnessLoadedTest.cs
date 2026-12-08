using TaleWorlds.MountAndBlade;
using WarbandContextMenu;
using WarbandContextMenuTests.Runner;

namespace WarbandContextMenuTests.Tests;

/// <summary>
/// First assertion of every run: WarbandContextMenu really loaded, from its own module folder, and read its config
/// without warnings (PLAN §5).
/// </summary>
internal sealed class HarnessLoadedTest : SingleStepTest
{
    public override string Name => "harness_loaded";
    public override TestSetup Setup => TestSetup.None;

    protected override void Run(RunContext ctx)
    {
        var subModules = Module.CurrentModule.CollectSubModules();
        ctx.True("submodule_loaded", subModules.Any(s => s.GetType() == typeof(WarbandContextMenuSubModule)),
            ("submodules", subModules.Select(s => s.GetType().FullName).ToArray()));

        var submodule = subModules.OfType<WarbandContextMenuSubModule>().FirstOrDefault();
        ctx.True("host_registered", submodule?.Host != null);
        ctx.True("textbox_provider", submodule?.TextBoxMenu != null,
            ("text_box_enabled", ContextMenuConfigLoader.Current.TextBoxEnabled));

        // Exactly one WarbandContextMenu.dll, loaded from Modules\WarbandContextMenu (the test module must not ship a copy).
        string[] copies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name == "WarbandContextMenu").Select(a => a.Location).ToArray();
        string location = typeof(WarbandContextMenuSubModule).Assembly.Location.Replace('/', '\\');
        ctx.True("single_copy", copies.Length == 1
                                && location.IndexOf(@"\Modules\WarbandContextMenu\", StringComparison.OrdinalIgnoreCase) >= 0,
            ("locations", copies));

        ctx.True("config_file_read", ContextMenuConfigLoader.LoadedPath != null, ("path", ContextMenuConfigLoader.LoadedPath));
        ctx.Equal("config_warnings", 0, ContextMenuConfigLoader.Warnings.Count,
            ("warnings", ContextMenuConfigLoader.Warnings.ToArray()));
        ContextMenuConfig cfg = ContextMenuConfigLoader.Current;
        ctx.Info("config", cfg.ToString(), ("colors", cfg.Colors.ToArray()));
        ctx.Info("language", BannerlordConfig.Language);
        ctx.Info("profile", ctx.Job.Profile);
    }
}
