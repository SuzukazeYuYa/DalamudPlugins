using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

internal sealed class Eureka99Encounter() : EurekaEncounter(new(-600, -300), new ArenaBoundsCircle(19.5f), new()
{
    [31327] = new AOEShapeCircle(10), [31328] = new AOEShapeDonut(5, 40),
    [31342] = new AOEShapeCone(80, 22.5f.Degrees()), [32701] = new AOEShapeRect(40, 4),
    [31339] = new AOEShapeDonutSector(2, 7, 90.Degrees()), [31340] = new AOEShapeDonutSector(7, 12, 90.Degrees()),
    [31341] = new AOEShapeDonutSector(17, 22, 90.Degrees()), [31344] = new AOEShapeCircle(8),
    [31346] = new AOEShapeCircle(6), [31347] = new AOEShapeCircle(6)
})
{
    private readonly List<Angle> _blades = [];
    private readonly List<EncounterHazard> _iceCrosses = [];
    private int _caliburni;
    private bool? _nextIce;
    private DateTime _bladeAt;
    private bool _returnCastSeen;
    private DateTime _outboundAt, _outboundUntil;
    private PositionGoal? _receipt;
    private (Angle First, Angle Last) _edges;
    private (bool FireLeft, Angle Facing, DateTime At)? _divide;

    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        base.CastStarted(context, cast);
        switch (cast.Action)
        {
            case 31333:
                _blades.Clear();
                // 31334 lands together just after 31333 finishes. A persistent wall
                // traps a player between adjacent blades and permits a zero-hit hold.
                // Reserve the native 300ms effect offset as movement margin.
                _outboundAt = cast.Finish.AddSeconds(-0.3);
                _outboundUntil = cast.Finish.AddSeconds(3);
                int count = _caliburni == 0 ? 10 : 5;
                for (int i = 0; i < count; i++)
                {
                    var facing = cast.Rotation + ((_caliburni == 0 ? -45 : -20) + 10 * i).Degrees();
                    for (int j = 0; j < (_caliburni == 0 ? 1 : 3); j++) _blades.Add(facing + (120 * j).Degrees());
                }
                _caliburni++;
                _bladeAt = default;
                _returnCastSeen = false;
                _receipt = null;
                _nextIce = null;
                break;
            case 32701 when _blades.Count != 0 && !_returnCastSeen:
                _bladeAt = cast.Finish.AddSeconds(3.4);
                break;
            case 31353 when _blades.Count != 0 && !_returnCastSeen && _nextIce == null:
                // The elemental pattern includes a forge between the visual and the return.
                // On its own the same visual also opens the fight, without any swords.
                _bladeAt = cast.Finish.AddSeconds(13);
                break;
            case 31329 or 31330:
                _nextIce = cast.Action == 31330;
                if (_blades.Count != 0 && !_returnCastSeen)
                    _bladeAt = cast.Finish.AddSeconds(5.9);
                break;
            case 31335 or 31336 or 31337 when _blades.Count != 0 && !_returnCastSeen:
                // All swords resolve together. Use one clock for the batch, including
                // the final 0.3 s as movement margin rather than extra travel time.
                _returnCastSeen = true;
                _bladeAt = cast.Finish.AddSeconds(-0.3);
                break;
            case 31349 or 31350:
                // The central line normally starts alongside the visual. Seed the
                // return timing if its helper start is missing. The real cast wins.
                if (_blades.Count != 0 && _bladeAt == default) _bladeAt = cast.Finish.AddSeconds(5.1);
                _divide = (cast.Action == 31350, cast.Rotation, cast.Finish.AddSeconds(1.9));
                break;
            case 31346:
                foreach (var angle in new[] { 45.Degrees(), 90.Degrees() })
                    _iceCrosses.Add(new(new AOEShapeCross(40, 2.5f).Distance(cast.Location, angle),
                        cast.Finish.AddSeconds(5.2), EncounterHazardKind.Impact, cast.Caster, true) { ActionId = 31348 });
                break;
        }
    }
    protected override void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime at)
    {
        // The sampler also synthesizes cancellation as a cast hands off to
        // its effect. Only real early cancellations should discard the floor split.
        if (signal is EncounterCastCancelled { ActionId: 31349 or 31350 } &&
            _divide is { } split && at < split.At.AddSeconds(-2.4) &&
            context.Frame.Events.Any(e => ReferenceEquals(e, signal))) _divide = null;
        if (signal is not MechanicEventActionEffect { ActionType: 1 } e) return;
        if (e.ActionId == 31351) _divide = null;
        if (e.ActionId is 31331 or 31332) _nextIce = null;
        // Steelstrike 1 ends the outbound sweep. Its directions are still
        // needed for Steelstrike 2 and the elemental return.
        if (e.ActionId == 31334) _outboundUntil = default;
        if (e.ActionId is 31335 or 31336 or 31337) _blades.Clear();
        if (e.ActionId == 31348 && _iceCrosses.Count != 0) _iceCrosses.RemoveAt(0);
    }
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var basic = base.Capture(context);
        var zones = new List<EncounterHazard>(basic.Hazards);
        _iceCrosses.RemoveAll(h => context.Frame.Now > h.Activation.AddSeconds(2));
        zones.AddRange(_iceCrosses.Take(6));
        var statuses = context.Player!.Statuses;
        bool ice = statuses.Any(s => s.Id == 3411), fire = statuses.Any(s => s.Id == 3410);
        if (_divide is { } expired && context.Frame.Now > expired.At.AddSeconds(1)) _divide = null;
        if (_divide is { } unknown && ice == fire)
        {
            // No reliable element yet. The middle eight metres are always lethal.
            zones.Add(new(new AOEShapeRect(20, 4, 20).Distance(Center, unknown.Facing),
                unknown.At, EncounterHazardKind.Impact, context.BossId, true) { ActionId = 32701 });
        }
        else if (_divide is { } divide)
        {
            bool condition = divide.FireLeft ? fire : ice;
            var offset = 4 * (divide.Facing + 90.Degrees()).ToDirection();
            var sign = condition ? 1 : -1;
            var dangerOrigin = condition ? Center + offset : Center - offset;
            var safeOrigin = condition ? Center - offset : Center + offset;
            zones.Add(new(new AOEShapeCone(40, 90.Degrees()).Distance(dangerOrigin, divide.Facing + (sign * 90).Degrees()),
                divide.At, EncounterHazardKind.Impact, context.BossId, true) { ActionId = 31351 });
            zones.Add(new(new AOEShapeCone(40, 90.Degrees(), invertForbiddenZone: true).Distance(safeOrigin, divide.Facing - (sign * 90).Degrees()),
                divide.At, EncounterHazardKind.Impact, context.BossId, true) { ActionId = 31351 });
        }
        PositionGoal? goal = null;
        bool returning = _bladeAt != default;
        if (returning && context.Frame.Now > _bladeAt.AddSeconds(1)) _blades.Clear();
        if (_blades.Count != 0 && (returning || context.Frame.Now < _outboundUntil))
        {
            bool swap = returning && ice != fire && (_nextIce is true && ice || _nextIce is false && fire);
            var safe = new List<Angle>();
            if (swap)
            {
                // Opposite-element edge blades are intentional status receipts.
                ushort extra = _nextIce == true ? (ushort)0x219 : (ushort)0x21A;
                // Keep the generated fan order. Numeric sorting cuts a fan crossing
                // +/-pi in half. Repeated observations of one lane count only once.
                var directions = context.Frame.Actors.Where(a => a.OID == 0x3CFD && !a.IsDead &&
                    a.Statuses.Any(s => s.Id == 2552 && s.Extra == extra))
                    .Select(a => a.Rotation.Radians()).ToArray();
                foreach (var lane in _blades)
                    if (directions.Any(angle => lane.AlmostEqual(angle, Angle.DegToRad))) safe.Add(lane);
                // Only a complete five-sword group identifies the two outer lanes.
                // The helpers can turn or lose their status during the charge.
                if (_receipt != null)
                    safe = [_edges.First, _edges.Last];
                else if (safe.Count == 5 && Math.Abs((safe[^1] - safe[0]).Normalized().Rad) <= 41.Degrees().Rad)
                    safe = [safe[0], safe[^1]];
                else safe.Clear();
            }
            var bladeShape = new AOEShapeRect(20, 2, returning ? 20 : 0);
            var impact = returning ? _bladeAt : _outboundAt;
            foreach (var facing in _blades)
                if (!safe.Any(a => a.AlmostEqual(facing, Angle.DegToRad)))
                    zones.Add(new(bladeShape.Distance(Center, facing), impact,
                        EncounterHazardKind.Impact, context.BossId, true)
                    { ActionId = returning ? 31335u : 31334u, ExpiresAt = returning ? null : _outboundUntil });
            if (safe.Count == 2)
            {
                // NavigationFollower compares goal identity between snapshots while
                // waiting for the status. Reuse the immutable region for this pair.
                if (_receipt?.Deadline != _bladeAt || _edges != (safe[0], safe[1]))
                {
                    _edges = (safe[0], safe[1]);
                    // Aim inside the lane, away from the adjacent swords and the arena wall.
                    // Merely touching the 2 m edge can miss after movement stops.
                    _receipt = new(new SDUnion(safe.SelectMany(a => new ShapeDistance[]
                    {
                        new SDRect(Center + 17.5f * a.ToDirection(), a, 1, 1, 0.65f),
                        new SDRect(Center - 17.5f * a.ToDirection(), a, 1, 1, 0.65f)
                    }).ToArray()),
                        _bladeAt) { RequiresStatusReceipt = true };
                }
                goal = _receipt;
            }
        }
        return basic with { Hazards = zones.ToArray(), PositionGoal = goal };
    }
}
