namespace DeepDungeon.Fsd.Dalamud.Runtime;

internal sealed partial class FloorKnowledge
{
    private int? _restoredEurekaHoardCount;

    // Called only after the U adapter verifies the same live floor/actor/native-count identity.
    internal void RestoreEurekaHoardAcquired()
    {
        if (HoardAcquired || LatestHoardCount <= 0) return;
        // The persisted checkpoint proves that this native count already increased on this floor.
        _restoredEurekaHoardCount = LatestHoardCount;
        ExactHoardPosition = null;
        ExactHoardRoomIndex = null;
        Bump();
    }
}
