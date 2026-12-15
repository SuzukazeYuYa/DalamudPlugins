using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud.Runtime;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;

namespace DeepDungeon.Fsd.Dalamud
{
    internal static class EurekaDemicloneRuntime
    {
        internal static EurekaDemiclonePolicy? Policy { get; private set; }
        internal static void Begin(bool acceptFirstFloor, RunContext context)
        {
            Policy = new(acceptFirstFloor);
            // Seed a manual/mid-floor attachment now, even if its floor controller never runs.
            // Otherwise the next boss would be mistaken for the attached floor and skipped.
            if (!acceptFirstFloor)
                Policy.Update(context.Duty.DungeonId, Service.ClientState.TerritoryType, context.Duty.Floor,
                    Environment.TickCount64, !context.Duty.StateReadFailed && !context.Duty.IsTransitioning,
                    true, 0, 0, 0);
        }
        internal static void End() => Policy = null;
    }
}

namespace DeepDungeon.Fsd.Dalamud.Runtime.Floor
{
    internal sealed partial class FloorExplorationController
    {
        internal unsafe bool TryUseEurekaEntryDemiclone(InstanceContentDeepDungeon* dd)
        {
            if (dd == null || dd->DeepDungeonId != 3 || EurekaDemicloneRuntime.Policy is not { } policy ||
                _ctx is not { EntryReadyForDuty: true, StatusIsError: false, AttemptAborted: false } ctx ||
                !EurekaRuntime.Enabled || ctx.Duty.IsTransitioning || ctx.Duty.StateReadFailed ||
                Service.LocalPlayer is not { IsDead: false } || ctx.Duty.DungeonId != dd->DeepDungeonId ||
                ctx.Duty.Floor != dd->Floor || Floor != dd->Floor) return false;
            int unei = 0, doga = 0, onion = 0;
            foreach (byte stone in dd->Magicite)
            { if (stone == 1) unei++; else if (stone == 2) doga++; else if (stone == 3) onion++; }
            long now = Environment.TickCount64;
            var decision = policy.Update(dd->DeepDungeonId, Service.ClientState.TerritoryType, dd->Floor,
                now, true, DeepDungeonFloorItemUsePolicy.CanUseStones(3, dd->DeepDungeonBanId), unei, doga, onion);
            if (decision.Stone != 0 && Items.IsStoneBlockedForFloor(decision.Stone))
            { policy.Skip(); return false; }
            if (decision.Stone != 0 && ItemUse.Pending == null)
            {
                policy.Attempted(now);
                if (TryDispatchFloorStone(decision.Stone, dd, "U floor entry demiclone",
                    FloorItemUsePurpose.Automatic))
                    EurekaDiagnostics.Record("eureka-demiclone-entry-request", new
                        { floor = Floor, stone = decision.Stone, unei, doga, onion });
            }
            // Boss assistance must keep dodging and fighting during inventory/animation confirmation.
            return decision.Wait && dd->Floor % 10 != 0 && dd->Floor != 99;
        }
    }
}
