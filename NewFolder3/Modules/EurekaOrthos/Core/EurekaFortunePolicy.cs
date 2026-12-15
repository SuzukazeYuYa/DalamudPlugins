namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public readonly record struct EurekaFortuneFacts(uint Dungeon, uint Territory, int Floor,
    bool Enabled, bool Ready, bool InitialRoom, bool PassageOpen, bool InCombat);

/// <summary>Fortune affects enemy drops: spend before the U clear, never during its chest sweep.</summary>
public static class EurekaFortunePolicy
{
    public static bool AllowsUse(uint slot, in EurekaFortuneFacts facts) =>
        slot != FloorInitPlanner.FortunePomanderSlotIndex || facts.Dungeon != 3 ||
        facts.Enabled && facts.Ready && facts.InitialRoom && !facts.PassageOpen && !facts.InCombat &&
        EurekaFloorPolicy.Matches(facts.Dungeon, facts.Territory, facts.Floor) &&
        facts.Floor % 10 != 0 && facts.Floor != 99;
}

/// <summary>A floor-local bounded wait keeps retained Fortune ahead of combat without stalling a run.</summary>
public sealed class EurekaFortuneEntryWindow
{
    public const long MaximumWaitMilliseconds = 5000;
    private long? waitingSince;
    private bool finished;

    public bool ShouldWait(long now, bool setup, bool permitted, bool hasItem, bool activeOrConfirmed)
    {
        if (finished) return false;
        if (!setup || !permitted || activeOrConfirmed)
        { finished = true; return false; }
        if (!hasItem) return false;
        waitingSince ??= now;
        if (now < waitingSince.Value || now - waitingSince.Value >= MaximumWaitMilliseconds)
        { finished = true; return false; }
        return true;
    }
}
