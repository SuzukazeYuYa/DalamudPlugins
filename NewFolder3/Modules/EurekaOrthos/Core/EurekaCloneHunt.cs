namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public static class EurekaCloneHunt
{
    public const uint Thunder = 153, Thunderhead = 3870, Dot = 163, Clone = 12323;
    public const float Range = 25, Stand = 24.7f;
    public static bool CanStart(uint job, uint name, bool dread, bool proc, bool thunderReady,
        bool stormReady, bool inCombat, bool passageOpen) =>
        job == 25 && name == Clone && dread && proc && thunderReady && stormReady && !inCombat && !passageOpen;

    public static bool InBand(float distance) => distance is >= 24.35f and <= Range;
    public static bool CanStorm(bool sent, bool ownDot, bool aggro, bool damaged, bool unlocked) =>
        sent && unlocked && (ownDot || aggro && damaged);
}
