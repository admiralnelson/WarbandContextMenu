using System.Diagnostics;
using System.IO;
using SandBox.ViewModelCollection.SaveLoad;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.SaveSystem;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandContextMenu;

/// <summary>
/// Save / load screen (main menu "Saved Games" and the in-game Save As / Load). Right-click a save for Load (or
/// Overwrite when saving) / Delete / Open save folder. The row is selected on right-click so the preview panel and
/// the vanilla Enter/Delete keys act on the same save. Delete and Overwrite keep the vanilla confirmation popups.
/// Vanilla binds nothing to right-click on these rows, so there is no conflict.
/// </summary>
internal sealed class SaveLoadMenuProvider : WidgetMenuProvider
{
    public override string Name => "saveload";

    public override bool IsEnabled(ContextMenuConfig config) => config.SaveLoadEnabled;

    public override MenuRequest? TryCreate(WidgetProbe probe, ContextMenuConfig config)
    {
        if (probe.Layer.Name != "SaveLoadScreen")
            return null;
        SavedGameVM? save = BoundViewModel.Find<SavedGameVM>(probe.Hovered);
        SaveLoadVM? screen = probe.Layer.GetMovieIdentifier("SaveLoadScreen")?.DataSource as SaveLoadVM;
        if (save == null || screen == null || screen.IsBusyWithAnAction || screen.IsLoadingSaves || screen.IsRefreshingSaves)
            return null;

        if (!save.IsSelected)
            save.ExecuteSelection();

        bool usable = !save.IsCorrupted && !save.IsDisabled;
        bool Idle() => !screen.IsBusyWithAnAction && !screen.IsLoadingSaves && !screen.IsRefreshingSaves;

        var entries = new List<MenuEntry>
        {
            new(screen.IsSaving ? Labels.Overwrite : Labels.Load, usable, () =>
            {
                if (!Idle()) return;
                if (!save.IsSelected) save.ExecuteSelection();
                screen.ExecuteLoadSave(); // vanilla path: busy flag, module checks, overwrite confirmation
            }),
            new(Labels.Delete, true, () => { if (Idle()) save.ExecuteDelete(); }),
            new(Labels.OpenSaveFolder, true, OpenSaveFolder),
        };

        return new MenuRequest(Name, entries)
        {
            Target = save,
            IsStillValid = Idle,
        };
    }

    private static void OpenSaveFolder()
    {
        try
        {
            string? dir = Path.GetDirectoryName(FileDriver.GetSaveFilePath("any.sav").FileFullPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Process.Start("explorer.exe", "\"" + dir + "\"");
        }
        catch (Exception e)
        {
            Debug.Print("[WarbandContextMenu] could not open the save folder: " + e.Message);
        }
    }
}
