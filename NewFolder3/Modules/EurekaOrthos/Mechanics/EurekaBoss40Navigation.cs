using System.Numerics;
using DeepDungeon.MechanicGeometry;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud;

/// <summary>Relocate once, then stay put until the twister window is over.</summary>
public sealed class EurekaBoss40Navigation
{
    private const float StopRadius = 3f;
    private const uint TwisterHazard = 31468;
    private ulong _encounter;
    private DateTime _start;
    private Vector2? _destination;
    private Vector2 _direction;
    private bool _stopped;
    private static readonly float[] RunwayLengths = [20f, 16f, 12f, 8f, 5f];

    public void Reset() { _encounter = 0; _start = default; _destination = null; _direction = default; _stopped = false; }

    public NavigationCommand? Step(EncounterPlanningSnapshot snapshot, NavigationObservation observation,
        Vector2 lastDirection)
    {
        var now = observation.At;
        var feet = observation.Position;
        if (snapshot is not { Territory: 1102, BossOID: 0x3D1D, BossDead: false, EurekaTwister: { } window }
            || now < window.StartsAt || now > window.Deadline || snapshot.Knockbacks.Length != 0 || snapshot.Displacement != null
            || snapshot.MovingObstacles.Length != 0 || snapshot.ChasingHazards.Length != 0 || snapshot.PositionGoal != null)
        { Reset(); return null; }
        if (_encounter != snapshot.EncounterId || _start != window.StartsAt)
        {
            Reset(); _encounter = snapshot.EncounterId; _start = window.StartsAt;
        }
        var wait = new NavigationCommand(NavigationCommandKind.Wait, feet);
        if (observation.MovementLocked || observation.ForcedMovement || observation.Displacement != null) return wait;
        // If another attack threatens this position, let its regular planner take over.
        if (snapshot.Hazards.Any(h => h.ActionId != TwisterHazard && h.ActionId != window.ActionId &&
            OverlapsWindow(h, now, window.Deadline) && EncounterHazardRules.Clearance(h, feet) < 0))
        { Reset(); return null; }

        bool clearOfTwisters = window.NewTwisters.All(p => Vector2.DistanceSquared(p.ToVec2(), feet) >= StopRadius * StopRadius) &&
            snapshot.Hazards.All(h => !OverlapsWindow(h, now, window.Deadline) ||
                HasClearance(h, feet));
        if (clearOfTwisters && (_stopped || now >= window.EndsAt && window.NewTwisters.Length > 0))
        { _stopped = true; return wait; }
        _stopped = false;

        if (_destination is { } end && Vector2.Dot(end - feet, _direction) > NavigationFollower.Arrival &&
            LegalHeading(snapshot, feet, end, now, window.Deadline))
            return new(NavigationCommandKind.Move, end);

        // A new obstacle can invalidate the runway. Keep its heading if possible.
        var preferred = _destination.HasValue ? _direction : lastDirection;
        _destination = PickDestination(snapshot, feet, preferred, now, window.Deadline);
        if (_destination is not { } next) return null;
        _direction = Vector2.Normalize(next - feet);
        return new(NavigationCommandKind.Move, next);
    }

    private static Vector2? PickDestination(EncounterPlanningSnapshot snapshot, Vector2 feet, Vector2 lastDirection, DateTime now, DateTime deadline)
    {
        var towardCenter = snapshot.ArenaCenter.ToVec2() - feet;
        var heading = lastDirection.LengthSquared() > .5f ? lastDirection : towardCenter;
        var angle = heading.LengthSquared() > .001f ? MathF.Atan2(heading.Y, heading.X) : 0;
        // One validated straight segment. Prefer enough room to keep moving
        // during the brief spawn handoff without reaching the arena edge.
        foreach (var length in RunwayLengths)
            for (var i = 0; i < 16; ++i)
            {
                var a = angle + ((i + 1) / 2) * (i % 2 == 0 ? -1 : 1) * (MathF.PI / 8);
                var end = feet + new Vector2(MathF.Cos(a), MathF.Sin(a)) * length;
                if (EncounterGeometry.HasStopClearance(snapshot, new(end.X, 0, end.Y)) &&
                    LegalHeading(snapshot, feet, end, now, deadline)) return end;
            }
        return null;
    }

    private static bool OverlapsWindow(EncounterHazard hazard, DateTime now, DateTime deadline) =>
        hazard.Activation <= deadline && (hazard.Kind == EncounterHazardKind.Impact
            ? hazard.Activation >= now : hazard.ExpiresAt == null || hazard.ExpiresAt > now);

    private static bool HasClearance(in EncounterHazard hazard, Vector2 point) =>
        EncounterHazardRules.Clearance(hazard, point) >= 0 &&
        (hazard.ActionId != TwisterHazard || hazard.Shape is not SDCircle circle ||
            Vector2.DistanceSquared(circle.Center.ToVec2(), point) >= StopRadius * StopRadius);

    private static bool LegalHeading(EncounterPlanningSnapshot snapshot, Vector2 feet, Vector2 end,
        DateTime now, DateTime deadline)
    {
        if (!EncounterGeometry.GeometryLegal(snapshot, feet, end)) return false;
        var segment = end - feet;
        var lengthSquared = segment.LengthSquared();
        if (lengthSquared <= 0) return false;
        foreach (var hazard in snapshot.Hazards)
        {
            if (!OverlapsWindow(hazard, now, deadline)) continue;
            if (hazard.Kind == EncounterHazardKind.Persistent && hazard.Shape is SDCircle circle)
            {
                var offset = circle.Center.ToVec2() - feet;
                var projection = Vector2.Dot(offset, segment);
                // A newly spawned circle can cover the player. Only allow leaving it.
                var closest = feet + segment * Math.Clamp(projection / lengthSquared, 0, 1);
                if (HasClearance(hazard, feet) ? !HasClearance(hazard, closest) : projection > 0) return false;
                if (!HasClearance(hazard, end)) return false;
            }
            else if (EncounterHazardRules.Clearance(hazard, end) < 0) return false;
        }
        return true;
    }
}
