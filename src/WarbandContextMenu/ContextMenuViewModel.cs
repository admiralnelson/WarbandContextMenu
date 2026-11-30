using System.Collections.Generic;
using TaleWorlds.Library;

namespace WarbandContextMenu;

/// <summary>
/// The prefab's data source: <see cref="IsActivated"/> drives <c>ContextMenuBrushWidget</c> and <see cref="Items"/>
/// is the row list (PLAN §3.3). Repopulate, then toggle <see cref="IsActivated"/> off/on to reopen at the cursor,
/// exactly like the vanilla scoreboard menu (RESEARCH §1.4).
/// </summary>
public sealed class ContextMenuViewModel : ViewModel
{
    private bool _isActivated;
    private string _textColor;

    internal ContextMenuViewModel(ContextMenuConfig config)
    {
        _textColor = config.ColorOf(MenuColor.Text);
    }

    [DataSourceProperty]
    public bool IsActivated
    {
        get => _isActivated;
        set
        {
            if (value == _isActivated) return;
            _isActivated = value;
            OnPropertyChangedWithValue(value, nameof(IsActivated));
        }
    }

    /// <summary>"#RRGGBBAA", bound to the row text colour.</summary>
    [DataSourceProperty]
    public string TextColor
    {
        get => _textColor;
        set
        {
            if (value == _textColor) return;
            _textColor = value;
            OnPropertyChangedWithValue(value, nameof(TextColor));
        }
    }

    public MBBindingList<ContextMenuItemViewModel> Items { get; } = new MBBindingList<ContextMenuItemViewModel>();

    public void SetItems(IEnumerable<ContextMenuItemViewModel> items)
    {
        Items.Clear();
        foreach (ContextMenuItemViewModel item in items)
            Items.Add(item);
    }
}
