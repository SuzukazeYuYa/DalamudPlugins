namespace DeepDungeon.Fsd.Dalamud.Encounter;

public sealed partial class EncounterMechanicHost
{
    internal Func<uint, uint, int, bool>? EurekaDisplacementProtection { get; set; }
    private readonly DeepDungeon.Fsd.Dalamud.EurekaWallCoverSampler eurekaWallCover = new();

    partial void EnrichOptionalFrame(ref MasterPlayer.MechanicRuntime.EncounterWorldFrame frame, (uint Dungeon, byte Floor) floor)
    {
        if (floor.Dungeon == 3 && floor.Floor % 10 != 0 && floor.Floor != 99)
            frame = frame with { EurekaWallCover = eurekaWallCover.Capture(frame) };
        if (floor is (3, >= 31 and <= 40) && frame.Territory == 1102 && frame.ContentFinderConditionId == 900 &&
            EurekaDisplacementProtection?.Invoke(frame.Territory, floor.Dungeon, floor.Floor) == true)
            frame = frame with { EurekaDisplacementProtected = true };
    }

    // Observe the existing, already decoded event feed; no additional native hook.
    internal event Action<MasterPlayer.MechanicRuntime.EncounterWorldFrame>? EurekaObservedFrame;
    partial void ObserveOptionalFrame(MasterPlayer.MechanicRuntime.EncounterWorldFrame frame) => EurekaObservedFrame?.Invoke(frame);
}
