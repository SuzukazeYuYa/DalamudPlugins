using FFXIVClientStructs.FFXIV.Client.Game;

namespace DeepDungeon.Fsd.Dalamud.Encounter;

internal sealed unsafe partial class MechanicActionGate
{
    partial void RestrictOptionalAction(ActionType type, uint id, ulong target, ref bool blocked) =>
        blocked |= EurekaGazePolicy.Blocks(type, id);
}
