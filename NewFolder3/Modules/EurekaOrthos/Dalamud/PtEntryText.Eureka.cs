namespace DeepDungeon.Fsd.Dalamud.Runtime.Entry;

internal sealed partial class PtEntryText
{
    // Keys verified against the installed game's entrance sheet; text is localized at runtime.
    private static EntrySheetSpec EurekaEntrySpec() => new(3,
        "custom/008/CtsDdd3Entrance_00817", "TEXT_CTSDDD3ENTRANCE_00817_",
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["START_MENU_ENTER"] = "START_MENU_ENTER", ["START_MENU_RESET"] = "START_MENU_RESET",
            ["ENTER_MENU_TITLE"] = "ENTER_MENU_TITLE", ["ENTER_MENU_FIXED"] = "ENTER_MENU_FIXED",
            ["ENTER_MENU_MATCHING"] = "ENTER_MENU_MATCHING", ["ENTER_MENU_BACK"] = "ENTER_MENU_BACK",
            ["ENTER_FIXED_Q"] = "ENTER_FIXED_Q", ["ENTER_SOLO"] = "ENTER_SOLO",
            ["SOLO_EXPLAIN"] = "KHATUN_000_010", ["ENTER_WHICH_Q"] = "ENTER_WHICH_Q"
        }, new Dictionary<int, string> { [1] = "ENTER_A1", [21] = "ENTER_A2" }, "ENTER_A3");
}
