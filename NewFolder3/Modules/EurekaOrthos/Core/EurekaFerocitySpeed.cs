namespace DeepDungeon.Fsd.Core.EurekaOrthos;

// Only renewed by the authorized U70 movement owner. No renewal while holding.
public static class EurekaFerocitySpeed
{
    private sealed record Grant(ulong Boss, long At);
    private static Grant? _grant;
    public static void Request(ulong boss, long now) =>
        Volatile.Write(ref _grant, boss == 0 ? null : new Grant(boss, now));
    public static bool Active(ulong boss, long now) =>
        Volatile.Read(ref _grant) is { } grant && grant.Boss == boss && now - grant.At is >= 0 and <= 200;
}
