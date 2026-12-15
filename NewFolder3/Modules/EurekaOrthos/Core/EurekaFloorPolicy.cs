namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public enum EurekaPhase { Inactive, WaitingForObservation, InitialRoom, OpenPassage, FinishCombat, Explore, Boss, Reward }

public readonly record struct EurekaFacts(
    bool Enabled, bool Running, bool Valid, bool Transitioning, bool Alive,
    uint Dungeon, uint Territory, int Floor, long Generation,
    bool Boss, bool Reward, bool InitialRoomResolved, bool PassageOpen, bool InCombat);

public readonly record struct EurekaDecision(EurekaPhase Phase, float Offset,
    bool OwnsFlow, bool AllowNewTargets);

/// <summary>Only the dungeon module owns the U-specific state machine.</summary>
public sealed class EurekaFloorPolicy
{
    private (uint Territory, int Floor, long Generation)? identity;
    private bool initialResolved;
    public EurekaDecision Current { get; private set; }

    public static bool Matches(uint dungeon, uint territory, int floor) =>
        dungeon == 3 && territory is >= 1099 and <= 1108 && floor is >= 1 and <= 100 &&
        (floor - 1) / 10 == territory - 1099;

    public EurekaDecision Update(in EurekaFacts f)
    {
        if (!f.Enabled || !f.Running || !f.Alive ||
            !f.Valid || f.Transitioning || !Matches(f.Dungeon, f.Territory, f.Floor))
        {
            Reset();
            return Current;
        }
        var live = (f.Territory, f.Floor, f.Generation);
        if (identity != live) { initialResolved = false; identity = live; }
        // Floor classification is verified independently of caller flags.
        if (f.Floor == 100 || f.Reward)
            return Current = new(EurekaPhase.Reward, 0, true, false);
        if (f.Floor % 10 == 0 || f.Floor == 99 || f.Boss)
            return Current = new(EurekaPhase.Boss, 0, true, false);
        initialResolved |= f.InitialRoomResolved || f.PassageOpen || f.InCombat;
        if (!initialResolved)
            return Current = new(EurekaPhase.InitialRoom, -7, true, false);
        if (!f.PassageOpen)
            return Current = new(EurekaPhase.OpenPassage, 14, true, true);
        if (f.InCombat)
            return Current = new(EurekaPhase.FinishCombat, 14, true, false);
        return Current = new(EurekaPhase.Explore, -7, true, false);
    }

    public void Reset() { identity = null; initialResolved = false; Current = default; }
}
