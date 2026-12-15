namespace DeepDungeon.Fsd.Core.EurekaOrthos;

/// <summary>
/// Height-only selection. Reuses the U floor phases without granting navigation
/// or targeting ownership when a random-floor navigation map is unavailable.
/// </summary>
public sealed class EurekaHeightPolicy
{
    private readonly EurekaFloorPolicy fallback = new();

    public EurekaDecision Update(bool automatic, in EurekaFacts facts, EurekaDecision? scheduled = null)
    {
        if (!automatic) { fallback.Reset(); return default; }
        // Floor identity is authoritative; caller flags cannot turn a normal floor into a boss.
        var derived = fallback.Update(facts with { Boss = false, Reward = false });
        if (!derived.OwnsFlow) return default;
        if (derived.Phase is EurekaPhase.Boss or EurekaPhase.Reward)
            return derived with { AllowNewTargets = false };
        // Mapped floors retain the scheduler's more precise initial-room/chest completion.
        if (scheduled is { OwnsFlow: true } s && s.Offset == ExpectedOffset(s.Phase))
            return s with { AllowNewTargets = false };
        return derived with { AllowNewTargets = false };
    }

    // null preserves the shell HP threshold. At +14 no coffer can be reached.
    public static bool? SilverAccess(uint dungeon, uint territory, int floor, float actualOffset)
    {
        if (!EurekaFloorPolicy.Matches(dungeon, territory, floor) || floor >= 99 || floor % 10 == 0) return null;
        return actualOffset switch { -7f => true, 14f => false, _ => null };
    }

    private static float ExpectedOffset(EurekaPhase phase) => phase switch
    {
        EurekaPhase.InitialRoom or EurekaPhase.Explore => -7,
        EurekaPhase.OpenPassage or EurekaPhase.FinishCombat => 14,
        _ => float.NaN
    };
}
