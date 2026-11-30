using System;
using TaleWorlds.Library;

namespace WarbandContextMenu;

/// <summary>
/// One row of the context menu. It mirrors the fields the vanilla prefab binds
/// (<c>Definition</c>, <c>IsEnabled</c>) plus a colour and a local action so the menu does not depend on
/// <c>TaleWorlds.Core.ViewModelCollection</c> (RESEARCH §1.1, PLAN §3.3).
/// </summary>
internal sealed class ContextMenuItemViewModel : ViewModel
{
    private string _definition = "";
    private string _textColor = "#FFFFFFFF";
    private bool _isEnabled = true;
    private readonly Action? _action;

    public ContextMenuItemViewModel(string definition, string textColor, bool isEnabled, Action action)
    {
        _definition = definition;
        _textColor = textColor;
        _isEnabled = isEnabled;
        _action = action;
    }

    [DataSourceProperty]
    public string Definition
    {
        get => _definition;
        set
        {
            if (value == _definition) return;
            _definition = value;
            OnPropertyChangedWithValue(value, nameof(Definition));
        }
    }

    /// <summary>"#RRGGBBAA", bound to <c>Brush.FontColor</c> on the row text.</summary>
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

    [DataSourceProperty]
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (value == _isEnabled) return;
            _isEnabled = value;
            OnPropertyChangedWithValue(value, nameof(IsEnabled));
        }
    }

    /// <summary>Called by the row button's <c>Command.Click</c> binding.</summary>
    public void ExecuteAction()
    {
        if (_isEnabled)
            _action?.Invoke();
    }
}
