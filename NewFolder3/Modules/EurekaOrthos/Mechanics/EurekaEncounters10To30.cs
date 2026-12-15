using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

// Geometry/actions/timings ported from the previous U host's pinned DD10–DD30 modules.
internal sealed class Eureka10Encounter() : EurekaEncounter(new(-300, -300), new ArenaBoundsSquare(19.5f), new()
{
    [31478] = new AOEShapeCircle(10), [32700] = new AOEShapeCircle(10), [31479] = new AOEShapeCircle(20)
});

internal sealed class Eureka20Encounter() : EurekaEncounter(new(-300, -300), new ArenaBoundsCircle(19.5f), new()
{
    [32547] = new AOEShapeRect(40, 2.5f), [32864] = new AOEShapeCone(50, 15.Degrees())
})
{
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        if (signal is not MechanicEventActionEffect { ActionType: 1 } effect) return;
        if (effect.ActionId == 32864 && Forecasts.Count != 0)
        {
            // Helpers cast the real breath; match spatially, not by dragon entity.
            var p = context.Actor(effect.CasterId) is { } helper ? Position(helper) : new(effect.TargetPos.X, effect.TargetPos.Z);
            int idx = Forecasts.FindIndex(h => h.Shape.Distance(p) <= 0);
            if (idx >= 0) Forecasts.RemoveAt(idx); else Forecasts.RemoveAt(0);
        }
        if (effect.ActionId != 32552 || context.Actor(effect.CasterId) is not { OID: 0x3E78 } dragon) return;
        var pos = Position(dragon);
        var facing = dragon.Rotation.Radians();
        if ((pos - Center).LengthSq() > 625)
        {
            bool diagonal = Enumerable.Range(0, 4).Any(i => facing.AlmostEqual((45 + 90 * i).Degrees(), Angle.DegToRad));
            pos += (diagonal ? 22.627417f : 22) * facing.ToDirection();
        }
        pos = new(MathF.Round(pos.X * 2) * .5f, MathF.Round(pos.Z * 2) * .5f);
        if (pos == new WPos(-315, -315)) pos = new(-315.5f, -315.5f);
        Predict(32864, dragon.EntityId, new AOEShapeCone(50, 15.Degrees()), pos, facing, at.AddSeconds(9.6));
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        // Only the next simultaneous wave is risky, just as in the old module.
        var first = Forecasts.Count == 0 ? DateTime.MinValue : Forecasts.Min(h => h.Activation);
        var snapshot = base.Capture(context);
        return snapshot with { Hazards = snapshot.Hazards.Where(h => !h.Predicted || h.Activation < first.AddSeconds(1)).ToArray() };
    }
}

internal sealed class Eureka30Encounter() : EurekaEncounter(new(-300, -300), new ArenaBoundsSquare(19.5f), new()
{
    [31850] = new AOEShapeCircle(6), [31844] = new AOEShapeRect(40, 8), [31846] = new AOEShapeRect(40, 8)
})
{
    private readonly EncounterChaseSequence _chase = new(197, 31847, 31848, 31848, 6, 6, 2, 5);
    private const uint HeadHitAction = 31842;
    private const float HeadLength = 6, HeadRadius = 2;
    private const double SweepStep = .35, InitialSweepStep = .2;
    private readonly record struct HeadTrack(WPos Position, WDir Facing, DateTime At, float Speed);
    private readonly Dictionary<ulong, HeadTrack> _headTracks = [];
    private DateTime _visualStart;
    private bool _sawLineHelpers;

    private void CaptureHead(MechanicActorSnapshot head, DateTime now, List<EncounterHazard> hazards)
    {
        var position = Position(head);
        var facing = head.Rotation.Radians().ToDirection();
        if (!_headTracks.TryGetValue(head.EntityId, out var track) || now < track.At
            || now - track.At > TimeSpan.FromSeconds(.7) || facing.Dot(track.Facing) < .97f)
            track = new(position, facing, now, 0);
        else if ((now - track.At).TotalSeconds >= .2)
        {
            var delta = position - track.Position;
            var speed = delta.Dot(facing) / (float)(now - track.At).TotalSeconds;
            // Observed advancing waves travel at about 3y/s. Discard teleports,
            // stalled actors and motion that does not agree with their facing.
            track = new(position, facing, now,
                speed is >= 1.5f and <= 4.5f && MathF.Abs(delta.Cross(facing)) < .4f ? speed : 0);
        }
        _headTracks[head.EntityId] = track;
        if (track.Speed == 0)
        {
            hazards.Add(new(new SDCapsule(position, facing, HeadLength, HeadRadius),
                default, EncounterHazardKind.Persistent, head.EntityId)
            {
                ActionId = HeadHitAction,
                Geometry = new("capsule", position.X, position.Z, head.Rotation,
                    OuterRadius: HeadRadius, LengthFront: HeadLength)
            });
            return;
        }

        // Bound prediction to a short, rolling horizon. Each time window covers
        // the whole motion through it, including a margin for sample jitter.
        float speedMin = MathF.Max(0, track.Speed - .45f);
        float speedMax = track.Speed + .45f;
        for (int i = 0; i < 11; i++)
        {
            // Use the observed footprint at time zero, then cover successive windows.
            double start = i == 0 ? 0 : InitialSweepStep + (i - 1) * SweepStep;
            double end = InitialSweepStep + i * SweepStep;
            float back = speedMin * (float)start;
            var origin = position + facing * back;
            if (MathF.Abs(origin.X - Center.X) > 21 || MathF.Abs(origin.Z - Center.Z) > 21)
            {
                if ((origin - Center).Dot(facing) > 0) break;
            }
            float length = HeadLength + speedMax * (float)end - back;
            hazards.Add(new(new SDCapsule(origin, facing, length, HeadRadius), now.AddSeconds(start),
                EncounterHazardKind.Persistent, head.EntityId, i > 0)
            {
                ExpiresAt = now.AddSeconds(end),
                ActionId = HeadHitAction,
                Geometry = new("capsule", origin.X, origin.Z, head.Rotation,
                    OuterRadius: HeadRadius, LengthFront: length)
            });
        }
    }

    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        base.CastStarted(context, cast);
        _chase.CastStarted(context, cast);
    }
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        _chase.Observe(context, signal, at);
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var snapshot = base.Capture(context);
        var now = context.Frame.Now;
        var lineCasts = Casts.Where(c => c.Action is 31844 or 31846)
            .ToDictionary(c => (c.Caster, c.Action));
        var hazards = snapshot.Hazards.Select(h =>
        {
            if (h.ActionId == 31850 && h.Shape is SDCircle circle)
                return h with { Geometry = new("circle", circle.Center.X, circle.Center.Z, 0, OuterRadius: circle.Radius) };
            if (!lineCasts.TryGetValue((h.SourceId, h.ActionId), out var cast)) return h;
            var impact = h.Activation;
            if (context.Actor(cast.Caster)?.Cast is { } live && live.ActionId == cast.Action)
            {
                var sampledImpact = now.AddSeconds(Math.Max(0, live.TotalTime - live.ElapsedTime) + .3);
                if (sampledImpact < impact) impact = sampledImpact;
            }
            return h with { Activation = impact, Geometry = LineGeometry(cast.Location, cast.Rotation) };
        }).ToList();
        if (Casts.FirstOrDefault(c => c.Caster == context.BossId && c.Action is 31843 or 31845) is { } visual)
        {
            if (_visualStart != visual.Start)
            {
                _visualStart = visual.Start;
                _sawLineHelpers = false;
            }
            var action = visual.Action + 1;
            _sawLineHelpers |= lineCasts.Values.Any(c => c.Action == action);
            var inward = Center - visual.Origin;
            // The visual starts the mechanic. If its helpers are not yet visible,
            // project their center lane (tail) or the two lanes 12 yalms either side (wing).
            if (!_sawLineHelpers && now <= visual.Finish && inward.Length() is >= 17 and <= 23)
            {
                var axis = inward.Normalized();
                var rotation = Angle.FromDirection(axis);
                var lateral = new WDir(axis.Z, -axis.X);
                foreach (var offset in action == 31844 ? new[] { 0f } : new[] { -12f, 12f })
                {
                    var origin = visual.Origin + offset * lateral;
                    hazards.Add(new(new SDRect(origin, axis, 40, 0, 8), visual.Finish,
                        EncounterHazardKind.Impact, visual.Caster, true)
                    { ActionId = action, Geometry = LineGeometry(origin, rotation) });
                }
            }
        }
        var heads = context.Frame.Actors.Where(a => a.OID == 0x3D9B && a.AnimState1 == 1 && !a.IsDead).ToArray();
        foreach (var head in heads)
        {
            if (float.IsFinite(head.Rotation) && float.IsFinite(head.Position.X) && float.IsFinite(head.Position.Z))
                CaptureHead(head, now, hazards);
        }
        foreach (var id in _headTracks.Keys.ToArray())
            if (!heads.Any(head => head.EntityId == id)) _headTracks.Remove(id);
        return _chase.Capture(context, snapshot with { Hazards = hazards.ToArray() });
    }

    private static EncounterHazardGeometry LineGeometry(WPos origin, Angle rotation) =>
        new("rect", origin.X, origin.Z, rotation.Rad, LengthFront: 40, HalfWidth: 8);
}
