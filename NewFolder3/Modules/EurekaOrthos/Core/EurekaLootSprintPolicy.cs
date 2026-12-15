namespace DeepDungeon.Fsd.Core.EurekaOrthos;

/// <summary>Passage travel and looting share one Sprint budget per floor.</summary>
public sealed class EurekaLootSprintPolicy
{
    private long usedGeneration = -1;
    private long retryAt;
    public bool MayAttempt(long now, long generation, bool passageOpen, bool ownsNavigation,
        bool inCombat, bool manualInput, bool casting, bool alreadyHasSprint, bool sealedAbilities)
        => generation != usedGeneration && now >= retryAt && passageOpen && ownsNavigation &&
            !inCombat && !manualInput && !casting && !alreadyHasSprint && !sealedAbilities;

    public void Record(long generation, long now, bool dispatched)
    {
        retryAt = now + 2000;
        if (dispatched) usedGeneration = generation;
    }
}
