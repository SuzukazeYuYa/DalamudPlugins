using System.Numerics;
using System.Threading;
using DeepDungeon.MechanicGeometry;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud;

/// <summary>Floor 30 live mechanic handling and background route stabilization.</summary>
internal sealed partial class EurekaBoss30Navigation
{
    private const double MaximumHorizon = 20;
    private const float RecenterBelow = 3;
    private const float PreferredWallClearance = 5;
    private sealed record Anchor(ulong Encounter, DateTime At, Vector2 Position, Vector2? Via);
    private Anchor? anchor;
    private ulong lineEncounter;
    private DateTime lineUntil;
    private Vector2? lineDestination;

    // A changing head forecast can cancel the background solver every update.
    // Resolve overlapping mechanics against a single observation on the live frame.
    internal NavigationCommand? StepLine(in NavigationRequest request)
    {
        var q = request;
        var s = q.Encounter;
        if (s is not { Territory: 1101, BossOID: 0x3D9A, BossDead: false, Arena: ArenaBoundsSquare } ||
            q.Observation is not { MovementLocked: false, ForcedMovement: false, Displacement: null } observed ||
            s.Displacement != null || s.Knockbacks.Length != 0 || s.MovingObstacles.Length != 0 ||
            s.Residence != null || s.PositionGoal != null || s.Hints is { KeepMoving: true } or
                { Goals.Length: > 0 } or { StackGoals.Length: > 0 } or { ForcedMovement: not null } or
                { Mode: not EncounterMovementMode.Normal } || !float.IsFinite(q.Speed) || q.Speed <= 0)
        {
            ResetLine();
            return null;
        }

        var feet = new WPos(q.Position.X, q.Position.Y);
        // Resolve simultaneous Dark Megaflare circles on the live frame as well.
        // Moving head forecasts otherwise repeatedly invalidate the background search.
        var liveLine = s.Hazards.Where(h => h.Activation >= q.Now &&
            (h.ActionId is 31844 or 31846 && h.Geometry is { Kind: "rect" } ||
             h.ActionId == 31850 && h.Shape is SDCircle))
            .OrderBy(h => h.Activation).ToArray();
        if (lineEncounter != s.EncounterId || q.Now > lineUntil)
        {
            ResetLine();
            lineEncounter = s.EncounterId;
        }
        if (liveLine.Any(h => h.ActionId == 31850))
        {
            lineUntil = liveLine[^1].Activation;
            lineDestination = null;
            return StepFlare(q, s, liveLine);
        }
        flarePlan = null;
        // Take the gap as soon as the advancing rank is observed, before the wing/tail cast.
        if (StepRank(q, s, liveLine) is { } cross)
        {
            ResetLine();
            return cross;
        }
        if (s.ChasingHazards.Any(c => c.TargetId == q.PlayerId && c.Remaining > 0))
            return StepChase(q, s);
        runway = null;
        if (liveLine.Length == 0)
        {
            lineDestination = null;
            return StepSideWave(q, s);
        }
        sideStep = null;
        var cutoff = liveLine[^1].Activation;
        lineUntil = cutoff;
        var horizon = (cutoff - q.Now).TotalSeconds + .35;
        var simulated = new EncounterRouteRequest(s, q.Now, q.PlayerId, q.Position, q.Goal, q.GoalRadius,
            q.Speed, default) { Observation = observed, Terrain = q.Map, Grid = q.Map };
        bool SafeTo(Vector2 point)
        {
            var terminal = new WPos(point.X, point.Y);
            if (liveLine.Any(h => h.Shape.Distance(terminal) < EncounterHintPlanner.HintMargin + .45f)) return false;
            if (!EncounterGeometry.GeometryLegal(s, q.Position, point)) return false;
            var offset = terminal - s.ArenaCenter;
            if (point != q.Position && (MathF.Max(MathF.Abs(offset.X), MathF.Abs(offset.Z)) > s.Arena.Radius - .35f ||
                q.Map is { } grid && !grid.HasStopClearance(new(point.X, 0, point.Y)))) return false;
            return Safe(simulated, MakeRoute(q, point, 0, horizon, "u30-line-escape"), horizon);
        }

        if (lineDestination is { } existing && Vector2.DistanceSquared(existing, q.Position) >
            NavigationFollower.Arrival * NavigationFollower.Arrival && SafeTo(existing))
            return new(NavigationCommandKind.Move, existing);
        lineDestination = null;
        if (SafeTo(q.Position)) return new(NavigationCommandKind.Wait, q.Position);

        // Stand well inside the lane when the deadline permits it.
        var inward = new Vector2(s.ArenaCenter.X - s.BossPosition.X, s.ArenaCenter.Z - s.BossPosition.Z);
        if (inward.Length() is >= 17 and <= 23)
        {
            var lateral = Vector2.Normalize(new Vector2(inward.Y, -inward.X));
            float x = Vector2.Dot(q.Position - new Vector2(s.ArenaCenter.X, s.ArenaCenter.Z), lateral);
            foreach (float lane in liveLine[0].ActionId == 31844
                ? new[] { MathF.CopySign(11, x), MathF.CopySign(13, x), -MathF.CopySign(11, x) }
                : new[] { 0f, MathF.CopySign(2.5f, x) })
            {
                var stop = q.Position + (lane - x) * lateral;
                if (!SafeTo(stop)) continue;
                lineDestination = stop;
                return new(NavigationCommandKind.Move, stop);
            }
        }

        var threat = liveLine.FirstOrDefault(h => h.Shape.Distance(feet) < EncounterHintPlanner.HintMargin + .45f);
        if (threat.Geometry is not { } rect) return null;
        var axis = rect.RotationRadians.Radians().ToDirection().ToVec2();
        var across = new Vector2(axis.Y, -axis.X);
        var projected = Vector2.Dot(q.Position - new Vector2(rect.OriginX, rect.OriginZ), across);
        var clearance = rect.HalfWidth + EncounterHintPlanner.HintMargin + .65f;
        var preferred = projected >= 0 ? 1f : -1f;
        foreach (float extra in new[] { 0f, 1f, 2f })
            foreach (float side in new[] { preferred, -preferred })
            {
                var lateral = across * (side * (clearance + extra) - projected);
                foreach (float along in new[] { 0f, 2f, -2f, 4f, -4f })
                {
                    var point = q.Position + lateral + along * axis;
                    if (!SafeTo(point)) continue;
                    lineDestination = point;
                    return new(NavigationCommandKind.Move, point);
                }
            }
        return null;
    }

    private static NavigationCommand? StepRank(NavigationRequest q, EncounterPlanningSnapshot s, EncounterHazard[] lines)
    {
        var center = new Vector2(s.ArenaCenter.X, s.ArenaCenter.Z);
        var axis = center - new Vector2(s.BossPosition.X, s.BossPosition.Z);
        if (axis.Length() is < 17 or > 23 || s.Hazards.Length < 6) return null;
        axis = Vector2.Normalize(axis);
        var side = new Vector2(axis.Y, -axis.X);
        // Only measured, parallel heads spanning the arena. Do not group seekers or side waves.
        var row = new List<Vector2>(10);
        foreach (var h in s.Hazards)
        {
            if (h.ActionId != 31842 || h.Predicted || h.Geometry is not { Kind: "capsule" } g ||
                h.ExpiresAt <= q.Now || Vector2.Dot(g.RotationRadians.Radians().ToDirection().ToVec2(), axis) < .99f) continue;
            var relative = new Vector2(g.OriginX, g.OriginZ) - center;
            row.Add(new(Vector2.Dot(relative,side), Vector2.Dot(relative,axis)));
        }
        if (row.Count < 6) return null;
        row.Sort((a,b) => a.X.CompareTo(b.X));
        float front = row.Min(p => p.Y);
        if (row[^1].X - row[0].X < 24 || row.Max(p => p.Y) - front > 1.5f) return null;
        float depth = Vector2.Dot(q.Position - center, axis);
        if (depth <= front - 3.2f) return null; // Already through: let the lane solver take over.
        float lateral = Vector2.Dot(q.Position - center, side);
        var gaps = new List<float>();
        float left = -s.Arena.Radius - 2;
        for (int i = 0; i <= row.Count; i++)
        {
            float right = i == row.Count ? s.Arena.Radius + 2 : row[i].X;
            if (right - left >= 7) gaps.Add((left + right) * .5f);
            left = right;
        }
        var simulation = new EncounterRouteRequest(s,q.Now,q.PlayerId,q.Position,q.Goal,q.GoalRadius,q.Speed,default)
            { Observation = q.Observation, Terrain = q.Map, Grid = q.Map };
        double deadline = lines.Length == 0 ? 12 : (lines[0].Activation - q.Now).TotalSeconds;
        double horizon = deadline + .35;
        foreach (float gap in gaps.OrderBy(x => Math.Abs(x - lateral)))
        {
            // Align outside the rank, pass through it, then turn into the safe lane.
            float turnDepth = Math.Max(-16, Math.Min(depth - .5f, front - 4));
            var through = center + gap * side + turnDepth * axis;
            var align = center + gap * side + depth * axis;
            bool aligned = Math.Abs(lateral - gap) <= .5f;
            foreach (float lane in new[] { gap, 0f, -11f, 11f, -14f, 14f })
            {
                var end = center + lane * side + turnDepth * axis;
                if (lines.Any(h => h.Shape.Distance(new(end.X,end.Y)) < EncounterHintPlanner.HintMargin + .6f)) continue;
                var route = MakeRoute(q,end,0,horizon,"u30-rank",aligned ? null : align,through);
                if (route.Points[^2].Seconds + .2 > deadline ||
                    q.Map != null && !Traversable(route,q.Map) || !Safe(simulation,route,horizon)) continue;
                var target = aligned ? through : align;
                if (Vector2.DistanceSquared(q.Position,target) < .16f) return null;
                return new(NavigationCommandKind.Move,target);
            }
        }
        return null;
    }

    internal void ResetLine()
    {
        flarePlan = null;
        runway = sideStep = null;
        lineEncounter = 0;
        lineUntil = default;
        lineDestination = null;
    }

    internal EncounterRoute Improve(in NavigationRequest request, EncounterRoute original,
        INavigationGrid? terrain, float castRemaining, CancellationToken cancellation)
    {
        var q = request;
        var s = q.Encounter;
        if (s is not { Territory: 1101, BossOID: 0x3D9A, BossDead: false, BossTargetable: true }
            || q.Region != null || terrain == null || s.EncounterId == 0 || s.Arena is not ArenaBoundsSquare
            || q.Observation is not { MovementLocked: false, ForcedMovement: false } observed
            || q.Now < s.CapturedAt || (q.Now - s.CapturedAt).TotalSeconds > .5
            || !float.IsFinite(q.Speed) || q.Speed <= 0 || !float.IsFinite(castRemaining)
            || s.Displacement != null || observed.Displacement != null || s.Knockbacks.Length != 0
            || s.MovingObstacles.Length != 0 || s.Residence != null
            || s.Hints is { KeepMoving: true }
                or { Goals.Length: > 0 } or { StackGoals.Length: > 0 }
                or { ForcedMovement: not null } or { Mode: not EncounterMovementMode.Normal }
            || EncounterHintEvaluator.Validate(s) != null) return original;
        cancellation.ThrowIfCancellationRequested();
        var savedAnchor = Volatile.Read(ref anchor);
        Vector2? retainedAnchor = savedAnchor != null && savedAnchor.Encounter == s.EncounterId &&
            savedAnchor.At <= q.Now && (q.Now - savedAnchor.At).TotalSeconds <= 1 ? savedAnchor.Position : null;
        if (!TryHorizon(s, q.Now, castRemaining, out double horizon)) return original;
        var simulated = new EncounterRouteRequest(s, q.Now, q.PlayerId, q.Position, q.Goal,
            q.GoalRadius, q.Speed, default) { Observation = observed, Terrain = terrain, Grid = terrain };
        bool InRange(Vector2 p) => Vector2.Distance(p, q.Goal) <= q.GoalRadius - .2f;
        float WallClearance(Vector2 p) => s.Arena.Radius -
            Math.Max(Math.Abs(p.X - s.ArenaCenter.X), Math.Abs(p.Y - s.ArenaCenter.Z));
        void Remember(Vector2 point, Vector2? via = null)
        {
            cancellation.ThrowIfCancellationRequested();
            var updated = new Anchor(s.EncounterId, q.Now, point, via);
            // A canceled older worker must not overwrite a more recent anchor.
            var before = Volatile.Read(ref anchor);
            while (before == null || before.At <= q.Now)
            {
                var replaced = Interlocked.CompareExchange(ref anchor, updated, before);
                if (ReferenceEquals(replaced, before)) break;
                before = replaced;
            }
        }

        // Do not truncate a proved relocation at the first safe edge and repeatedly
        // restart it when a moving hazard advances. Re-prove its remaining leg on
        // every request; no anchor survives a new danger without this proof.
        bool threatsRemain = s.ChasingHazards.Any(c => c.Remaining > 0) || s.Hazards.Any(h =>
            h.Activation != DateTime.MaxValue && (h.Kind == EncounterHazardKind.Persistent
                ? h.ExpiresAt == null || h.ExpiresAt > q.Now : h.Activation >= q.Now));
        if (castRemaining <= 0 && (threatsRemain || q.Continuation?.Reason is "u30-interior-relocation" or "u30-continue-relocation")
            && retainedAnchor is { } destination &&
            q.Continuation?.Reason is "u30-single-relocation" or "u30-cast-then-relocate" or "u30-continue-relocation"
                or "u30-interior-relocation" or "u30-detour-relocation" &&
            InRange(destination) && Vector2.DistanceSquared(q.Position, destination) > NavigationFollower.Arrival * NavigationFollower.Arrival &&
            terrain.CanStand(new(destination.X, 0, destination.Y)) && terrain.HasStopClearance(new(destination.X, 0, destination.Y)))
        {
            Vector2? via = savedAnchor!.Via;
            if (via is { } turn && (Vector2.DistanceSquared(q.Position, turn) <= NavigationFollower.Arrival * NavigationFollower.Arrival
                || Vector2.Dot(q.Position - turn, destination - turn) >= 0)) via = null;
            var continuation = MakeRoute(q, destination, 0, horizon, "u30-continue-relocation", via);
            if (Traversable(continuation, terrain) && continuation.Points[^1].Seconds <= horizon + 1e-6 && Safe(simulated, continuation, horizon))
            { Remember(destination, via); return continuation; }
        }

        // A stopped safe position wins over a more attractive grid centre.
        // Casting is never a lock: an urgent impact still invalidates this hold.
        var hold = MakeRoute(q, q.Position, 0, horizon, "u30-stable-hold");
        bool canHold = InRange(q.Position) && Safe(simulated, hold, horizon);
        // Hysteresis: make one return to an interior casting position, rather than
        // staying on the boundary until the next straight AOE and head wave overlap.
        // Optional repositioning never interrupts a currently safe cast.
        bool recenter = canHold && WallClearance(q.Position) < RecenterBelow;
        if (canHold && (!recenter || castRemaining > 0))
        { return hold; }

        var incomingHead = s.Hazards.Where(h => h is { ActionId: 31842, Geometry.Kind: "capsule" }
                && h.ExpiresAt > q.Now
                && h.Shape.Distance(new WPos(q.Position.X, q.Position.Y)) <= EncounterHintPlanner.HintMargin)
            .OrderBy(h => h.Activation).FirstOrDefault();
        Vector2? headDirection = incomingHead.Geometry is { } geometry
            ? geometry.RotationRadians.Radians().ToDirection().ToVec2() : null;
        var straightThreat = s.Hazards.Where(h => (h.ActionId is 31844 or 31846) && h.Activation >= q.Now &&
                h.Activation <= q.Now.AddSeconds(horizon) && h.Shape.Distance(new WPos(q.Position.X, q.Position.Y)) <= EncounterHintPlanner.HintMargin)
            .OrderBy(h => h.Activation).FirstOrDefault();
        Vector2? straightAxis = straightThreat.Geometry is { Kind: "rect" } rect
            ? rect.RotationRadians.Radians().ToDirection().ToVec2() : null;
        var candidates = new List<Vector2>();
        void Add(Vector2 p)
        {
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !InRange(p)
                || Vector2.DistanceSquared(p, q.Position) < .04f
                || candidates.Any(existing => Vector2.DistanceSquared(existing, p) < .09f)
                || !terrain.CanStand(new(p.X, 0, p.Y)) || !terrain.HasStopClearance(new(p.X, 0, p.Y))
                || recenter && WallClearance(p) < PreferredWallClearance) return;
            candidates.Add(p);
        }
        if (retainedAnchor is { } previous) Add(previous);
        if (headDirection is { } advance)
        {
            var across = new Vector2(advance.Y, -advance.X);
            foreach (float distance in new[] { 1f, 2f, 3f, 4f, 5f, 6f, 8f })
            {
                Add(q.Position + across * distance);
                Add(q.Position - across * distance);
            }
        }
        foreach (var point in original.Points) Add(point.Position);
        // Interior samples permit an early longer relocation that clears several waves.
        // Actual arena/obstacle tests, not this sampling lattice, determine legality.
        for (float x = -18; x <= 18; x += 3)
            for (float z = -18; z <= 18; z += 3)
                Add(new(s.ArenaCenter.X + x, s.ArenaCenter.Z + z));
        foreach (float distance in new[] { 1.5f, 3f, 6f, 9f, 12f, 18f, 24f, 30f, 36f, 42f })
            for (int direction = 0; direction < 16; direction++)
            {
                float angle = direction * MathF.Tau / 16;
                Add(q.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance);
            }
        float Rank(Vector2 p)
        {
            float clearance = float.PositiveInfinity;
            foreach (var hazard in s.Hazards)
                if (hazard.Activation != DateTime.MaxValue)
                    clearance = Math.Min(clearance, hazard.Shape.Distance(new(p.X, p.Y)) - EncounterHintPlanner.HintMargin);
            float rank = Vector2.Distance(q.Position, p) + Math.Max(0, 1.25f - clearance) * 8
                + Math.Max(0, PreferredWallClearance - WallClearance(p)) * 10;
            if (headDirection is { } advance)
                rank += 4 * MathF.Abs(Vector2.Dot(p - q.Position, advance));
            if (straightAxis is { } axis)
                rank += 7 * MathF.Abs(Vector2.Dot(p - q.Position, axis));
            // Candidate ordering only: a long chase needs a head start before the
            // first impact. Near-only sampling spends its budget on doomed points.
            foreach (var chase in s.ChasingHazards)
                if (chase.TargetId == q.PlayerId && chase.Remaining > 0)
                {
                    float required = chase.NextStepDistance + (chase.Remaining - 1) * chase.StepDistance
                        + chase.Radius + q.Speed * (float)EncounterHintPlanner.ImpactLeadSeconds
                        + EncounterHintPlanner.HintMargin + 1;
                    rank += Math.Max(0, required - Vector2.Distance(p,
                        new(chase.PreviousPosition.X, chase.PreviousPosition.Z))) * 10;
                }
            return rank;
        }
        candidates = candidates.OrderBy(Rank).ToList();
        if (retainedAnchor is { } retained && candidates.Remove(retained)) candidates.Insert(0, retained);

        // Prefer completing the current cast, but only when the complete delayed route
        // still has zero predicted hits. Otherwise immediately try an urgent move.
        var delays = straightAxis == null && castRemaining is > 0 and <= 10
            ? new[] { (double)castRemaining + .1, 0d } : new[] { 0d };
        foreach (double delay in delays)
        {
            int evaluated = 0;
            foreach (var point in candidates)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!terrain.CanTraverse(new(q.Position.X, 0, q.Position.Y), new(point.X, 0, point.Y))) continue;
                var route = MakeRoute(q, point, delay, horizon,
                    recenter ? "u30-interior-relocation" : delay > 0 ? "u30-cast-then-relocate" : "u30-single-relocation");
                if (route.Points[^1].Seconds > horizon + 1e-6) continue;
                double arrival = route.Points[^2].Seconds;
                var terminal = EncounterHintEvaluator.EvaluateSegment(s, point, point, arrival, horizon, q.Now);
                if (!terminal.GeometryValid || terminal.Hits != 0 || terminal.Exposure > 1e-6) continue;
                if (++evaluated > 32) break;
                if (!Safe(simulated, route, horizon)) continue;
                Remember(point);
                return route;
            }
        }

        // A straight endpoint search cannot pass around a head that blocks the
        // covered half of the arena. Try one explicit turn; both legs and the
        // terminal hold must pass the same unchanged full-forecast simulator.
        // This is bounded, never a sequence of tiny endpoint corrections.
        var turns = new List<Vector2>();
        foreach (var point in original.Points) turns.Add(point.Position);
        for (float x = -12; x <= 12; x += 6)
            for (float z = -12; z <= 12; z += 6)
                turns.Add(new(s.ArenaCenter.X + x, s.ArenaCenter.Z + z));
        int detoursEvaluated = 0;
        foreach (var end in candidates.Take(16))
        {
            cancellation.ThrowIfCancellationRequested();
            foreach (var via in turns.Distinct().OrderBy(p => Vector2.Distance(q.Position, p) + Vector2.Distance(p, end)))
            {
                cancellation.ThrowIfCancellationRequested();
                if (Vector2.DistanceSquared(q.Position, via) < 1 || Vector2.DistanceSquared(end, via) < 1
                    || !InRange(via) || !terrain.CanStand(new(via.X, 0, via.Y))) continue;
                var route = MakeRoute(q, end, 0, horizon, "u30-detour-relocation", via);
                if (!Traversable(route, terrain) || route.Points[^1].Seconds > horizon + 1e-6) continue;
                var terminal = EncounterHintEvaluator.EvaluateSegment(s, end, end, route.Points[^2].Seconds, horizon, q.Now);
                if (!terminal.GeometryValid || terminal.Hits != 0 || terminal.Exposure > 1e-6) continue;
                if (++detoursEvaluated > 32) return canHold ? hold : original;
                if (!Safe(simulated, route, horizon)) continue;
                Remember(end, via);
                return route;
            }
        }
        return canHold ? hold : original;
    }

    private static EncounterRoute MakeRoute(in NavigationRequest request, Vector2 end,
        double delay, double horizon, string reason, Vector2? via = null, Vector2? crossing = null)
    {
        var q = request;
        var points = new List<EncounterRoutePoint> { new(q.Position, 0) };
        double arrival = delay;
        if (delay > 0) points.Add(new(q.Position, delay) { CommandVelocity = Vector2.Zero });
        Vector2 from = q.Position;
        float initialSpeed = delay > 0 ? 0 : q.Observation!.Value.Velocity.Length();
        foreach (var next in crossing is { } gap
            ? via is { } align ? new[] { align, gap, end } : new[] { gap, end }
            : via is { } turn ? new[] { turn, end } : new[] { end })
        {
            var delta = next - from;
            float distance = delta.Length();
            if (distance <= 1e-6f) continue;
            arrival += q.Observation!.Value.Motion.TravelSeconds(distance, initialSpeed, q.Speed);
            points.Add(new(next, arrival) { CommandVelocity = delta / distance * q.Speed });
            initialSpeed = q.Speed;
            from = next;
        }
        points.Add(new(end, Math.Max(horizon, arrival + 1e-4)) { CommandVelocity = Vector2.Zero });
        return new(q.Encounter!.EncounterId, q.Now, EncounterRouteKind.Ready,
            points.ToArray(), 0, 0, 0, reason) { AllowCorrection = false };
    }

    private static bool Traversable(EncounterRoute route, INavigationGrid terrain)
    {
        for (int i = 1; i < route.Points.Length; i++)
        {
            var a = route.Points[i - 1].Position;
            var b = route.Points[i].Position;
            if (!terrain.CanTraverse(new(a.X, 0, a.Y), new(b.X, 0, b.Y))) return false;
        }
        return true;
    }

    private static bool Safe(in EncounterRouteRequest q, EncounterRoute route, double horizon)
    {
        var check = EncounterCandidateValidator.Evaluate(q, route.Points, horizon);
        return check is { GeometryValid: true, Complete: true, Violations: 0,
            StartsExposed: false, StaleChase: false, TimingUnresolved: false } && check.Exposure <= 1e-6;
    }

    private static bool TryHorizon(EncounterPlanningSnapshot snapshot, DateTime now, float castRemaining, out double horizon)
    {
        horizon = Math.Max(3, Math.Max(0, castRemaining) + .5);
        foreach (var hazard in snapshot.Hazards)
        {
            if (hazard.Activation != default && hazard.Activation != DateTime.MaxValue)
                horizon = Math.Max(horizon, (hazard.Activation - now).TotalSeconds + .5);
            if (hazard.ExpiresAt is { } end && end != DateTime.MaxValue)
                horizon = Math.Max(horizon, (end - now).TotalSeconds + .5);
        }
        foreach (var chase in snapshot.ChasingHazards)
        {
            if (chase.Remaining <= 0) continue;
            if (chase.NextActivation == DateTime.MaxValue || chase.Remaining > 5) return false;
            horizon = Math.Max(horizon, (chase.NextActivation - now).TotalSeconds
                + (chase.Remaining - 1) * chase.Interval + .5);
        }
        return double.IsFinite(horizon) && horizon <= MaximumHorizon;
    }
}
