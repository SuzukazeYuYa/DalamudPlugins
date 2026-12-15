using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

internal sealed class EurekaGazeTracker
{
    private sealed record Gaze(uint Action, AOEShape Shape, WPos Origin, Angle Rotation, DateTime FaceFrom, DateTime Finish, DateTime Expires);
    private readonly Dictionary<ulong, Gaze> active = [];
    internal DateTime FitterFinish { get; private set; }

    internal bool Start(EncounterContext context, in EncounterCast cast, MechanicActorSnapshot actor)
    {
        if (!EurekaEncounterCatalog.SupportsFloor(context.Frame.ContentFinderConditionId)) return false;
        if (LuminaTelegraphReader.Read(cast.Action, actor.HitboxRadius, out _, out var isGaze) is not { } shape || !isGaze)
            return false;
        var origin = EncounterChaseSequence.Position(actor);
        var midpoint = cast.Start.AddTicks((cast.Finish - cast.Start).Ticks / 2);
        bool fitter = cast.Action == 32896 && context.Frame.Territory == 1108;
        var start = fitter && cast.Finish - cast.Start > TimeSpan.FromSeconds(2.6)
            ? cast.Finish.AddSeconds(-2.6) : midpoint;
        active[cast.Caster] = new(cast.Action, shape, origin, cast.Rotation, start, cast.Finish,
            cast.Finish.AddMilliseconds(800));
        return true;
    }

    internal void Observe(EncounterContext context, MechanicFeedEvent signal, DateTime time)
    {
        switch (signal)
        {
            case EncounterActorRemoved removed:
                active.Remove(removed.ActorId);
                break;
            case EncounterCastCancelled cancel when active.TryGetValue(cancel.ActorId, out var pending) &&
                pending.Action == cancel.ActionId && (context.Frame.Events.Any(e => ReferenceEquals(e, cancel)) ||
                time < pending.Finish.AddMilliseconds(-400)):
                active.Remove(cancel.ActorId);
                break;
            case MechanicEventActionEffect { ActionType: 1 } effect when active.TryGetValue(effect.CasterId, out var gaze) &&
                gaze.Action == effect.ActionId:
                // The replay already carries the Confusion result on this effect;
                // waiting for the later chat message would only delay output.
                active[effect.CasterId] = gaze with { Expires = time.AddMilliseconds(150) };
                break;
        }
    }

    internal EncounterHintState Capture(EncounterContext context, List<(Angle Center, Angle HalfWidth, DateTime Activation)> gazes)
    {
        var feet = EncounterChaseSequence.Position(context.Player!);
        FitterFinish = default;
        Angle? away = null;
        DateTime finish = default, expires = default;
        foreach (var (id, gaze) in active)
        {
            if (gaze.Expires < context.Frame.Now || context.Actor(id) is not { IsDead: false } actor)
            {
                active.Remove(id);
                continue;
            }
            if (context.Frame.Now < gaze.FaceFrom) continue;
            var origin = EncounterChaseSequence.Position(actor);
            if (!gaze.Shape.Check(feet, gaze.Origin, gaze.Rotation)) continue;
            var toward = Angle.FromDirection(origin - feet);
            gazes.Add((toward, 45.Degrees(), gaze.Expires));
            if (away == null || gaze.Finish < finish)
            {
                away = toward + 180.Degrees();
                finish = gaze.Finish;
                FitterFinish = gaze.Action == 32896 && context.Frame.Territory == 1108 ? finish : default;
            }
            if (gaze.Expires > expires) expires = gaze.Expires;
        }
        return EncounterHintState.Empty with { ForbiddenDirections = gazes.ToArray(), LockedFacing = away, FacingExpire = expires };
    }
}
