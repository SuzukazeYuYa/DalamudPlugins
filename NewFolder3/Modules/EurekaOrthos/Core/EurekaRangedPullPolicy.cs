namespace DeepDungeon.Fsd.Core.EurekaOrthos;

/// <summary>Do not voluntarily trade hits without healing. Existing hate remains an obligation.</summary>
public static class EurekaRangedPullPolicy
{
    // Confirmed high-phase damage sources, identified by both object and name, not translated text.
    public static bool IsRangedThreat(uint baseId, uint nameId) => EurekaThreatPolicy.IsKnownThreat(baseId, nameId);

    public static bool NeedsGuard(uint dungeon, uint territory, int floor, uint baseId, uint nameId) =>
        IsRangedThreat(baseId, nameId) || EurekaThreatPolicy.HeightRisk(dungeon, territory, floor, nameId);

    public static bool Allows(uint dungeon, uint territory, int floor, uint baseId, uint nameId,
        uint hp, uint maxHp, bool recoveryAvailable, bool alreadyAggroed, bool gloom = false) =>
        !EurekaFloorPolicy.Matches(dungeon, territory, floor) || floor % 10 == 0 || floor == 99 ||
        !NeedsGuard(dungeon, territory, floor, baseId, nameId) || alreadyAggroed ||
        (gloom ? maxHp > 0 && hp >= maxHp : recoveryAvailable ||
            maxHp > 0 && (ulong)hp * 100 > (ulong)maxHp * 60);
}
