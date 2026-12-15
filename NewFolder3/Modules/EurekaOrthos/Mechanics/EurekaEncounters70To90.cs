using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

internal sealed partial class Eureka70Encounter() : EurekaEncounter(new(-300, -300), new ArenaBoundsCircle(20), new()
{
    [31441] = new AOEShapeCircle(3), [31438] = new AOEShapeCircle(5),
    [31436] = new AOEShapeCircle(15), [31437] = new AOEShapeDonut(6, 30),
    [31439] = new AOEShapeCircle(8), [31440] = new AOEShapeCone(23.95f, 75.Degrees())
})
{
    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        base.CastStarted(context, cast);
        if (cast.Action == 31442 && cast.Caster == context.BossId)
            FerocityCast(context, cast.Start, cast.Spell.TargetId);
        if (cast.Action is 31436 or 31437)
            foreach (var crystal in context.Frame.Actors.Where(a => a.OID == 0x3D1C && !a.IsDead))
                Predict(cast.Action == 31436 ? 31440u : 31439u, crystal.EntityId,
                    cast.Action == 31436 ? new AOEShapeCone(23.95f, 75.Degrees()) : new AOEShapeCircle(8),
                    Position(crystal).Quantized(), crystal.Rotation.Radians(), cast.Finish.AddSeconds(.5));
    }
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        ObserveFerocity(context, signal, at);
        if (signal is MechanicEventActionEffect { ActionType: 1 } e)
        {
            if (e.ActionId is 31439 or 31440) FinishForecast(e.ActionId, e.CasterId);
        }
        if (signal is EncounterCastCancelled { ActionId: 31436 or 31437 }) Forecasts.Clear();
    }
}

internal sealed class Eureka80Encounter() : EurekaEncounter(new(-600, -300), new ArenaBoundsCircle(20), new()
{
    [32933] = new AOEShapeCone(25.5f, 60.Degrees()),
    [32934] = new AOEShapeCone(25.5f, 90.Degrees()), [32935] = new AOEShapeCone(25.5f, 90.Degrees()),
    [32930] = new AOEShapeDonut(8, 30), [31432] = new AOEShapeCross(43, 2.5f)
})
{
    private readonly Dictionary<ulong, (ulong Target, DateTime At)> _magnets = [];
    private readonly HashSet<ulong> _finishedMagnets = [];
    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        base.CastStarted(context, cast);
        if (cast.Action == 32930)
            Predict(31432, cast.Caster, new AOEShapeCross(20, 2.5f), cast.Location, default, cast.Finish);
        if (cast.Action == 31432) FinishForecast(31432);
        if (cast.Action is 31427 or 31429 && context.Boss?.Statuses.Any(s => s.Id == 3420) != true)
        {
            FinishForecast(31427);
            Forecasts.Add(new(new SDCircle(cast.Location, 5), cast.Finish.AddSeconds(.7), EncounterHazardKind.Persistent, cast.Caster, true) { ActionId = 31427 });
        }
    }
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        if (signal is MechanicEventTether { TetherId: 38 } tether)
        {
            _finishedMagnets.Remove(tether.SourceId);
            _magnets[tether.SourceId] = (tether.TargetId, at.AddSeconds(10));
        }
        if (signal is MechanicEventTetherCancel cancelled)
        { _magnets.Remove(cancelled.SourceId); _finishedMagnets.Add(cancelled.SourceId); }
        if (signal is MechanicEventActionEffect { ActionId: 31430 or 31431 } e)
        { _magnets.Remove(e.CasterId); _finishedMagnets.Add(e.CasterId); }
        if (signal is EncounterStatusChanged { ActorId: var id, Status.Id: 3420 } && id == context.BossId) FinishForecast(31427);
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var basic = base.Capture(context);
        var zones = new List<EncounterHazard>(basic.Hazards);
        var motions = new List<KnockbackPrediction>(basic.Knockbacks);
        if (context.Boss is { } boss && boss.Statuses.Any(s => s.Id == 3420))
            zones.Add(Persistent(new AOEShapeCircle(5), boss));
        bool ring = Casts.Any(c => c.Action == 32930);
        foreach (var drone in context.Frame.Actors.Where(a => a.OID == 0x3D19 && !a.IsDead && a.TetherId == 38))
            if (!_magnets.ContainsKey(drone.EntityId) && !_finishedMagnets.Contains(drone.EntityId))
                _magnets[drone.EntityId] = (drone.TetherTargetId, context.Frame.Now.AddSeconds(10));
        foreach (var (id, magnet) in _magnets)
        {
            if (!ring || magnet.Target != context.Frame.LocalPlayerId || context.Actor(id) is not { } drone || context.Player is not { } player) continue;
            bool dp = drone.Statuses.Any(s => s.Id == 3416), dn = drone.Statuses.Any(s => s.Id == 3417);
            bool pp = player.Statuses.Any(s => s.Id == 3418), pn = player.Statuses.Any(s => s.Id == 3419);
            if (!(dp || dn) || !(pp || pn)) continue;
            bool pull = dp && pn || dn && pp;
            var source = new DisplacementSource(Position(drone), 10, magnet.At, null, default,
                pull ? DisplacementKind.TowardsOrigin : DisplacementKind.AwayFromOrigin, 0, [], id, true, pull ? 31430u : 31431u, true);
            motions.Add(new(source, false, true, player.HitboxRadius, 0)
            { Timing = KnockbackMotionData.Resolve(source.ActionID, drone.OID, 10, source.Kind, true) });
        }
        return basic with { Hazards = zones.ToArray(), Knockbacks = motions.OrderBy(k => k.Source.Activation).ToArray() };
    }
}

internal sealed class Eureka90Encounter() : EurekaEncounter(new(-300, -300), new ArenaBoundsSquare(20), new()
{
    [31451] = new AOEShapeCone(50, 60.Degrees()), [32832] = new AOEShapeCone(50, 60.Degrees()),
    [31453] = new AOEShapeDonut(8, 60), [31452] = new AOEShapeRect(40, 2.5f), [32833] = new AOEShapeRect(40, 2.5f),
    [31448] = new AOEShapeCross(60, 5), [31447] = new AOEShapeDonut(5, 60), [31461] = new AOEShapeCircle(6)
})
{
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        if (signal is MechanicEventIcon { IconId: >= 390 and <= 392 } mark && context.Actor(mark.SourceId) is { } actor)
        {
            AOEShape? shape = actor.OID switch
            { 0x3D24 => new AOEShapeCone(50, 60.Degrees()), 0x3D25 => new AOEShapeRect(40, 2.5f), 0x3D26 => new AOEShapeDonut(8, 60), _ => null };
            uint action = actor.OID switch { 0x3D24 => 31451u, 0x3D25 => 31452u, _ => 31453u };
            if (shape != null) Predict(action, actor.EntityId, shape, Position(actor).Quantized(), actor.Rotation.Radians(),
                at.AddSeconds(mark.IconId == 390 ? 7 : mark.IconId == 391 ? 10.5 : 14));
        }
        if (signal is MechanicEventActionEffect { ActionType: 1 } e) FinishForecast(e.ActionId, e.CasterId);
        if (signal is EncounterActorRemoved gone) Forecasts.RemoveAll(h => h.SourceId == gone.ActorId);
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var basic = base.Capture(context);
        if (Forecasts.Count != 0)
        {
            var first = Forecasts.Min(h => h.Activation);
            basic = basic with { Hazards = basic.Hazards.Where(h => !h.Predicted || h.Activation < first.AddSeconds(1)).ToArray() };
        }
        var cone = basic.Hazards.FirstOrDefault(h => h.ActionId is 31451 or 32832 && h.Activation >= context.Frame.Now);
        if (cone.Shape == null) return basic;
        var rays = basic.Hazards.Where(h => !h.Predicted && h.ActionId is (31452 or 32833) &&
            (h.Activation-cone.Activation).TotalSeconds is > 0 and <= 4.5).ToArray();
        if (rays.Length < 2) return basic;
        // 17:15:08 replay. Alpha can force a player into the next wave. Avoid the
        // seam between consecutive beta lanes while resolving alpha, not the whole wave.
        List<EncounterHazard> hazards = [..basic.Hazards];
        for (int i=0; i<rays.Length; ++i)
            for (int j=i+1; j<rays.Length; ++j)
            {
                var one = rays[i]; var two = rays[j];
                if (one.SourceId == two.SourceId || Math.Abs((one.Activation-two.Activation).TotalSeconds) > .4 ||
                    context.Actor(one.SourceId) is not { } left || context.Actor(two.SourceId) is not { } right ||
                    (Position(left)-Position(right)).Length() is < 4.8f or > 5.2f) continue;
                hazards.Add(new(new EurekaBetaSeam(one.Shape,two.Shape),cone.Activation,
                    EncounterHazardKind.Impact,one.SourceId,true) { ActionId = one.ActionId });
            }
        return basic with { Hazards = hazards.ToArray() };
    }
}

internal sealed class EurekaBetaSeam(ShapeDistance left, ShapeDistance right) : ShapeDistance
{
    public override float Distance(in WPos p) => Math.Max(left.Distance(p),right.Distance(p)) - .85f;
}
