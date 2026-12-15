using System.Numerics;
using DeepDungeon.MechanicGeometry;
using DeepDungeon.Fsd.Dalamud;
using MasterPlayer.MechanicRuntime;

internal static class EurekaBoss30Checks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        var now = new DateTime(2026, 11, 27, 1, 0, 0, DateTimeKind.Utc);
        EncounterPlanningSnapshot Snapshot() => new(1101, 123, 0x3D9A, now,
            new(-300, 0, -320), 19, true, false, new(-300, -300), new ArenaBoundsSquare(19.5f), [], [], [], []);
        NavigationRequest Request(EncounterPlanningSnapshot snapshot, Vector2? position = null)
        {
            var p = position ?? new Vector2(-300, -300);
            return new(now, p, new(-300, -320), 44, 6, null, snapshot)
                { PlayerId = 456, Observation = new(p, Vector2.Zero, now, NavigationMotion.Instant) };
        }
        EncounterRoute Original(NavigationRequest q) => new(123, now, EncounterRouteKind.Ready,
            [new(q.Position, 0), new(q.Position + Vector2.UnitX, .2), new(q.Position + Vector2.UnitX, 15)], 0, 0, 0, "original");
        var terrain = new ArenaTerrain();
        EncounterRoute Improve(NavigationRequest q, float cast = 0) =>
            new EurekaBoss30Navigation().Improve(q, Original(q), terrain, cast, default);
        void Safe(NavigationRequest q, EncounterRoute route)
        {
            var horizon = route.Points[^1].Seconds;
            var simulation = new EncounterRouteRequest(q.Encounter!, q.Now, q.PlayerId, q.Position, q.Goal,
                q.GoalRadius, q.Speed, default) { Observation = q.Observation, Terrain = terrain, Grid = terrain };
            var assessment = EncounterCandidateValidator.Evaluate(simulation, route.Points, horizon);
            Check(assessment.Complete && assessment.GeometryValid && assessment.Violations == 0 && assessment.Exposure == 0,
                "replacement must pass unchanged full-forecast simulation");
            Check(!route.AllowCorrection, "U30 candidates must not snap the character to a grid endpoint");
        }
        var q = Request(Snapshot());
        var held = Improve(q);
        Check(held.Reason == "u30-stable-hold" && held.Points.All(p => p.Position == q.Position), "safe current position prevents grid-centre microsteps");
        Safe(q, held);

        var flareDriver = new EurekaBoss30Navigation();
        var corner = new Vector2(-315.37762f, -318.2765f);
        EncounterHazard Flare(float x, float z) => new(new SDCircle(new(x,z),6), now.AddSeconds(2.2),
            EncounterHazardKind.Impact, 89) { ActionId = 31850 };
        // Recorded U30 corner position and remaining time; synthetic overlapping circles.
        var burst = Snapshot() with { Hazards = [Flare(-313,-318), Flare(-307,-317), Flare(-318,-310)] };
        var fq = Request(burst, corner) with { Map = terrain };
        var flee = flareDriver.StepLine(fq);
        Check(flee is { Kind: NavigationCommandKind.Move } &&
            burst.Hazards.All(h => h.Shape.Distance(new(flee.Value.Target.X, flee.Value.Target.Y)) > .6f) &&
            Vector2.Distance(corner, flee.Value.Target) / 6 < 2.02f, "U30 overlapping Megaflares leave corner in time");
        var safeStop = flee!.Value.Target;
        var squeezedHead = new EncounterHazard(new SDCapsule(new(safeStop.X,safeStop.Y),new WDir(0,1),6,2),
            now.AddSeconds(1.8),EncounterHazardKind.Persistent,90,true)
            { ActionId = 31842, ExpiresAt = now.AddSeconds(2.5),
              Geometry = new("capsule",safeStop.X,safeStop.Y,0,OuterRadius:2,LengthFront:6) };
        var squeezed = burst with { Hazards = [..burst.Hazards,squeezedHead] };
        var constrained = flareDriver.StepLine(fq with { Encounter = squeezed });
        Check(constrained == null || constrained.Value.Kind == NavigationCommandKind.Move &&
            !squeezedHead.Shape.Contains(new(constrained.Value.Target.X,constrained.Value.Target.Y)),
            "U30 corner with blocked exit must change route or release to timed solver");
        var openBurst = Snapshot() with { Hazards = [Flare(-300,-300),Flare(-304,-300)] };
        var openRequest = Request(openBurst) with { Map = terrain };
        var openDriver = new EurekaBoss30Navigation();
        var firstStop = openDriver.StepLine(openRequest)!.Value.Target;
        var seeker = new EncounterHazard(new SDCapsule(new(firstStop.X,firstStop.Y),new WDir(0,1),6,2),
            now.AddSeconds(1.8),EncounterHazardKind.Persistent,90,true)
            { ActionId = 31842, ExpiresAt = now.AddSeconds(2.5),
              Geometry = new("capsule",firstStop.X,firstStop.Y,0,OuterRadius:2,LengthFront:6) };
        var blockedBurst = openBurst with { Hazards = [..openBurst.Hazards,seeker] };
        var alternate = openDriver.StepLine(openRequest with { Encounter = blockedBurst });
        Check(alternate is { Kind: NavigationCommandKind.Move } &&
            !seeker.Shape.Contains(new(alternate.Value.Target.X,alternate.Value.Target.Y)),
            "U30 moving head forecast invalidates first Megaflare escape");
        Check(flareDriver.StepLine(Request(burst,safeStop) with { Map = terrain })?.Kind == NavigationCommandKind.Wait,
            "U30 hold outside every live flare");
        Check(flareDriver.StepLine(Request(Snapshot(),safeStop)) == null, "U30 release after burst");
        var trapped = new EncounterHazard(new SDCapsule(new(-300,-300),new WDir(0,1),6,2),
            now, EncounterHazardKind.Persistent,80) { ActionId = 31842, ExpiresAt = now.AddSeconds(.3) };
        var overlapping = openBurst with { Hazards = [..openBurst.Hazards,trapped] };
        var bail = new EurekaBoss30Navigation().StepLine(Request(overlapping) with { Map = terrain });
        Check(bail is { Kind: NavigationCommandKind.Move } &&
            openBurst.Hazards.All(h => h.Shape.Distance(new(bail.Value.Target.X,bail.Value.Target.Y)) > .6f),
            "U30 already inside a head still escapes both lethal impacts");
        Check(new EurekaBoss30Navigation().StepLine(Request(overlapping) with { Map = new ArenaTerrain(true) }) == null,
            "U30 contact fallback cannot bypass terrain");
        var lateralHead = new EncounterHazard(new SDCapsule(new(-303,-300),new WDir(1,0),6,2),
            now.AddSeconds(1.4), EncounterHazardKind.Persistent,81,true)
            { ActionId = 31842, ExpiresAt = now.AddSeconds(2.6),
              Geometry = new("capsule",-303,-300,MathF.PI/2,OuterRadius:2,LengthFront:6) };
        var sideMove = new EurekaBoss30Navigation().StepLine(Request(Snapshot() with { Hazards = [lateralHead] }));
        Check(sideMove is { Kind: NavigationCommandKind.Move } && Math.Abs(sideMove.Value.Target.X+300)<.1f &&
            Math.Abs(sideMove.Value.Target.Y+300)>3, "U30 sidesteps across a lateral wave");
        var wing = new EncounterHazard(new AOEShapeRect(40, 8).Distance(new(-300, -300), 0f.Radians()),
            now.AddSeconds(2), EncounterHazardKind.Impact, 123, true)
        { ActionId = 31846, Geometry = new("rect", -300, -300, 0, LengthFront: 40, HalfWidth: 8) };
        var wingRequest = Request(Snapshot() with { Hazards = [wing] });
        var wingRoute = Improve(wingRequest);
        Check(wingRoute.Reason is "u30-single-relocation" or "u30-cast-then-relocate" &&
            MathF.Abs(wingRoute.Points[^1].Position.X - wingRequest.Position.X) > 2,
            "U30 wing or tail forecast selects one lateral escape before impact");
        Safe(wingRequest, wingRoute);

        // Two heads travel along +Z with the observed U30 spacing. Staying in
        // place will be unsafe shortly, and the neighbour blocks the right side.
        var feet = new Vector2(-309, -300);
        MechanicActorSnapshot Actor(ulong id, uint oid, float x, float z, byte animation = 0) =>
            new(id, oid, 0, 0, "test", 0, 2, 0, 0, 0, new(x, 0, z), 0, 1,
                100, 100, 0, 0, 0, true, oid == 0, false, true, 0, 0, 0, 0, 0, 0, animation, 0, 0, 0, null, []);
        // Repeat both spells in the same encounter, once before helpers appear and once with
        // live helper data. The real late-tail start position was over 5 yalms inside the line.
        var lineContext = new EncounterContext();
        var lineDriver = new EurekaBoss30Navigation();
        var boss = Actor(123, 0x3D9A, -300, -320);
        foreach (var log in Eureka30Replays.Cases)
        {
            var replay = new EncounterContext();
            var driver = new EurekaBoss30Navigation();
            var position = log.Start;
            var velocity = log.Velocity;
            float margin = -100;
            int moves = 0, touches = 0, reversals = 0;
            double clearedAt = 0;
            var impact = now.AddSeconds(log.Deadline);
            var circles = log.Centers.Select((p,i) => new EncounterHazard(new SDCircle(new(p.X,p.Y),6),
                impact,EncounterHazardKind.Impact,(ulong)(1000+i)) { ActionId = 31850 }).ToArray();
            Check(circles.Length == 15 && log.Angles.Length == (log.Label == "wipe" ? 9 : 6), "U30 replay integrity");
            // Recover initial measured speed from the first logged sweep length.
            var warm = log.Angles.Select((a,j) => Actor((ulong)(200+j),0x3D9B,
                log.Frames[0][1+2*j] - .25f*log.InitialSpeed[j]*MathF.Sin(a),
                log.Frames[0][2+2*j] - .25f*log.InitialSpeed[j]*MathF.Cos(a),1) with { Rotation = a });
            replay.Update(new(now.AddSeconds(-.25),1101,899,456,123,[],[],
                [Actor(456,0,position.X,position.Y),boss,..warm]));
            replay.Capture();
            for (int i = 0; i < log.Frames.Length; i++)
            {
                var row = log.Frames[i];
                var tick = now.AddSeconds(row[0]);
                var heads = log.Angles.Select((a,j) =>
                    Actor((ulong)(200+j),0x3D9B,row[1+2*j],row[2+2*j],1) with { Rotation = a })
                    .Where(actor => actor.Position.X != 0).ToArray();
                replay.Update(new(tick,1101,899,456,123,[],[],
                    [Actor(456,0,position.X,position.Y),boss,..heads]));
                var frame = replay.Capture()!;
                if (frame.Hazards.Any(h => !h.Predicted && h.Shape.Distance(new(position.X,position.Y)) <= 0)) touches++;
                frame = frame with { Hazards = [..circles,..frame.Hazards] };
                var request = Request(frame,position) with { Now = tick, Map = terrain,
                    Observation = new(position,velocity,tick,NavigationMotion.Instant) };
                var cmd = driver.StepLine(request);
                double dt = (i+1 < log.Frames.Length ? log.Frames[i+1][0] : log.Deadline) - row[0];
                if (cmd is { Kind: NavigationCommandKind.Move } move)
                {
                    var delta = move.Target-position;
                    var direction = Vector2.Normalize(delta);
                    if (Vector2.Dot(direction,velocity) < -3 && i != 0) reversals++;
                    velocity = direction * request.Speed;
                    position += direction * Math.Min(delta.Length(),(float)dt*request.Speed);
                    moves++;
                }
                else velocity = Vector2.Zero;
                margin = circles.Min(h => h.Shape.Distance(new(position.X,position.Y)));
                if (margin < .6f) clearedAt = row[0]+dt;
                Check(terrain.CanStand(new(position.X,0,position.Y)), "U30 replay stays on arena");
            }
            Console.WriteLine($"U30 replay {log.Label}: {log.Frames.Length} frames, {moves} moves, end {position}, clearance {margin:F2}, head frames {touches}, reversals {reversals}, last unsafe {clearedAt:F2}/{log.Deadline:F2}");
            Check(moves > 0 && margin >= .6f && clearedAt <= log.Deadline-.15, "U30 log replay must clear every circle before impact");
            Check(touches == 0, "U30 replay must avoid all observed head footprints");
            Check(reversals == 0, "U30 replay must not oscillate");
        }

        var tailStart = new Vector2(-302.7465f, -310.5f);
        var wingStart = new Vector2(-286.10522f, -282.5f);
        MechanicCastSnapshot Spell(uint action, MechanicActorSnapshot actor) =>
            new(action, true, actor.EntityId, 0, actor.Position, 6, false);
        for (int round = 0; round < 6; ++round)
        {
            var tick = now.AddSeconds(10 * round);
            var tail = round % 2 == 0;
            var start = tail ? tailStart : wingStart;
            var visual = tail ? 31843u : 31845u;
            var helperX = tail ? -300 : -288;
            var helpers = tail ? new[] { Actor(20, 0x233C, helperX, -320) }
                : new[] { Actor(20, 0x233C, helperX, -320), Actor(21, 0x233C, -312, -320) };
            EncounterPlanningSnapshot LineFrame(double seconds, Vector2 position, bool casting, bool haveHelpers)
            {
                lineContext.Update(new(tick.AddSeconds(seconds), 1101, 899, 456, 123, [], [],
                    [Actor(456, 0, position.X, position.Y), boss with { Cast = casting
                        ? Spell(visual, boss) with { ElapsedTime = (float)seconds } : null },
                    .. helpers.Select(h => h with { Cast = casting && haveHelpers
                        ? Spell(visual + 1, h) with { ElapsedTime = (float)seconds } : null }),
                    Actor(30, 0x3D9B, -312, -296 + 3 * (float)seconds, 1)]));
                return lineContext.Capture()!;
            }
            NavigationCommand? LineStep(EncounterPlanningSnapshot frame, Vector2 pos) => lineDriver.StepLine(
                Request(frame, pos) with { Now = frame.CapturedAt,
                    Observation = new(pos, Vector2.Zero, frame.CapturedAt, NavigationMotion.Instant) });
            var initial = LineFrame(0, start, true, round >= 2);
            Check(initial.Hazards.Count(h => h.ActionId == visual + 1) == helpers.Length,
                $"U30 round {round + 1}: danger lanes already available at cast start");
            var initialMove = LineStep(initial, start);
            Check(initialMove is { Kind: NavigationCommandKind.Move },
                $"U30 round {round + 1}: immediate movement before the background plan finishes");
            var destination = initialMove!.Value.Target;
            Check(MathF.Abs(destination.Y - start.Y) < .01f && (destination.X < start.X),
                $"U30 round {round + 1}: move sideways into the safe lane");
            var midway = Vector2.Lerp(start, destination, .4f);
            var confirmed = LineFrame(.5, midway, true, true);
            Check(confirmed.Hazards.Count(h => h.ActionId == visual + 1 && !h.Predicted) == helpers.Length &&
                confirmed.Hazards.All(h => h.ActionId != visual + 1 || !h.Predicted),
                $"U30 round {round + 1}: helpers replace the visual forecast");
            Check(confirmed.Hazards.Any(h => h.ActionId == 31842 && h.Predicted),
                $"U30 round {round + 1}: the moving head forecast is refreshed during the cast");
            Check(LineStep(confirmed, midway) == initialMove, $"U30 round {round + 1}: keep the same destination");
            Check(LineStep(LineFrame(2, destination, true, true), destination) is { Kind: NavigationCommandKind.Wait },
                $"U30 round {round + 1}: stand after reaching safety, with the cast still active");
            Check(LineStep(LineFrame(6.4, destination, false, false), destination) == null,
                $"U30 round {round + 1}: release control after the impact");
        }

        // U30 09:11:24 UTC: eight parallel heads, opening between x=-314 and -302.
        var rankContext = new EncounterContext();
        var rankDriver = new EurekaBoss30Navigation();
        var back = new Vector2(-299.94608f,-285.6568f);
        EncounterPlanningSnapshot Rank(double t)
        {
            var heads = new[] {-14,-18,-2,2,18,14,6,10}.Select((x,i) =>
                Actor((ulong)(70+i),0x3D9B,-300+x,-315+3*(float)t,1));
            rankContext.Update(new(now.AddSeconds(t),1101,899,456,123,[],[],
                [Actor(456,0,back.X,back.Y),boss,..heads]));
            return rankContext.Capture()!;
        }
        Rank(-.25);
        var wave = Rank(0);
        var align = rankDriver.StepLine(Request(wave,back));
        Check(align is { Kind: NavigationCommandKind.Move } && Math.Abs(align.Value.Target.X + 308)<.1f,
            "U30 approach gap before telegraph, never park at rear");
        var cross = rankDriver.StepLine(Request(wave,align!.Value.Target));
        Check(cross is { Kind: NavigationCommandKind.Move } && cross.Value.Target.Y < -310,
            "U30 advance through gap toward boss");
        Rank(4.75);
        var rankAtLine = Rank(5);
        foreach (bool tail in new[] { true,false })
        {
            EncounterHazard Lane(float x) => new(new SDRect(new(x,-320), new WDir(0,1),40,0,8),
                now.AddSeconds(6),EncounterHazardKind.Impact,77)
                { ActionId = tail ? 31844u : 31846u, Geometry = new("rect",x,-320,0,LengthFront:40,HalfWidth:8) };
            var moved = rankAtLine;
            var lineRank = moved with { Hazards = [.. moved.Hazards,Lane(tail ? -300 : -312),Lane(tail ? -300 : -288)] };
            var late = lineRank with { CapturedAt = now, Hazards = lineRank.Hazards.Select(h => h.ActionId == 31842
                ? h with { Activation = h.Activation.AddSeconds(-5), ExpiresAt = h.ExpiresAt?.AddSeconds(-5) } : h).ToArray() };
            var through = rankDriver.StepLine(Request(late,new(-308,-286)));
            Check(through is { Kind: NavigationCommandKind.Move } && through.Value.Target.Y < -303,
                "U30 cross before dodging line");
            var after = rankDriver.StepLine(Request(late,new(-308,-305)));
            Check(after is { Kind: NavigationCommandKind.Move } &&
                (tail ? after.Value.Target.X < -308 : Math.Abs(after.Value.Target.X+300)<4),
                "U30 dodge wing/tail on boss side");
        }
        var context = new EncounterContext();
        EncounterPlanningSnapshot Capture(double seconds, float headZ, byte anim = 1)
        {
            context.Update(new(now.AddSeconds(seconds), 1101, 899, 456, 123, [], [],
                [Actor(456, 0, feet.X, feet.Y), Actor(123, 0x3D9A, -300, -320),
                 Actor(10, 0x3D9B, -310, headZ, anim), Actor(11, 0x3D9B, -306, headZ, anim)]));
            return context.Capture() ?? throw new Exception("U30 encounter not captured");
        }
        var untracked = Capture(-.25, -311.75f);
        Check(!untracked.Hazards.Any(h => h.Predicted), "U30 does not guess motion from one observation");
        var advancing = Capture(0, -311);
        Check(advancing.Hazards.Any(h => h.ActionId == 31842 && h.Predicted && h.ExpiresAt > h.Activation
            && h.Shape.Contains(new(feet.X, feet.Y))), "U30 predicts the moving head reaching the player's position");
        var lateral = Request(advancing, feet);
        var escape = Improve(lateral);
        var stop = escape.Points[^1].Position;
        Check(MoveLegs(escape) == 1 && stop.X < feet.X - 2 && MathF.Abs(stop.Y - feet.Y) < .15f,
            $"U30 steps left once instead of along the wave or into the adjacent head: {escape.Reason}, {stop}, {MoveLegs(escape)}");
        Safe(lateral, escape);
        var afterWave = Capture(.25, -310.25f, 0);
        Check(!afterWave.Hazards.Any(h => h.ActionId == 31842), "U30 retires the forecast when the head animation ends");

        // Recorded 09:28-09:33 run: all seven non-auto hits were within 2m
        // of the square boundary. Do not wait there for the next head/line overlap.
        float WallGap(Vector2 p) => 19.5f - Math.Max(Math.Abs(p.X + 300), Math.Abs(p.Y + 300));
        var edgeRequest = Request(Snapshot(), new(-306.5f, -281.05f));
        var recenter = Improve(edgeRequest);
        Check(recenter.Reason == "u30-interior-relocation" && WallGap(recenter.Points[^1].Position) >= 5,
            "safe boundary position makes one validated return with room for the next mechanic");
        Check(MoveLegs(recenter) == 1, "interior recovery does not introduce a succession of microsteps");
        Safe(edgeRequest, recenter);
        var edgeCasting = Improve(edgeRequest, 2);
        Check(edgeCasting.Reason == "u30-stable-hold", "optional recentering does not interrupt a safe cast");
        var edgePlanner = new EurekaBoss30Navigation();
        var leavingWall = edgePlanner.Improve(edgeRequest, Original(edgeRequest), terrain, 0, default);
        var halfWay = Vector2.Lerp(edgeRequest.Position, leavingWall.Points[^1].Position, .65f);
        var towardInterior = edgeRequest with { Now = now.AddSeconds(.2), Position = halfWay, Continuation = leavingWall,
            Encounter = edgeRequest.Encounter! with { CapturedAt = now.AddSeconds(.2) },
            Observation = edgeRequest.Observation!.Value with { Position = halfWay, At = now.AddSeconds(.2) } };
        var keptInterior = edgePlanner.Improve(towardInterior, Original(towardInterior), terrain, 0, default);
        Check(keptInterior.Reason == "u30-continue-relocation" && keptInterior.Points[^1].Position == leavingWall.Points[^1].Position,
            "recenter keeps its safe interior endpoint instead of stopping halfway");
        Safe(towardInterior, keptInterior);

        var interiorBlocked = Request(Snapshot() with { Hazards = [new(
            new SDRect(new(-300, -300), new WDir(1, 0), 40, 40, 16), now, EncounterHazardKind.Persistent)] },
            new(-300, -281));
        var necessaryEdge = Improve(interiorBlocked);
        Check(necessaryEdge.Reason == "u30-stable-hold", "a wall preference never moves into a currently unsafe interior");
        Safe(interiorBlocked, necessaryEdge);

        var aroundHead = Request(Snapshot() with { Hazards = [
            new(new SDRect(new(-320, -300), new WDir(0, 1), 40, 40, 24), now.AddSeconds(6), EncounterHazardKind.Persistent),
            new(new SDRect(new(-300, -312), new WDir(1, 0), 40, 40, 10), now.AddSeconds(6), EncounterHazardKind.Persistent),
            new(new SDRect(new(-300, -288), new WDir(1, 0), 40, 40, 10), now.AddSeconds(6), EncounterHazardKind.Persistent)
        ] }, new(-312, -300));
        var headTerrain = new ArenaTerrain(obstacle: new(-304, -300));
        var detourPlanner = new EurekaBoss30Navigation();
        var detour = detourPlanner.Improve(aroundHead, Original(aroundHead), headTerrain, 0, default);
        Check(detour.Reason == "u30-detour-relocation" && MoveLegs(detour) == 2,
            "a blocked straight escape can go around a head with one explicit turn");
        var detourRequest = new EncounterRouteRequest(aroundHead.Encounter!, now, 456, aroundHead.Position,
            aroundHead.Goal, aroundHead.GoalRadius, aroundHead.Speed, default)
            { Observation = aroundHead.Observation, Terrain = headTerrain, Grid = headTerrain };
        var detourAssessment = EncounterCandidateValidator.Evaluate(detourRequest, detour.Points, detour.Points[^1].Seconds);
        Check(detourAssessment is { GeometryValid: true, Complete: true, Violations: 0, Exposure: 0 },
            "both detour legs and the final hold must satisfy the full forecast and terrain");
        var onFirstLeg = Vector2.Lerp(aroundHead.Position, detour.Points[1].Position, .1f);
        var detourProgress = aroundHead with { Now = now.AddSeconds(.1), Position = onFirstLeg, Continuation = detour,
            Encounter = aroundHead.Encounter! with { CapturedAt = now.AddSeconds(.1) },
            Observation = aroundHead.Observation!.Value with { Position = onFirstLeg, At = now.AddSeconds(.1) } };
        var keptTurn = detourPlanner.Improve(detourProgress, Original(detourProgress), headTerrain, 0, default);
        Check(keptTurn.Reason == "u30-continue-relocation" && MoveLegs(keptTurn) == 2
            && keptTurn.Points[1].Position == detour.Points[1].Position,
            "a safe detour retains its intermediate turn instead of reversing at each replan");
        Check(EncounterCandidateValidator.Evaluate(detourRequest with { Now = detourProgress.Now,
            Position = onFirstLeg, Snapshot = detourProgress.Encounter!, Observation = detourProgress.Observation },
            keptTurn.Points, keptTurn.Points[^1].Seconds) is { GeometryValid: true, Complete: true, Violations: 0, Exposure: 0 },
            "a retained detour must still pass the updated complete forecast");

        var waves = Snapshot() with { Hazards = [
            new(new SDCircle(new(-300, -300), 6), now.AddSeconds(2), EncounterHazardKind.Impact),
            new(new SDCircle(new(-291, -300), 6), now.AddSeconds(4), EncounterHazardKind.Impact)] };
        q = Request(waves);
        var merged = Improve(q);
        Check(merged.Reason == "u30-single-relocation", "several known circles can share one relocation");
        Check(MoveLegs(merged) == 1, "merged wave route has exactly one walking leg and a standing tail");
        Safe(q, merged);
        var urgent = Improve(q, 3);
        Check(urgent.Reason == "u30-single-relocation", "imminent impact overrides the requested cast wait");
        Safe(q, urgent);
        var delayedRequest = Request(waves with { Hazards = [
            waves.Hazards[0] with { Activation = now.AddSeconds(7) },
            waves.Hazards[1] with { Activation = now.AddSeconds(9) }] });
        var delayed = Improve(delayedRequest, 2);
        Check(delayed.Reason == "u30-cast-then-relocate" && delayed.Points[1].Position == q.Position,
            "nonurgent relocation may finish the existing cast only after a full-route proof");
        Safe(delayedRequest, delayed);
        var inertia = q with { Observation = q.Observation!.Value with { Motion = new NavigationMotion(12) } };
        var inertiaRoute = Improve(inertia);
        Check(inertiaRoute.Reason == "u30-single-relocation", "single relocation accounts for measured acceleration");
        Safe(inertia, inertiaRoute);
        var planner = new EurekaBoss30Navigation();
        var first = planner.Improve(q, Original(q), terrain, 0, default);
        var movingPosition = Vector2.Lerp(q.Position, first.Points[^1].Position, .2f);
        var progressing = q with { Now = now.AddSeconds(.1), Position = movingPosition,
            Encounter = waves with { CapturedAt = now.AddSeconds(.1) }, Continuation = first,
            Observation = q.Observation!.Value with { Position = movingPosition, At = now.AddSeconds(.1),
                Velocity = Vector2.Normalize(first.Points[^1].Position - q.Position) * q.Speed } };
        var continuing = planner.Improve(progressing, Original(progressing), terrain, 0, default);
        Check(continuing.Reason == "u30-continue-relocation" && continuing.Points[^1].Position == first.Points[^1].Position,
            "a replan preserves a still-safe relocation instead of stopping early and restarting");
        Safe(progressing, continuing);
        var arrived = progressing with { Position = first.Points[^1].Position,
            Observation = progressing.Observation!.Value with { Position = first.Points[^1].Position, Velocity = Vector2.Zero } };
        Check(planner.Improve(arrived, Original(arrived), terrain, 0, default).Reason == "u30-stable-hold",
            "reaching the retained anchor produces a stable casting window");
        var newDanger = q with { Now = now.AddSeconds(.1), Encounter = waves with { CapturedAt = now.AddSeconds(.1),
            Hazards = [.. waves.Hazards, new(new SDCircle(new(first.Points[^1].Position.X, first.Points[^1].Position.Y), 5),
                now.AddSeconds(2), EncounterHazardKind.Impact)] } };
        var revised = planner.Improve(newDanger, Original(newDanger), terrain, 0, default);
        Check(revised.Reason != "original" && revised.Points[^1].Position != first.Points[^1].Position,
            "new hazard invalidates an old anchor instead of preserving it blindly");
        Safe(newDanger, revised);
        Check(new EurekaBoss30Navigation().Improve(q, Original(q), new ArenaTerrain(true), 0, default).Reason == "original",
            "a common endpoint cannot authorize walking through a blocked path");

        var chase = new EncounterChaser(456, new(-315, -300), new(-315, -300), 6, 0, 6, 5, now.AddSeconds(5), 2);
        q = Request(Snapshot() with { ChasingHazards = [chase], Chasers = [chase] }, new(-315, -300));
        var chaseDriver = new EurekaBoss30Navigation();
        var run = chaseDriver.StepLine(q);
        Check(run is { Kind: NavigationCommandKind.Move } && Vector2.Distance(run.Value.Target,q.Position)>30,
            "U30 direct chase driver plans all five hits from first cast");
        var midRun = Vector2.Lerp(q.Position,run!.Value.Target,.25f);
        Check(chaseDriver.StepLine(Request(q.Encounter!,midRun)) == run, "U30 keeps chase direction");
        Check(chaseDriver.StepLine(Request(Snapshot())) == null, "U30 releases runway after final hit");
        var combined = Improve(q);
        Check(combined.Reason == "u30-single-relocation" && MoveLegs(combined) == 1,
            "five-hit chase can use one early longer move instead of one escape for each hit");
        Check(Vector2.Distance(combined.Points[^1].Position, q.Position) > 25,
            "chase endpoint accounts for subsequent advances, not only the first circle");
        Safe(q, combined);

        foreach (var unsupported in new[] { Snapshot() with { Territory = 1099, BossOID = 0x3D54 },
            Snapshot() with { Territory = 1100, BossOID = 0x3E77 }, Snapshot() with { BossDead = true },
            Snapshot() with { BossTargetable = false }, Snapshot() with { CapturedAt = now.AddSeconds(-1) },
            Snapshot() with { CapturedAt = now.AddSeconds(1) } })
        {
            var request = Request(unsupported); var original = Original(request);
            Check(ReferenceEquals(new EurekaBoss30Navigation().Improve(request, original, terrain, 0, default), original),
                "other bosses, completion and invalid observations retain the original planner");
        }
        var impossible = Request(Snapshot() with { Hazards = [
            new(new SDCircle(new(-300, -300), 100), now.AddSeconds(1), EncounterHazardKind.Impact)] });
        var fallback = Improve(impossible);
        Check(fallback.Reason == "original", "no proved common endpoint falls back to original timed escape");
        var blocked = q with { Observation = q.Observation!.Value with { MovementLocked = true } };
        Check(Improve(blocked).Reason == "original", "movement restrictions are never replaced");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try { new EurekaBoss30Navigation().Improve(q, Original(q), terrain, 0, canceled.Token); }
        catch (OperationCanceledException) { checks++; return checks; }
        throw new Exception("Canceled background requests must not produce replacement routes.");
    }

    internal static void Benchmark()
    {
        var now = new DateTime(2026, 11, 27, 1, 0, 0, DateTimeKind.Utc);
        var hazards = Enumerable.Range(0, 50).Select(i => new EncounterHazard(
            new SDCircle(new(-315 + i % 6 * 6, -315 + i / 6 * 4), 3),
            now.AddSeconds(2 + i % 9), EncounterHazardKind.Impact)).ToArray();
        var snapshot = new EncounterPlanningSnapshot(1101, 123, 0x3D9A, now,
            new(-300, 0, -320), 19, true, false, new(-300, -300), new ArenaBoundsSquare(19.5f), hazards, [], [], []);
        var q = new NavigationRequest(now, new(-300, -300), new(-300, -320), 44, 6, null, snapshot)
            { PlayerId = 456, Observation = new(new(-300, -300), Vector2.Zero, now, NavigationMotion.Instant) };
        var original = new EncounterRoute(123, now, EncounterRouteKind.Ready,
            [new(q.Position, 0), new(q.Position, 15)], 0, 0, 0, "original");
        var samples = new List<double>();
        for (int i = 0; i < 24; i++)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            new EurekaBoss30Navigation().Improve(q, original, new ArenaTerrain(), 0, default);
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (i >= 4) samples.Add(ms);
        }
        samples.Sort();
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { benchmark = "U30 synthetic 50 impact hazards",
            samples = samples.Count, p50Ms = samples[samples.Count / 2], p95Ms = samples[(int)(samples.Count * .95)],
            maximumMs = samples[^1], gameReplay = false }));
    }

    private static int MoveLegs(EncounterRoute route) => route.Points.Zip(route.Points.Skip(1))
        .Count(pair => Vector2.DistanceSquared(pair.First.Position, pair.Second.Position) > 1e-5);

    private sealed class ArenaTerrain(bool blockMovement = false, Vector2? obstacle = null) : INavigationGrid
    {
        public int Width => 80;
        public int Height => 80;
        public INavigationGrid Topology => this;
        public (int x, int y) WorldToGrid(Vector3 p) => ((int)((p.X + 320) * 2), (int)((p.Z + 320) * 2));
        public Vector3 GridToWorld(int x, int y) => new(-320 + (x + .5f) / 2, 0, -320 + (y + .5f) / 2);
        public bool IsFree(int x, int y) => x is >= 0 and < 80 && y is >= 0 and < 80;
        public bool HasStopClearance(Vector3 p) => CanStand(p);
        public bool CanStand(Vector3 p) => p.X is >= -319.5f and <= -280.5f && p.Z is >= -319.5f and <= -280.5f
            && (obstacle is not { } centre || Vector2.DistanceSquared(new(p.X, p.Z), centre) >= 9);
        public bool CanTraverse(Vector3 a, Vector3 b) => CanStand(a) && CanStand(b)
            && (!blockMovement || Vector3.DistanceSquared(a, b) < 1e-8f) && ClearsObstacle(a, b);
        private bool ClearsObstacle(Vector3 a, Vector3 b)
        {
            if (obstacle is not { } centre) return true;
            var start = new Vector2(a.X, a.Z); var delta = new Vector2(b.X - a.X, b.Z - a.Z);
            float along = delta.LengthSquared() < 1e-8f ? 0 : Math.Clamp(Vector2.Dot(centre - start, delta) / delta.LengthSquared(), 0, 1);
            return Vector2.DistanceSquared(start + along * delta, centre) >= 9;
        }
    }
}
