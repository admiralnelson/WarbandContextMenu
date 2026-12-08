using TaleWorlds.Localization;

namespace WarbandContextMenu;

/// <summary>
/// Menu labels as <c>{=id}English</c> text objects: the game shows the English text unless a translation for the id is
/// loaded (Module/ModuleData/Languages). Read on every open, so a language change applies to the next menu.
/// </summary>
internal static class Labels
{
    // Text boxes
    public static string Cut => T("{=WCM_cut}Cut");
    public static string Copy => T("{=WCM_copy}Copy");
    public static string Paste => T("{=WCM_paste}Paste");
    public static string SelectAll => T("{=WCM_select_all}Select all");
    public static string Clear => T("{=WCM_clear}Clear");

    // Map
    public static string Follow => T("{=WCM_follow}Follow");
    public static string StopFollowing => T("{=WCM_stop_following}Stop following");
    public static string GoToHere => T("{=WCM_go_to_here}Go to here");
    public static string MarkLocation => T("{=WCM_mark_location}Mark location");
    public static string UnmarkLocation => T("{=WCM_unmark_location}Unmark location");
    public static string OpenInEncyclopedia => T("{=WCM_open_encyclopedia}Open in encyclopedia");

    // Portraits
    public static string Talk => T("{=WCM_talk}Talk");
    public static string Visit => T("{=WCM_visit}Visit");
    public static string OpenRelatedQuest => T("{=WCM_open_quest}Open related quest");
    public static string QuestPrefix => T("{=WCM_quest_prefix}Quest: ");

    // Inventory (the buy/sell words come from the game's own strings, see InventoryMenuProvider)
    public static string Preview => T("{=WCM_preview}Preview");
    public static string Encyclopedia => T("{=WCM_encyclopedia}Encyclopedia");

    // Save / load
    public static string Load => T("{=WCM_load}Load");
    public static string Overwrite => T("{=WCM_overwrite}Overwrite");
    public static string Delete => T("{=WCM_delete}Delete");
    public static string OpenSaveFolder => T("{=WCM_open_save_folder}Open save folder");

    private static string T(string text)
    {
        try
        {
            return new TextObject(text).ToString();
        }
        catch (Exception)
        {
            // No localization manager yet (should not happen in game): show the English part.
            int close = text.IndexOf('}');
            return close >= 0 ? text.Substring(close + 1) : text;
        }
    }
}
