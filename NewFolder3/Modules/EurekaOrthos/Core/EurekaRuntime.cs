namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public sealed record EurekaFrame(uint Territory, int Floor, long Generation, EurekaDecision Decision, long At);

/// <summary>Fresh, immutable publication shared by module adapters, never player configuration.</summary>
public static class EurekaRuntime
{
    private static EurekaFrame? frame;
    private static bool enabled;
    public static volatile bool SteadyChestStrategy;
    public static bool LimitChestSearchToRoute(bool passageOpen, bool inCombat) =>
        Enabled && passageOpen && !inCombat && !SteadyChestStrategy;

    public static bool Enabled
    {
        get => Volatile.Read(ref enabled);
        set { Volatile.Write(ref enabled, value); if (!value) Clear(); }
    }
    public static EurekaFrame? Frame => Volatile.Read(ref frame);
    public static void Publish(EurekaFrame value)
    {
        if (Enabled && EurekaFloorPolicy.Matches(3, value.Territory, value.Floor))
            Volatile.Write(ref frame, value);
    }
    public static bool TryRead(uint dungeon, uint territory, int floor, long now, out EurekaDecision decision)
    {
        var current = Frame;
        decision = default;
        if (!Enabled || current == null || !EurekaFloorPolicy.Matches(dungeon, territory, floor) ||
            current.Territory != territory || current.Floor != floor || now < current.At || now - current.At > 1000)
            return false;
        decision = current.Decision;
        return decision.OwnsFlow;
    }
    public static void Clear() => Volatile.Write(ref frame, null);
    public static void Release(long generation)
    {
        var current = Frame;
        if (current?.Generation == generation) Interlocked.CompareExchange(ref frame, null, current);
    }
}
