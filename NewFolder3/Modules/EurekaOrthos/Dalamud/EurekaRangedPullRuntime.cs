using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Dalamud.Runtime;
using DeepDungeon.Fsd.Dalamud.Runtime.Floor;
using Dalamud.Game.ClientState.Objects.Types;
using System.Runtime.CompilerServices;

namespace DeepDungeon.Fsd.Dalamud;

internal static class EurekaRangedPullRuntime
{
    private sealed class GateLog { internal long At; internal ulong Target; internal string Reason = ""; }
    private static readonly ConditionalWeakTable<RunContext, GateLog> logs = new();
    internal static unsafe bool Allows(RunContext context, IBattleChara target)
    {
        var duty = context.Duty;
        if (duty.DungeonId != 3 || duty.IsBossFloor ||
            !EurekaRangedPullPolicy.NeedsGuard(duty.DungeonId, Service.ClientState.TerritoryType, duty.Floor, target.BaseId, target.NameId)) return true;
        var player = Service.LocalPlayer;
        var efw = FFXIVClientStructs.FFXIV.Client.Game.Event.EventFramework.Instance();
        var dd = efw == null ? null : efw->GetInstanceContentDeepDungeon();
        if (dd == null || dd->DeepDungeonId != 3 || dd->Floor != duty.Floor) return false;
        // Reuse exactly the inventory reader displayed on the companion/potion panel.
        // Neither other dungeons' stock nor cooldown/auto-potion settings stand in for this stock.
        bool hasPotion = DeepDungeonLootTracker.TryGetItemCount(Service.Item_OrthosPotion, out int count, out _) && count > 0;
        bool allowed = EurekaRangedPullPolicy.Allows(duty.DungeonId, Service.ClientState.TerritoryType, duty.Floor,
            target.BaseId, target.NameId, player?.CurrentHp ?? 0, player?.MaxHp ?? 0, hasPotion,
            EnemyChaseHelper.IsAggroedToPlayer(target.GameObjectId), dd->DeepDungeonDangerId == 1);
        if (!allowed)
        {
            string reason = dd->DeepDungeonDangerId == 1 ? "gloom-requires-full-hp" : "no-orthos-potion-requires-over60";
            var log = logs.GetOrCreateValue(context);
            long now = Environment.TickCount64;
            if (now - log.At >= 5000 || log.Target != target.GameObjectId || log.Reason != reason)
            {
                log.At = now; log.Target = target.GameObjectId; log.Reason = reason;
                try { context.RecordDiagnostic?.Invoke("eureka-ranged-pull-deferred", new {
                    floor = duty.Floor, target = target.GameObjectId, target.BaseId, target.NameId,
                    hp = player?.CurrentHp, maxHp = player?.MaxHp, orthosPotion = count,
                    dangerId = dd->DeepDungeonDangerId, reason }); } catch { }
            }
        }
        return allowed;
    }
}
