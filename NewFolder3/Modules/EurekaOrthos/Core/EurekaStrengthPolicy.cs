namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public static class EurekaRaisingPolicy
{
    public static bool Allows(int floor, int count) => count > 0 && (floor >= 81 || count > 2);
}

/// <summary>Restrict existing late-floor Strength spending, including overcap requests.</summary>
public static class EurekaStrengthPolicy
{
    public const int BossReserve = 1;

    public static bool AllowDispatch(int floor, int stock, bool passageOpen, bool realOverflow) =>
        floor % 10 == 0 || floor == 99 || !passageOpen || realOverflow && stock == 3;

    public static ProgressionItemDecision Choose(int floor, in ProgressionItemSnapshot s)
    {
        // Do not burn the buff while collecting loot. Actual chest overflow has its own dispatch.
        var adjusted = s with {
            Strength = s.Strength with { Available = !s.PassageOpen && s.Strength.Available &&
                s.Strength.Count > (floor >= 81 ? BossReserve : 2) },
            Flight = s.Flight with { Available = s.Flight.Available &&
                (floor < 91 || s.Flight.Count >= 3 || s.RemainingMobFloors <= s.Flight.Count + 1 || floor >= 95) }
        };
        var standard = ProgressionItemPolicy.Decide(adjusted);
        if (standard.Item != ProgressionItem.None) return standard;
        if (floor is >= 61 and < 81 && !s.PassageOpen && !s.CurrentFloorItemUsed &&
            s.Pressure != ProgressionFloorPressure.None && s.Serenity is { Available: true, Count: 3 })
            return new(ProgressionItem.Serenity, "orthos-full-serenity-under-pressure");
        if (floor >= 41 && s.NextFloorIsMob && adjusted.Flight is { Available:true, Active:false, Count:3 })
            return new(ProgressionItem.Flight, "orthos-reduce-next-floor-at-cap");
        if (adjusted.Strength is { Available:true, Active:false, Count:3 })
            return new(ProgressionItem.Strength, "orthos-strength-at-cap");
        return standard;
    }

    public static bool Allows(uint dungeon, int floor, int stock) =>
        dungeon != 3 || floor is < 81 or > 98 or 90 || stock > BossReserve;
}
