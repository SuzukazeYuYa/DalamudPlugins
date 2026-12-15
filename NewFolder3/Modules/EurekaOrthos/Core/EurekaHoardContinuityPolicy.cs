namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public readonly record struct EurekaHoardIdentity(int Process, long ProcessStart, ulong Character,
    uint PlayerEntity, uint Dungeon, uint Territory, int Floor, uint PassageEntity);

public sealed record EurekaHoardCheckpoint(EurekaHoardIdentity Identity, int NativeCount, bool Acquired);

public static class EurekaHoardContinuityPolicy
{
    public static bool Valid(in EurekaHoardIdentity id) => id.Process > 0 && id.ProcessStart > 0 &&
        id.Character != 0 && ValidEntity(id.PlayerEntity) && ValidEntity(id.PassageEntity) &&
        EurekaFloorPolicy.Matches(id.Dungeon, id.Territory, id.Floor);

    public static bool CanRestore(EurekaHoardCheckpoint? saved, in EurekaHoardIdentity live, int nativeCount) =>
        saved is { Acquired: true, NativeCount: >= 0 } && nativeCount >= 0 && Valid(live) &&
        saved.Identity == live && saved.NativeCount == nativeCount;

    private static bool ValidEntity(uint id) => id != 0 && id != 0xE0000000;
}
