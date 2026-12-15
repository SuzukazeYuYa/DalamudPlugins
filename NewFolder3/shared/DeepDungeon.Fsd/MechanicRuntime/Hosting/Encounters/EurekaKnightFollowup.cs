using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

#if NEWFOLDER3_U_MODULE
/// <summary>Electromagnetism announces the knight's point-blank swing.</summary>
internal sealed class EurekaKnightFollowup
{
    private const uint PullAction = 32413;
    internal const uint SteelAction = 32412;
    private static bool KnightFloor(EncounterContext context) =>
        (context.Frame.Territory, context.Frame.ContentFinderConditionId) is (1101, 899) or (1102, 900);
    private readonly Dictionary<ulong, (DateTime At, DateTime Expires)> _steel = [];

    internal void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        if (!KnightFloor(context) || cast.Action != PullAction)
            return;
        _steel[cast.Caster] = (cast.Finish.AddMilliseconds(150), cast.Finish.AddSeconds(2.4));
    }

    internal void Observe(MechanicFeedEvent signal, DateTime now)
    {
        if (signal is EncounterActorRemoved removed) _steel.Remove(removed.ActorId);
        // A disappearing cast bar can synthesize a cancel just before Finish
        // (the F25 log loses it 3 ms early). Allow the 300 ms cast tail plus jitter.
        if (signal is EncounterCastCancelled { ActionId: PullAction } cancelled &&
            _steel.TryGetValue(cancelled.ActorId, out var timing) && now < timing.At.AddMilliseconds(-600))
            _steel.Remove(cancelled.ActorId);
        if (signal is MechanicEventActionEffect { ActionId: SteelAction } effect) _steel.Remove(effect.CasterId);
    }

    internal static bool IgnorePull(EncounterContext context, EncounterCast cast) =>
        cast.Action == PullAction && KnightFloor(context) &&
        (context.Frame.Territory == 1101 || context.Frame.EurekaDisplacementProtected);

    internal void Capture(EncounterContext context, List<EncounterHazard> hazards)
    {
        if (!KnightFloor(context)) return;
        foreach (var (id, timing) in _steel.ToArray())
        {
            if (timing.Expires < context.Frame.Now || context.Actor(id) is not { IsDead: false } actor)
            { _steel.Remove(id); continue; }
            var origin = EncounterChaseSequence.Position(actor).Quantized();
            // A late displacement can put the player inside after the estimate.
            // Keep the swing actionable for the remaining grace period.
            var activation = timing.At < context.Frame.Now && context.Frame.Territory == 1101
                ? timing.Expires : timing.At;
            hazards.Add(new(new AOEShapeCircle(6).Distance(origin, actor.Rotation.Radians()), activation,
                EncounterHazardKind.Impact, id, true)
            {
                ActionId = SteelAction,
                ExpiresAt = timing.Expires,
                Geometry = new("circle", origin.X, origin.Z, OuterRadius: 6)
            });
        }
    }
}
#endif
