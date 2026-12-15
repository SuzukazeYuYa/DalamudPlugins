using System.Numerics;
using DeepDungeon.MechanicGeometry;
using DeepDungeon.Fsd.Dalamud;
using MasterPlayer.MechanicRuntime;

internal static class EurekaBoss40NavigationChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        var now = new DateTime(2026, 12, 9, 5, 0, 0, DateTimeKind.Utc);
        EncounterPlanningSnapshot Snapshot(DateTime at, WPos[]? twisters = null, EncounterHazard[]? hazards = null) => new(
            1102, 456, 0x3D1D, at, new(-600, 0, -300), 20, true, false, new(-600, -300),
            new ArenaBoundsCircle(20), hazards ?? [], [], [], [])
        { EurekaTwister = new(now, now.AddMilliseconds(400), now.AddSeconds(2), twisters ?? []) };
        NavigationObservation Observe(Vector2 position, DateTime at) => new(position, Vector2.Zero, at, NavigationMotion.Instant);

        var planner = new EurekaBoss40Navigation();
        var start = new Vector2(-600, -300);
        var first = planner.Step(Snapshot(now), Observe(start, now), -Vector2.UnitX);
        Check(first is { Kind: NavigationCommandKind.Move } && first.Value.Target.X < start.X, "the escape starts in one direction");

        var mid = new Vector2(-601, -300);
        var at = now.AddMilliseconds(500);
        WPos[] spawned = [new(-600, -300)];
        EncounterHazard[] hazards = [new(new SDCircle(spawned[0], 1.5f), default, EncounterHazardKind.Persistent, 99) { ActionId = 31468 }];
        var continuing = planner.Step(Snapshot(at, spawned, hazards), Observe(mid, at), Vector2.UnitX);
        Check(continuing is { Kind: NavigationCommandKind.Move } && continuing.Value.Target == first!.Value.Target,
            "a new twister still covering the player does not reverse the escape");

        var barelyClear = new Vector2(-602f, -300);
        at = now.AddMilliseconds(600);
        Check(planner.Step(Snapshot(at, spawned, hazards), Observe(barelyClear, at), Vector2.UnitX) == first,
            "the character takes the extra clearance in the same run instead of stopping and stepping again");
        var safe = new Vector2(-603.2f, -300);
        at = now.AddMilliseconds(700);
        Check(planner.Step(Snapshot(at, spawned, hazards), Observe(safe, at), Vector2.UnitX) is { Kind: NavigationCommandKind.Wait },
            "stop once outside the new twister");
        at = now.AddMilliseconds(900);
        Check(planner.Step(Snapshot(at), Observe(safe, at), Vector2.UnitX) is { Kind: NavigationCommandKind.Wait },
            "a later snapshot does not restart movement after stopping");
        at = now.AddSeconds(3);
        Check(planner.Step(Snapshot(at), Observe(safe, at), Vector2.UnitX) == null,
            "release movement after the twister window");
        var fourthCast = new Vector2(-596.5f, -297.5f);
        var oldForecast = new EncounterHazard(new SDCircle(new(-596.5f, -297.5f), 5),
            now.AddSeconds(-108), EncounterHazardKind.Persistent, 1073754627)
            { ActionId = 31464, ExpiresAt = now.AddSeconds(-105) };
        var pastImpact = new EncounterHazard(oldForecast.Shape, now.AddSeconds(-1), EncounterHazardKind.Impact, 456)
            { ActionId = 31466 };
        var freshPlanner = new EurekaBoss40Navigation();
        Check(freshPlanner.Step(Snapshot(now, hazards: [oldForecast, pastImpact]), Observe(fourthCast, now), Vector2.Zero)
            is { Kind: NavigationCommandKind.Move }, "U40 fourth cast moves despite the expired yellow circle and finished impact");
        var liveForecast = oldForecast with { Activation = now.AddMilliseconds(100), ExpiresAt = now.AddSeconds(1) };
        Check(new EurekaBoss40Navigation().Step(Snapshot(now, hazards: [liveForecast]), Observe(fourthCast, now), Vector2.Zero)
            == null, "an overlapping live hazard still yields to regular avoidance");
        var delayedForecast = liveForecast with { Activation = now.AddSeconds(3), ExpiresAt = now.AddSeconds(4) };
        Check(new EurekaBoss40Navigation().Step(Snapshot(now, hazards: [delayedForecast]), Observe(fourthCast, now), Vector2.Zero)
            is { Kind: NavigationCommandKind.Move }, "a hazard that begins after the twister window cannot block escape");
        return checks;
    }
}
