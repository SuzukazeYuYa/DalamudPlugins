using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

internal sealed class Eureka40Encounter() : EurekaEncounter(new(-600, -300), new ArenaBoundsCircle(20), new()
{
    [31463] = new AOEShapeCircle(5), [31466] = new AOEShapeCircle(5), [31471] = new AOEShapeRect(50, 7.5f)
})
{
    private const uint DoubleTwister = 31468;
    private const uint DiveTwister = 31471;
    private const int FirstShortTwister = 4;
    private const double ShortTwisterSeconds = 4.7;
    private const uint TwisterOID = 0x1E8910;
    private readonly HashSet<ulong> _existingTwisters = [];
    private DateTime _twisterCastStart, _twisterStart, _twisterEnd, _twisterReportedEnd;
    private int _twisterCount;
    private ulong _twisterCaster;
    private uint _twisterAction;
    private bool _preparing;

    private static bool LiveTwister(MechanicActorSnapshot actor) =>
        actor.OID == TwisterOID && !actor.IsDead && actor.EventState != 7;
    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        base.CastStarted(context, cast);
        if (cast.Action is DoubleTwister or DiveTwister && cast.Caster == context.BossId)
            BeginTwister(context, cast.Caster, cast.Action, cast.Start, cast.Finish);
        if (cast.Action == 31471) FinishForecast(31471);
        if (cast.Action == 31467 && !context.Frame.EurekaDisplacementProtected && context.Player is { } player)
            cast.BindKnockback(player, 15, DisplacementKind.AwayFromOrigin, originFollowsCaster: true);
        if (cast.Action == 31463)
            Forecasts.Add(new(new SDCircle(cast.Location, 5), cast.Finish.AddSeconds(.9), EncounterHazardKind.Persistent, cast.Caster, true)
            { ActionId = 31464, ExpiresAt = cast.Finish.AddSeconds(4) });
    }
    private void BeginTwister(EncounterContext context, ulong caster, uint action, DateTime castStart, DateTime reportedEnd)
    {
        if (_twisterCaster != caster) _twisterCount = 0;
        else if (_twisterAction == action && Math.Abs((castStart - _twisterCastStart).TotalSeconds) <= .75) return;

        _twisterCaster = caster;
        _twisterCastStart = castStart;
        _twisterAction = action;
        if (action == DoubleTwister) ++_twisterCount;
        _twisterReportedEnd = reportedEnd;
        // Later repetitions use the short timing even if the cast feed predicts a later end.
        var shortEnd = castStart.AddSeconds(ShortTwisterSeconds);
        _twisterEnd = action == DoubleTwister && _twisterCount >= FirstShortTwister && shortEnd < reportedEnd
            ? shortEnd : reportedEnd;
        // The event duration excludes the client's final 0.3 seconds.
        var visibleEnd = reportedEnd.AddMilliseconds(-300);
        if (_twisterEnd < visibleEnd) visibleEnd = _twisterEnd;
        _twisterStart = castStart.AddTicks((visibleEnd - castStart).Ticks / 2);
        _existingTwisters.Clear();
        foreach (var actor in context.Frame.Actors)
            if (LiveTwister(actor)) _existingTwisters.Add(actor.EntityId);
    }

    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        // Native CastInfo can disappear just before the effect or spawn packet.
        // Keep the window through that gap, while releasing an actual cancel.
        if (signal is EncounterCastCancelled cancelled && cancelled.ActionId == _twisterAction &&
            cancelled.ActorId == _twisterCaster &&
            (at < _twisterEnd.AddMilliseconds(-400) || context.Frame.Events.Any(e => ReferenceEquals(e, cancelled))))
            _twisterStart = default;
        if (signal is MechanicEventPlayActionTimeline timeline && timeline.SourceId == context.BossId)
        {
            if (timeline.TimelineId == 0x1E3A) _preparing = true;
            if (_preparing && timeline.TimelineId == 0x1E43 && context.Boss is { } boss)
            {
                FinishForecast(31471);
                Predict(31471, boss.EntityId, new AOEShapeRect(50, 7.5f), Position(boss).Quantized(), boss.Rotation.Radians(), at.AddSeconds(6.9));
            }
        }
        if (signal is MechanicEventActionEffect { ActionId: 31471 } or EncounterCastCancelled { ActionId: 31471 })
        { _preparing = false; FinishForecast(31471); }
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var now = context.Frame.Now;
        Forecasts.RemoveAll(h => h.ExpiresAt is { } expires && expires <= now);
        var basic = base.Capture(context);
        var zones = new List<EncounterHazard>(basic.Hazards);
        // The normal path starts this window from cast packets. Recover it from
        // sampled actor cast progress too: packet events can be absent for one
        // repetition even while the client still reports the complete cast.
        if (context.Boss is { IsDead: false, Cast: { IsSpell: true, ActionId: DoubleTwister or DiveTwister } sampled })
        {
            var sampledStart = now.AddSeconds(-sampled.ElapsedTime);
            var sampledEnd = sampledStart.AddSeconds(sampled.TotalTime + .3);
            BeginTwister(context, context.BossId, sampled.ActionId, sampledStart, sampledEnd);
        }
        // Stay in the dedicated window through the cast/actor handoff. A missed
        // actor observation cannot leave movement locked indefinitely.
        var deadline = _twisterReportedEnd.AddSeconds(2.5);
        var window = _twisterStart != default && now >= _twisterStart && now <= deadline
            ? new EurekaTwisterWindow(_twisterStart, _twisterEnd, deadline, context.Frame.Actors
                .Where(a => LiveTwister(a) && !_existingTwisters.Contains(a.EntityId))
                .Select(Position).ToArray()) { ActionId = _twisterAction } : null;
        foreach (var cast in Casts)
        {
            if (cast.Action == 31467)
                zones.Add(new(new SDInvertedCircle(cast.Origin, 5), cast.Finish, EncounterHazardKind.Impact, cast.Caster) { ActionId = cast.Action });
        }
        foreach (var actor in context.Frame.Actors)
            if (!actor.IsDead && actor.EventState != 7)
            {
                if (actor.OID == 0x3D1E) zones.Add(Persistent(new AOEShapeCircle(5), actor));
                if (LiveTwister(actor)) zones.Add(Persistent(new AOEShapeCircle(1.5f), actor) with { ActionId = DoubleTwister });
            }
        return basic with
        {
            Hazards = zones.ToArray(),
            EurekaTwister = window,
            Knockbacks = context.Frame.EurekaDisplacementProtected
                ? basic.Knockbacks.Where(motion => motion.Source.ActionID != 31467).ToArray() : basic.Knockbacks,
            Hints = basic.Hints! with { KeepMoving = window != null }
        };
    }
}

internal sealed class Eureka50Encounter() : EurekaEncounter(new(-300, -300), new ArenaBoundsCircle(19.5f), new()
{
    [31863] = new AOEShapeCone(40, 90.Degrees()), [31861] = new AOEShapeCone(40, 90.Degrees())
})
{
    private const uint ColdThunder = 31855, ThunderousCold = 31856;
    private const uint DragonVoice = 32806, RamVoice = 32807;
    private const float TetherRange = 15;
    private const double LandingDelay = 1, FirstVoiceDelay = 3.1, SecondVoiceDelay = 6.2;
    private sealed record ChargeVoices(uint Sequence, uint First, uint Second, DateTime ReceivedAt)
    {
        internal int Resolved;
        private WPos? _origin;
        private EncounterHazard _first, _second;

        internal void Capture(List<EncounterHazard> hazards, ulong source, WPos origin, DateTime now)
        {
            if (_origin != origin)
            {
                _origin = origin;
                _first = Hazard(First, FirstVoiceDelay);
                _second = Hazard(Second, SecondVoiceDelay);
            }
            if (Resolved == 0 && now <= _first.Activation) hazards.Add(_first);
            if (Resolved < 2 && now <= _second.Activation) hazards.Add(_second);

            EncounterHazard Hazard(uint action, double delay)
            {
                var ram = action == RamVoice;
                return new(ram ? new SDCircle(origin, 9.1f) : new SDDonut(origin, 8, 40),
                    ReceivedAt.AddSeconds(delay), EncounterHazardKind.Impact, source, true)
                {
                    ActionId = action,
                    Geometry = ram ? new("circle", origin.X, origin.Z, OuterRadius: 9.1f)
                        : new("donut", origin.X, origin.Z, InnerRadius: 8, OuterRadius: 40)
                };
            }
        }
    }

    private byte _model;
    private ChargeVoices? _chargeVoices;
    private readonly HashSet<ulong> _orbs = [];
    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        base.CastStarted(context, cast);
        if (cast.Action is 31851 or 31852)
        {
            Forecasts.Clear();
            Voices(cast.Action == 31851, cast.Location, cast.Finish, cast.Finish.AddSeconds(3), cast.Caster);
        }
        if (cast.Action is ColdThunder or ThunderousCold)
        {
            // The tether target must be OUTSIDE this circle before the charge hits.
            BindBossTargetedTetherBreak(context, cast, TetherRange);
            if (cast.Caster == context.Boss?.EntityId && cast.Spell.TargetId != context.Frame.LocalPlayerId)
                cast.BindCharge(cast.Origin, 4);
        }
    }
    private void Voices(bool circleFirst, WPos pos, DateTime first, DateTime second, ulong source)
    {
        var circle = new AOEShapeCircle(9);
        var donut = new AOEShapeDonut(8, 40);
        Predict(circleFirst ? 31854u : 31853u, source, circleFirst ? circle : donut, pos, default, first);
        Predict(circleFirst ? 31853u : 31854u, source, circleFirst ? donut : circle, pos, default, second);
    }
    protected override void FrameEnded(EncounterContext context)
    {
        if (_chargeVoices is { } charge && context.Frame.Now > charge.ReceivedAt.AddSeconds(SecondVoiceDelay + 1))
            _chargeVoices = null;
        if (context.Boss is not { } boss || _model == boss.ModelState) return;
        _model = boss.ModelState;
        if (_chargeVoices == null && !Casts.Any(c => c.Caster == boss.EntityId && c.Action is ColdThunder or ThunderousCold) &&
            Forecasts.Count == 0 && _model is 4 or 5)
            Voices(_model == 4, Position(boss).Quantized(), context.Frame.Now.AddSeconds(2.4), context.Frame.Now.AddSeconds(5.5), boss.EntityId);
    }
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        if (signal is MechanicEventTether { TetherId: 17 } t && context.Actor(t.SourceId)?.OID == 0x3D9D) _orbs.Add(t.SourceId);
        if (signal is EncounterActorRemoved removed) _orbs.Remove(removed.ActorId);
        if (signal is not MechanicEventActionEffect { ActionType: 1 } e) return;
        if (e.ActionId == 31865) _orbs.Remove(e.CasterId);
        if (e.CasterId != context.Boss?.EntityId) return;
        if (e.ActionId is ColdThunder or ThunderousCold)
        {
            if (_chargeVoices?.Sequence != e.GlobalSequence)
                _chargeVoices = new(e.GlobalSequence,
                    e.ActionId == ColdThunder ? RamVoice : DragonVoice,
                    e.ActionId == ColdThunder ? DragonVoice : RamVoice,
                    e.ReceivedAt == default ? at : e.ReceivedAt);
            return;
        }
        if (_chargeVoices is { } charge && e.ActionId is DragonVoice or RamVoice)
        {
            if (e.ActionId == charge.Second) charge.Resolved = 2;
            else if (charge.Resolved == 0) charge.Resolved = 1;
            return;
        }
        if (e.ActionId is 31851 or 31852 or 31853 or 31854 or DragonVoice or RamVoice && Forecasts.Count != 0)
            Forecasts.RemoveAt(0);
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var basic = base.Capture(context);
        var hazards = new List<EncounterHazard>(basic.Hazards);
        if (context.Boss is { } boss && _chargeVoices is { Resolved: < 2 } charge &&
            context.Frame.Now >= charge.ReceivedAt.AddSeconds(LandingDelay))
        {
            // Do not route the target back until the charge has resolved. Sample the moving
            // boss's actual position, not the pre-charge cast origin or packet target location.
            charge.Capture(hazards, boss.EntityId, Position(boss), context.Frame.Now);
        }
        foreach (var actor in context.Frame.Actors)
            if (actor.OID == 0x3D9D && !actor.IsDead && (_orbs.Contains(actor.EntityId) || actor.TetherId == 17))
                hazards.Add(new(new SDCapsule(Position(actor), actor.Rotation.Radians(), 10, 6), default, EncounterHazardKind.Persistent, actor.EntityId));
        return basic with { Hazards = hazards.ToArray() };
    }
}

internal sealed class Eureka60Encounter() : EurekaEncounter(new(-600, -300), new ArenaBoundsCircle(20), new()
{
    [32795] = new AOEShapeCone(40, 45.Degrees()), [31875] = new AOEShapeCircle(13), [31874] = new AOEShapeCircle(5)
})
{
    private readonly Dictionary<ulong, DateTime> _balls = [];
    private readonly List<EncounterHazard> _swipes = [];
    private readonly HashSet<ulong> _spent = [];
    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        base.CastStarted(context, cast);
        if (cast.Action == 31867)
            _swipes.Add(new(new AOEShapeCone(40, 45.Degrees()).Distance(cast.Location, cast.Rotation),
                _swipes.Count == 0 ? cast.Finish.AddSeconds(8.7) : _swipes[0].Activation.AddSeconds(_swipes.Count * 2),
                EncounterHazardKind.Impact, cast.Caster, true) { ActionId = 31872 });
        if (cast.Action == 31876 && context.Player is { } player)
            cast.BindKnockback(player, 15, DisplacementKind.AwayFromOrigin, originFollowsCaster: true);
    }
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        if (signal is EncounterActorSpawned { Actor.OID: 0x3DA2 } spawn) _balls[spawn.Actor.EntityId] = at.AddSeconds(13);
        if (signal is EncounterActorRemoved removed) { _balls.Remove(removed.ActorId); _spent.Remove(removed.ActorId); }
        if (signal is not MechanicEventActionEffect { ActionType: 1 } effect) return;
        if (effect.ActionId is 31868 or 31869 or 31870 or 31871 or 31872 && _swipes.Count != 0) _swipes.RemoveAt(0);
        if (effect.ActionId == 31874) { _balls.Remove(effect.CasterId); _spent.Add(effect.CasterId); }
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var basic = base.Capture(context);
        var zones = new List<EncounterHazard>(basic.Hazards);
        zones.AddRange(_swipes.Take(2));
        foreach (var actor in context.Frame.Actors.Where(a => a.OID == 0x3DA2 && !a.IsDead && !_spent.Contains(a.EntityId)))
        {
            // Attach mid-phase: use its observed cast if available; otherwise retain a conservative footprint.
            var at = _balls.GetValueOrDefault(actor.EntityId, default);
            zones.Add(new(new SDCircle(Position(actor), 5), at, at == default ? EncounterHazardKind.Persistent : EncounterHazardKind.Impact, actor.EntityId) { ActionId = 31874 });
        }
        foreach (var cast in Casts.Where(c => c.Action == 31876))
            zones.Add(new(new SDInvertedCircle(cast.Origin, 5), cast.Finish, EncounterHazardKind.Impact, cast.Caster) { ActionId = cast.Action });
        return basic with { Hazards = zones.ToArray() };
    }
}
