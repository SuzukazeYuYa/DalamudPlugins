using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

// Measured from tether creation. The boss casts on itself and resolves on a player
// about 650 ms AFTER the cast. Tether removal also precedes the result.
public sealed record EurekaFerocityWindow(DateTime Start, WPos Origin, uint Tether, ulong CastTarget)
{
    public DateTime ReachBy => Start.AddSeconds(4.7);
    public DateTime Deadline => Start.AddSeconds(6.5);
}

internal sealed partial class Eureka70Encounter
{
    private EurekaFerocityWindow? _pull;
    private DateTime _closedAt;
    private uint _result;
    private bool _ignoreLingeringLine;
    private bool _otherTarget;

    private void FerocityCast(EncounterContext ctx, DateTime start, ulong target)
    {
        if (start <= _closedAt || ctx.Boss == null) return;
        if (_pull != null)
        {
            _pull = _pull with { CastTarget = target };
            return;
        }
        // Do not infer who is tethered from the boss's self-cast in a party.
        if (_otherTarget || ctx.Frame.Party.Any(p => p.InstanceId != ctx.Frame.LocalPlayerId) ||
            target != ctx.BossId && target != ctx.Frame.LocalPlayerId && target is not (0 or 0xE0000000)) return;
        _pull = new(start, Position(ctx.Boss), 0, target);
        _result = 0;
    }

    private void Line(EncounterContext ctx, ulong source, uint id, ulong target, DateTime at)
    {
        if (ctx.Boss == null || id is not (57 or 1) || at <= _closedAt || _ignoreLingeringLine) return;
        var me = ctx.Frame.LocalPlayerId;
        if (source == ctx.BossId && target != me && target is not (0 or 0xE0000000))
        {
            _otherTarget = true;
            _pull = null;
            return;
        }
        if (!(source == ctx.BossId && target == me || source == me && target == ctx.BossId)) return;
        _otherTarget = false;
        _result = 0;
        _pull = _pull == null ? new(at, Position(ctx.Boss), id, 0) : _pull with { Tether = id };
    }

    private void Close(DateTime at, uint result)
    {
        _closedAt = at;
        _result = result;
        _pull = null;
        _otherTarget = false;
        _ignoreLingeringLine = true;
    }

    private void ObserveFerocity(EncounterContext ctx, MechanicFeedEvent signal, DateTime at)
    {
        switch (signal)
        {
            case MechanicEventTether line:
                Line(ctx, line.SourceId, line.TetherId, line.TargetId, at);
                break;
            case MechanicEventActionEffect { ActionType: 1, ActionId: 31443 or 31444 } e
                when e.CasterId == ctx.BossId:
                Close(at, e.ActionId);
                break;
            // RetireCast may synthesize cancellation when CastInfo disappears early.
            // Only an actual result, encounter reset or the absolute deadline releases us.
        }
    }

    internal override EncounterPlanningSnapshot Capture(EncounterContext ctx)
    {
        var snapshot = base.Capture(ctx);
        var now = ctx.Frame.Now;
        if (ctx.Boss is not { IsDead: false } boss || ctx.Player is not { IsDead: false } player ||
            !boss.InCombat && !player.InCombat) return snapshot;
        if (boss.TetherId is 57 or 1)
            Line(ctx, boss.EntityId, boss.TetherId, boss.TetherTargetId, now);
        else if (player.TetherId is 57 or 1 && player.TetherTargetId == boss.EntityId)
            Line(ctx, player.EntityId, player.TetherId, player.TetherTargetId, now);
        else
        {
            _ignoreLingeringLine = now < _closedAt.AddMilliseconds(500);
            if (boss.Cast?.ActionId != 31442) _otherTarget = false;
        }
        if (boss.Cast is { ActionId: 31442, IsSpell: true } cast && _pull == null)
            FerocityCast(ctx, now.AddSeconds(-cast.ElapsedTime), cast.TargetId);
        if (_pull != null && now >= _pull.Deadline) Close(now, 0);
        if (_pull is not { } pull)
            return snapshot with { EurekaFerocityResult = now <= _closedAt.AddSeconds(1) ? _result : 0 };
        // Also expose the minimum distance to the normal solver for compound hazards.
        var hazard = new EncounterHazard(new SDCircle(pull.Origin, 15), pull.ReachBy > now ? pull.ReachBy : now,
            EncounterHazardKind.Impact, boss.EntityId) { ActionId = 31442 };
        return snapshot with { EurekaFerocity = pull, Hazards = [..snapshot.Hazards, hazard] };
    }
}
