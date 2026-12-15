namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public static class EurekaFinalItems
{
    public static bool SpendSerenity(uint dungeon, int floor, int stock, bool harmful, bool passageOpen) =>
        dungeon == 3 && floor is >= 91 and <= 98 && harmful && !passageOpen && stock >= 99 - floor;

    public static bool StormReady(uint dungeon, uint territory, int floor, uint baseId, uint nameId,
        ulong selected, ulong observed, bool inCombat, bool aggro, bool elite, bool passageOpen) =>
        floor is >= 91 and <= 98 && selected != 0 && selected == observed &&
        inCombat && aggro && !elite && !passageOpen &&
        EurekaThreatPolicy.IsTimedPull(dungeon, territory, floor, baseId, nameId);
}
