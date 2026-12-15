using System.Numerics;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud;

public sealed class EurekaBoss70Navigation
{
    private DateTime _start, _progressAt, _farSince;
    private ulong _boss;
    private Vector2? _goal;
    private Vector2 _progress;
    private uint _line;
    public int Retries { get; private set; }
    public void Reset()
    {
        _boss = 0;
        _start = _progressAt = _farSince = default;
        _goal = null;
        _line = 0;
        Retries = 0;
    }

    public NavigationCommand? Step(EncounterPlanningSnapshot s, NavigationObservation obs, float speed)
    {
        var now = obs.At;
        var feet = obs.Position;
        if (s is not { Territory: 1105, BossOID: 0x3D1B, BossDead: false, EurekaFerocity: { } w }
            || now < w.Start || now >= w.Deadline)
        { Reset(); return null; }
        if (_boss != s.EncounterId || _start != w.Start)
        {
            Reset();
            _boss = s.EncounterId;
            _start = w.Start;
        }
        var wait = new NavigationCommand(NavigationCommandKind.Wait, feet);
        if (obs.MovementLocked || obs.ForcedMovement || obs.Displacement != null || s.Displacement != null)
            return wait;
        // Leave compound motion to the general planner, which also sees the 15m hazard.
        if (s.Knockbacks.Length > 0 || s.MovingObstacles.Length > 0 || s.ChasingHazards.Length > 0)
            return null;
        var origin = w.Origin.ToVec2();
        var distance = Vector2.Distance(feet, origin);
        if (_line != w.Tether)
        {
            _line = w.Tether;
            _farSince = default;
        }
        if (distance < 16.85f) _farSince = default;
        else if (_farSince == default) _farSince = now;
        // A late status update should not cause an immediate about-face at the target.
        var extend = _line == 57 && _farSince != default && (now - _farSince).TotalSeconds >= .25;
        var radius = extend ? 18.5f : 17f;
        speed = float.IsFinite(speed) && speed > 0 ? speed : 6;
        if ((distance >= radius - .15f || _line == 1 && distance >= 15.3f) &&
            Safe(s, feet, feet, speed, now, w.Deadline))
        { _goal = null; return wait; }

        Vector2? blocked = null;
        if (_goal is { } locked)
        {
            if (Vector2.DistanceSquared(_progress, feet) >= .04f)
            { _progress = feet; _progressAt = now; }
            if ((now - _progressAt).TotalSeconds > .40)
            { blocked = locked; Retries++; }
            else if (Vector2.DistanceSquared(locked, feet) > .025f &&
                Safe(s, feet, locked, speed, now, w.Deadline))
                return new(NavigationCommandKind.Move, locked);
            _goal = null;
        }

        // Search around the boss, not along a ray from the player into the wall.
        // Alternating angles in increasing order gives the shortest chord first.
        var budget = Math.Max(0, (w.ReachBy - now).TotalSeconds - .2) * speed;
        var angle = MathF.Atan2(feet.Y - origin.Y, feet.X - origin.X);
        Vector2? fastest = null;
        float shortest = float.PositiveInfinity;
        for (int pass = 0; pass < 4 && !_goal.HasValue; pass++)
        {
            float r = pass < 2 ? radius : pass == 2 ? 16 : 15.5f;
            if (pass >= 2 && distance >= r - .15f) continue;
            var edge = pass == 0 ? 18.5f : 19.4f;
            for (int i = 0; i < 360; i++)
            {
                float a = angle + ((i + 1) / 2) * (i % 2 == 0 ? -1 : 1) * (MathF.PI / 180);
                var end = origin + r * new Vector2(MathF.Cos(a), MathF.Sin(a));
                if (Vector2.DistanceSquared(end, s.ArenaCenter.ToVec2()) > edge * edge ||
                    blocked is { } old && Vector2.DistanceSquared(end, old) < 4 ||
                    !EncounterGeometry.HasStopClearance(s, new(end.X, 0, end.Y)) ||
                    !Safe(s, feet, end, speed, now, w.Deadline)) continue;
                float length = Vector2.Distance(feet, end);
                if (length < shortest) { fastest = end; shortest = length; }
                if (length <= budget) _goal = end;
                break;
            }
        }
        _goal ??= fastest;
        if (_goal is not { } goal) return null;
        _progress = feet;
        _progressAt = now;
        return new(NavigationCommandKind.Move, goal);
    }

    private static bool Safe(EncounterPlanningSnapshot s, Vector2 from, Vector2 to,
        float speed, DateTime now, DateTime until)
    {
        // Once stretched, never cut back through the unsafe circle to get more margin.
        var segment = to - from;
        if (s.EurekaFerocity is { } pull && segment.LengthSquared() > .0001f)
        {
            var origin = pull.Origin.ToVec2();
            var alpha = Math.Clamp(Vector2.Dot(origin - from, segment) / segment.LengthSquared(), 0, 1);
            if (Vector2.DistanceSquared(from, origin) >= 225 &&
                Vector2.DistanceSquared(from + segment * alpha, origin) < 225) return false;
        }
        if (!EncounterGeometry.GeometryLegal(s, from, to)) return false;
        var travel = Math.Max(.001, Vector2.Distance(from, to) / speed);
        var hold = (until - now).TotalSeconds;
        for (int i = 0; i < s.Hazards.Length; i++)
        {
            if (s.Hazards[i].ActionId == 31442) continue;
            var hazard = s.Hazards.AsSpan(i, 1);
            if (EncounterHazardRules.Evaluate(hazard, from, to, 0, travel, now, allowExistingExposure: true,
                allowTerrainEscape: true) is not { GeometryValid: true, Hits: 0 }) return false;
            if (hold > travel && EncounterHazardRules.Evaluate(hazard, to, to, travel, hold, now)
                is not { GeometryValid: true, Hits: 0 }) return false;
        }
        return true;
    }
}
