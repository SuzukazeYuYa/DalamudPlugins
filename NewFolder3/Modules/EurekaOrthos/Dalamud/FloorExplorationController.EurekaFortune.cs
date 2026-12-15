using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Floor;

internal sealed partial class FloorExplorationController
{
    private readonly EurekaFortuneEntryWindow eurekaFortuneEntry = new();

    internal unsafe bool TryUseEurekaEntryFortune(InstanceContentDeepDungeon* dd)
    {
        if (dd == null || dd->DeepDungeonId != 3 || dd->Floor != Floor ||
            Kind != FloorRuntimeKind.Normal || IsDisposed) return false;
        const uint slot = FloorInitPlanner.FortunePomanderSlotIndex;
        bool usable = Items.IsPomanderAvailableForFloorUse(slot);
        bool active = _pomanderManager.IsActive(slot) ||
            _ctx.Knowledge.Floor?.WasPomanderUseConfirmed(slot) == true;
        if (!eurekaFortuneEntry.ShouldWait(Environment.TickCount64, _phase == FloorPhase.FloorSetup,
            usable, _pomanderManager.GetCount(slot) > 0, active)) return false;
        // Reuse the one item channel: native bans, animation locks, confirmation,
        // retry throttling and per-floor rejection handling remain authoritative.
        if (ItemUse.Pending == null)
            TryUsePomander(slot, dd, "U initial room fortune before clearing");
        return true;
    }
}
