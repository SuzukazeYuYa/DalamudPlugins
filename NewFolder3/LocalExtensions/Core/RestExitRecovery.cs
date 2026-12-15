using System.Numerics;

namespace DeepDungeon.Fsd.Core;

public enum RestExitStep { Approach, Face, Close, Side, Return }
public readonly record struct RestExitMove(RestExitStep Step, Vector3 Target, NavigationRange Range, bool CancelPrevious);

/// <summary>Only starts the recovery clock after a rest exit interaction was actually attempted.</summary>
public sealed class RestExitRecovery
{
    private static readonly NavigationRange Normal = new(2, NavigationDistanceMetric.Spatial);
    private static readonly NavigationRange Near = new(.8f, NavigationDistanceMetric.Spatial);
    private static readonly NavigationRange Side = new(.35f, NavigationDistanceMetric.Horizontal);
    private long? started;
    private long sideAt, returnedAt;
    private bool faced;
    private int sign = 1;
    private Vector3? waypoint;
    private string? scope;
    private ulong id;
    private RestExitStep step;

    public void Reset()
    {
        started = null;
        waypoint = null;
        scope = null;
        faced = false;
        sign = 1;
        step = RestExitStep.Approach;
    }

    public void Attempt(long now) => started ??= now;

    public RestExitMove Next(long now, string zone, ulong exitId, Vector3 player, Vector3 exit)
    {
        bool changed = scope != zone || id != exitId || now < started;
        if (changed)
        {
            Reset();
            scope = zone;
            id = exitId;
        }
        var previous = step;
        long elapsed = now - (started ?? now);
        if (step == RestExitStep.Side)
        {
            if (now - sideAt >= 2200 || Side.HasArrived(player, waypoint!.Value))
            {
                step = RestExitStep.Return;
                returnedAt = now;
                waypoint = null;
            }
        }
        else if (step == RestExitStep.Return)
        {
            // Never wait forever for a point with an unreachable vertical coordinate.
            if (Near.HasArrived(player, exit) || now - returnedAt >= 3000)
            {
                started = null;
                faced = false;
                step = RestExitStep.Approach;
            }
        }
        else if (elapsed >= 6000)
        {
            var offset = player - exit;
            var tangent = new Vector3(-offset.Z,0,offset.X);
            if (tangent.LengthSquared() < .01f) tangent = Vector3.UnitX;
            waypoint = exit + Vector3.Normalize(tangent) * (1.25f * sign);
            sign = -sign;
            step = RestExitStep.Side;
            sideAt = now;
        }
        else if (elapsed >= 4000) step = RestExitStep.Close;
        else if (elapsed >= 2000 && !faced && Normal.HasArrived(player,exit))
        {
            step = RestExitStep.Face;
            faced = true;
        }
        else step = RestExitStep.Approach;
        return new(step, waypoint ?? exit, step switch
        {
            RestExitStep.Side => Side,
            RestExitStep.Close or RestExitStep.Return => Near,
            _ => Normal
        }, changed || previous != step);
    }
}
