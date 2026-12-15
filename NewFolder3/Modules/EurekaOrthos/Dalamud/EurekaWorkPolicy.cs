using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.Runtime.Floor;

namespace DeepDungeon.Fsd.Dalamud.Runtime;

internal static class EurekaWorkPolicy
{
    internal static FloorWorkPolicy Adapt(FarmingPlan plan, RunOptions options, FloorWorkPolicy original, int floor, uint territory)
    {
        if (plan.DungeonId != 3 || !EurekaFloorPolicy.Matches(plan.DungeonId, territory, floor)) return original;
        // U exploration may visit all rooms for chests AND search hoards; the upstream
        // aetherpool/harvest mutual exclusion must not silently cancel the U hoard checkbox.
        return original with
        {
            HarvestChests = !original.DiscoveryOnly && (options.OpenGold || options.OpenSilver || options.OpenBronze),
            SearchHoard = options.BandedEnabled
        };
    }

    internal static HoardFact ProjectHoard(FloorWorkPolicy policy, FloorKnowledge floor,
        HoardFact upstreamFact, bool explore)
    {
        if (policy.DiscoveryOnly || floor.HoardAcquired) return upstreamFact;
        if (!explore) return HoardFact.Disabled;
        if (floor.ObservedBandedChest.HasValue) return HoardFact.Revealed;
        if (!policy.SearchHoard) return HoardFact.Disabled;
        return upstreamFact == HoardFact.Revealed
            ? floor.ExactHoardPosition.HasValue ? HoardFact.Located : HoardFact.Unknown
            : upstreamFact;
    }

    internal static bool CanCollectRevealedBandedChest(uint dungeon, int floor, uint territory, EurekaPhase phase) =>
        EurekaFloorPolicy.Matches(dungeon, territory, floor) && phase == EurekaPhase.Explore;

    internal static bool CanCollectRevealedBandedChest(FloorKnowledge floor, uint territory, long now) =>
        EurekaRuntime.Frame?.Generation == floor.Generation &&
        EurekaRuntime.TryRead(floor.DungeonId, territory, floor.Floor, now, out var decision) &&
        CanCollectRevealedBandedChest(floor.DungeonId, floor.Floor, territory, decision.Phase);

    internal static bool CanCollectRevealedBandedChest(DeepDungeon.Fsd.Dalamud.GameState.DutyState duty, FloorKnowledge? floor) =>
        duty is { IsInDuty: true, IsTransitioning: false, StateReadFailed: false, DungeonId: 3, PassageOpen: true } &&
        !DeepDungeon.Fsd.Dalamud.GameState.DutyState.IsClientTransitioning &&
        floor is { DungeonId: 3, HoardAcquired: false } && floor.Floor == duty.Floor &&
        !Service.Condition[global::Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat] &&
        CanCollectRevealedBandedChest(floor, Service.ClientState.TerritoryType, Environment.TickCount64);
}
