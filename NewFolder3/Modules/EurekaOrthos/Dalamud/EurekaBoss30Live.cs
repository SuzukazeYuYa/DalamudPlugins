using System.Numerics;
using DeepDungeon.MechanicGeometry;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud;

internal sealed partial class EurekaBoss30Navigation
{
    private sealed record FlarePlan(Vector2 End, Vector2? Turn, int Contacts, DateTime At);
    private FlarePlan? flarePlan;
    private Vector2? runway, sideStep;
    private const float Stop = NavigationFollower.Arrival;

    private static EncounterRouteRequest Simulation(NavigationRequest q, EncounterPlanningSnapshot s) =>
        new(s, q.Now, q.PlayerId, q.Position, q.Goal, q.GoalRadius, q.Speed, default)
        { Observation = q.Observation, Grid = q.Map, Terrain = q.Map };

    private static bool Walkable(NavigationRequest q, EncounterRoute route)
    {
        var end = route.Points[^1].Position;
        return q.Map == null || q.Map.HasStopClearance(new(end.X, 0, end.Y)) && Traversable(route, q.Map);
    }

    private static NavigationCommand Command(Vector2 feet, Vector2 target) =>
        Vector2.DistanceSquared(feet,target) <= Stop * Stop
            ? new(NavigationCommandKind.Wait, feet) : new(NavigationCommandKind.Move, target);

    // One head has multiple successive swept capsules. Score the path only during
    // each capsule's lifetime and count distinct actors, not prediction samples.
    private readonly record struct Sweep(EncounterHazard Hazard, double Begin, double End);
    private static int Contacts(Sweep[][] heads, Vector2 from, Vector2? via, Vector2 end,
        double turnAt, double arrive, int limit)
    {
        int contacts = 0;
        foreach (var head in heads)
        {
            foreach (var sweep in head)
            {
                if (!(via is { } turn && Touch(sweep, from, turn, 0, turnAt)) &&
                    !Touch(sweep, via ?? from, end, turnAt, arrive) &&
                    !(sweep.End >= arrive && sweep.Hazard.Shape.Distance(new(end.X, end.Y)) <= EncounterHintPlanner.HintMargin))
                    continue;
                if (++contacts > limit) return contacts;
                break;
            }
        }
        return contacts;

        static bool Touch(Sweep h, Vector2 a, Vector2 b, double start, double finish)
        {
            if (finish <= start || h.Begin > finish || h.End < start) return false;
            var lo = (float)Math.Max(0, (h.Begin - start) / (finish - start));
            var hi = (float)Math.Min(1, (h.End - start) / (finish - start));
            var mid = Vector2.Lerp(a, b, (lo + hi) * .5f);
            float length = (hi - lo) * Vector2.Distance(a,b);
            if (h.Hazard.Shape.Distance(new(mid.X,mid.Y)) > EncounterHintPlanner.HintMargin + length * .5f) return false;
            int steps = Math.Max(1, (int)MathF.Ceiling(length * 4));
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector2.Lerp(a,b,lo + (hi-lo)*i/steps);
                if (h.Hazard.Shape.Distance(new(p.X,p.Y)) <= EncounterHintPlanner.HintMargin) return true;
            }
            return false;
        }
    }

    private NavigationCommand? StepFlare(NavigationRequest q, EncounterPlanningSnapshot s, EncounterHazard[] impacts)
    {
        double deadline = (impacts[0].Activation - q.Now).TotalSeconds;
        double horizon = (impacts[^1].Activation - q.Now).TotalSeconds + .35;
        if (horizon > MaximumHorizon) return null;
        var observed = q.Observation!.Value;
        double Travel(float distance) => distance == 0 ? 0 :
            observed.Motion.TravelSeconds(distance, observed.Velocity.Length(), q.Speed);
        var center = new Vector2(s.ArenaCenter.X, s.ArenaCenter.Z);
        // Fresh seekers aim before their velocity is measurable. During the flare
        // include the possible forward sweep, replacing it as soon as motion is known.
        var fresh = s.Hazards.Where(h => h.ActionId == 31842 && h.ExpiresAt == null &&
            h.Geometry is { Kind: "capsule" } && !h.Predicted).ToArray();
        if (fresh.Length != 0)
        {
            var expanded = new List<EncounterHazard>(s.Hazards);
            foreach (var h in fresh)
            {
                var g = h.Geometry!;
                for (double at = .2; at < Math.Min(3.5,horizon); at += .2)
                {
                    var length = g.LengthFront + 3.45f*(float)(at+.2);
                    expanded.Add(new(new SDCapsule(new(g.OriginX,g.OriginZ),g.RotationRadians.Radians(),
                        length,g.OuterRadius),q.Now.AddSeconds(at),EncounterHazardKind.Persistent,h.SourceId,true)
                        { ActionId = 31842, ExpiresAt = q.Now.AddSeconds(at+.2) });
                }
            }
            s = s with { Hazards = expanded.ToArray() };
        }
        var heads = s.Hazards.Where(h => h.ActionId == 31842 && h.Shape is SDCapsule &&
                h.Activation <= q.Now.AddSeconds(horizon) && !(h.ExpiresAt <= q.Now))
            .GroupBy(h => h.SourceId).Select(g => g.Select(h => new Sweep(h,
                Math.Max(0, (h.Activation - q.Now).TotalSeconds),
                Math.Min(horizon, ((h.ExpiresAt ?? DateTime.MaxValue) - q.Now).TotalSeconds))).ToArray()).ToArray();
        var sim = Simulation(q,s);
        float Clearance(Vector2 p)
        {
            float margin = float.PositiveInfinity;
            foreach (var h in impacts)
            {
                margin = Math.Min(margin,h.Shape.Distance(new(p.X,p.Y)));
                if (margin <= EncounterHintPlanner.HintMargin) break;
            }
            return margin;
        }

        if (Clearance(q.Position) >= 1.1f && Safe(sim,MakeRoute(q,q.Position,0,horizon,"u30-flare-hold"),horizon))
        {
            flarePlan = null;
            return Command(q.Position,q.Position);
        }
        // Retain a proved turn until it has actually been reached. A new helper,
        // a changed sweep or slower movement can invalidate it on any frame.
        if (flarePlan is { } saved && saved.At <= q.Now && saved.Contacts == 0)
        {
            var turn = saved.Turn is { } v && Vector2.Distance(v,q.Position) > Stop ? saved.Turn : null;
            var end = turn == null && Vector2.Distance(saved.End,q.Position) <= Stop ? q.Position : saved.End;
            var route = MakeRoute(q,end,0,horizon,"u30-flare-continue",turn);
            if (Clearance(end) >= .85f && route.Points[^2].Seconds <= Math.Max(0,deadline - .16) &&
                Walkable(q,route) && Safe(sim,route,horizon))
            {
                flarePlan = saved with { Turn = turn };
                return Command(q.Position,turn ?? end);
            }
        }

        flarePlan = null;
        var options = new List<(Vector2 End, float Score)>();
        void Add(Vector2 p)
        {
            float length = Vector2.Distance(p,q.Position);
            if (length > 0 && (length <= Stop || Travel(length) > deadline - .16)) return;
            float margin = Clearance(p);
            if (margin < .85f) return;
            var d = Vector2.Abs(p-center);
            float wall = s.Arena.Radius - Math.Max(d.X,d.Y);
            if (wall < .45f && length > 0) return;
            float penalty = 3 * Math.Max(0, 1.6f-margin) + 1.4f * Math.Max(0, 3-wall);
            options.Add((p, length == 0 ? -1 : length + penalty));
        }
        Add(q.Position);
        // Sample the whole reachable square, not just the first cluster of exits.
        float reach = Math.Max(0, (float)deadline * q.Speed);
        for (int i = -38; i <= 38; i++)
        {
            float x = center.X + i * .5f;
            if (Math.Abs(x-q.Position.X) > reach) continue;
            for (int j = -38; j <= 38; j++)
            {
                var p = new Vector2(x,center.Y + j * .5f);
                if (Vector2.DistanceSquared(p,q.Position) <= reach*reach) Add(p);
            }
        }
        options.Sort((a,b) => a.Score.CompareTo(b.Score));
        // Nuclear impacts, terrain, chase and lane constraints are never relaxed.
        // If already caught, avoid a second head instead of discarding every exit.
        var withoutHeads = heads.Length == 0 ? sim : Simulation(q,s with
            { Hazards = s.Hazards.Where(h => h.ActionId != 31842 || h.Shape is not SDCapsule).ToArray() });
        int unavoidable = heads.Count(group => group.Any(h => h.Begin == 0 &&
            h.Hazard.Shape.Distance(new(q.Position.X,q.Position.Y)) <= EncounterHintPlanner.HintMargin));
        float bestScore = float.PositiveInfinity;
        bool Try(Vector2 end, Vector2? via, float score)
        {
            double first = via is { } turn ? Travel(Vector2.Distance(q.Position,turn)) : 0;
            double arrival = via is { } v ? first + Vector2.Distance(v,end)/q.Speed : Travel(Vector2.Distance(q.Position,end));
            if (arrival > Math.Max(0,deadline-.16)) return false;
            int count = Contacts(heads,q.Position,via,end,first,arrival,flarePlan?.Contacts ?? int.MaxValue);
            if (flarePlan is { } old && (count > old.Contacts || count == old.Contacts && score >= bestScore)) return false;
            var route = MakeRoute(q,end,0,horizon,"u30-flare",via);
            if (!Walkable(q,route) || !Safe(count == 0 ? sim : withoutHeads,route,horizon)) return false;
            flarePlan = new(end,via,count,q.Now);
            bestScore = score;
            return count == unavoidable;
        }

        foreach (var option in options)
            if (Try(option.End,null,option.Score)) return Command(q.Position,option.End);

        // A bend can pass behind a moving head. Spread the detour trials across
        // exits rather than spending every attempt in the nearest half-metre.
        var sectors = new HashSet<(int,int)>();
        foreach (var (end, score) in options)
        {
            var delta = end - q.Position;
            if (delta.LengthSquared() < 4 || delta.LengthSquared() < reach*reach*.65f &&
                !sectors.Add(((int)MathF.Floor(delta.X),(int)MathF.Floor(delta.Y)))) continue;
            var normal = Vector2.Normalize(new Vector2(delta.Y,-delta.X));
            foreach (float along in new[] { .6f, .35f })
            foreach (float offset in new[] { 1.5f,-1.5f,2.75f,-2.75f,3.25f,-3.25f,4.5f,-4.5f })
            {
                var turn = q.Position + along*delta + normal*offset;
                if (Try(end,turn,score + Math.Abs(offset))) return Command(q.Position,turn);
            }
        }
        return flarePlan is { } best ? Command(q.Position,best.Turn ?? best.End) : null;
    }

    private NavigationCommand? StepSideWave(NavigationRequest q, EncounterPlanningSnapshot s)
    {
        var advance = new Vector2(s.ArenaCenter.X-s.BossPosition.X,s.ArenaCenter.Z-s.BossPosition.Z);
        if (advance.Length() is < 17 or > 23) return null;
        advance = Vector2.Normalize(advance);
        var feet = new WPos(q.Position.X,q.Position.Y);
        var lateral = s.Hazards.Where(h => h.ActionId == 31842 && h.ExpiresAt > q.Now &&
            h.Geometry is { Kind: "capsule" } g &&
            Math.Abs(Vector2.Dot(g.RotationRadians.Radians().ToDirection().ToVec2(),advance)) < .1f).ToArray();
        if (lateral.Length == 0) { sideStep = null; return null; }
        var sim = Simulation(q,s);
        lineUntil = q.Now.AddSeconds(.5);
        bool Clear(Vector2 p)
        {
            var route = MakeRoute(q,p,0,3.8,"u30-cross-side");
            return Walkable(q,route) && Safe(sim,route,3.8);
        }
        if (sideStep is { } saved && Vector2.Distance(saved,q.Position) > Stop && Clear(saved))
            return Command(q.Position,saved);
        sideStep = null;
        if (!lateral.Any(h => h.Shape.Distance(feet) < 1)) return null;
        float depth = Vector2.Dot(q.Position-new Vector2(s.ArenaCenter.X,s.ArenaCenter.Z),advance);
        foreach (float distance in new[] { 3.5f, 5f, 7f, 9f, 12f })
            foreach (float sign in new[] { -MathF.CopySign(1,depth), MathF.CopySign(1,depth) })
            {
                var end = q.Position + advance * (distance*sign);
                if (!Clear(end)) continue;
                sideStep = end;
                return Command(q.Position,end);
            }
        return null;
    }

    private NavigationCommand? StepChase(NavigationRequest q, EncounterPlanningSnapshot s)
    {
        var chase = s.ChasingHazards.First(c => c.TargetId == q.PlayerId && c.Remaining > 0);
        if (!TryHorizon(s,q.Now,0,out var horizon) || chase.NextActivation < q.Now) return null;
        lineUntil = q.Now.AddSeconds(horizon);
        var sim = Simulation(q,s);
        bool Clear(Vector2 p)
        {
            var route = MakeRoute(q,p,0,horizon,"u30-chase");
            return route.Points[^2].Seconds <= horizon && Walkable(q,route) && Safe(sim,route,horizon);
        }
        if (runway is { } goal && Clear(Vector2.Distance(goal,q.Position) <= Stop ? q.Position : goal))
            return Command(q.Position,goal);
        runway = null;
        if (Clear(q.Position)) return Command(q.Position,q.Position);
        var origin = new Vector2(chase.PreviousPosition.X,chase.PreviousPosition.Z);
        var center = new Vector2(s.ArenaCenter.X,s.ArenaCenter.Z);
        float need = chase.NextStepDistance + (chase.Remaining - 1)*chase.StepDistance + chase.Radius + 1.8f;
        // Plan for the last hit immediately. Favour a straight run across the
        // arena with space left for the following wing/tail. Never turn back.
        var options = new List<(Vector2 Point,float Score)>();
        for (int i = 0; i < 32; i++)
        {
            float a = i * MathF.Tau/32;
            var dir = new Vector2(MathF.Cos(a),MathF.Sin(a));
            if (Vector2.Dot(q.Position-origin,dir) < -.1f) continue;
            for (float d = 2; d <= 52; d++)
            {
                var p = q.Position + dir*d;
                var rel = Vector2.Abs(p-center);
                float wall = s.Arena.Radius - Math.Max(rel.X,rel.Y);
                if (wall < .8f) break;
                if (Vector2.Distance(origin,p) < need) continue;
                options.Add((p,d + 3*Math.Max(0,4-wall)));
                break;
            }
        }
        foreach (var (point,_) in options.OrderBy(o => o.Score))
        {
            if (!Clear(point)) continue;
            runway = point;
            return Command(q.Position,point);
        }
        return null; // A corner may require the background multi-turn solver.
    }
}

