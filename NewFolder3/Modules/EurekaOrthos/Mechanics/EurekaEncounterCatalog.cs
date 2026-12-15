using DeepDungeon.MechanicGeometry;

namespace MasterPlayer.MechanicRuntime;

// Optional U-only modules. No second world sampler, event hook or movement owner.
internal static class EurekaEncounterCatalog
{
    internal static bool SupportsFloor(ushort content) => content is >= 897 and <= 906;
    internal static ReadOnlySpan<uint> Bosses(ushort territory) => territory switch
    {
        1099 => [0x3D54], 1100 => [0x3E77], 1101 => [0x3D9A], 1102 => [0x3D1D],
        1103 => [0x3D9C], 1104 => [0x3DA1], 1105 => [0x3D1B], 1106 => [0x3D18],
        1107 => [0x3D23], 1108 => [0x3CFC], _ => []
    };
    internal static EncounterModule? Create(uint oid) => oid switch
    {
        0x3D54 => new Eureka10Encounter(), 0x3E77 => new Eureka20Encounter(),
        0x3D9A => new Eureka30Encounter(), 0x3D1D => new Eureka40Encounter(),
        0x3D9C => new Eureka50Encounter(), 0x3DA1 => new Eureka60Encounter(),
        0x3D1B => new Eureka70Encounter(), 0x3D18 => new Eureka80Encounter(),
        0x3D23 => new Eureka90Encounter(), 0x3CFC => new Eureka99Encounter(), _ => null
    };
}

internal abstract class EurekaEncounter(WPos center, ArenaBounds bounds, Dictionary<uint, AOEShape> shapes)
    : EncounterModule(center, bounds)
{
    protected readonly List<EncounterHazard> Forecasts = [];
    protected override void CastStarted(EncounterContext context, in EncounterCast cast)
    {
        if (shapes.TryGetValue(cast.Action, out var shape)) cast.BindImpact(shape.Distance(cast.Location, cast.Rotation));
    }
    protected void Predict(uint action, ulong source, AOEShape shape, WPos origin, Angle facing, DateTime at) =>
        Forecasts.Add(new(shape.Distance(origin, facing), at, EncounterHazardKind.Impact, source, true) { ActionId = action });
    protected void BindBossTargetedTetherBreak(EncounterContext context, in EncounterCast cast, float range)
    {
        if (cast.Caster == context.Boss?.EntityId && cast.Spell.TargetId == context.Frame.LocalPlayerId)
            cast.BindImpact(new SDCircle(cast.Origin, range));
    }
    protected void FinishForecast(uint action, ulong source = 0) =>
        Forecasts.RemoveAll(h => h.ActionId == action && (source == 0 || source == h.SourceId));
    protected static WPos Position(MechanicActorSnapshot actor) => EncounterChaseSequence.Position(actor);
    internal override EncounterPlanningSnapshot Capture(EncounterContext context)
    {
        var snapshot = base.Capture(context);
        return snapshot with { Hazards = [..snapshot.Hazards, ..Forecasts] };
    }
    protected static EncounterHazard Persistent(AOEShape shape, MechanicActorSnapshot actor) =>
        new(shape.Distance(Position(actor), actor.Rotation.Radians()), default, EncounterHazardKind.Persistent, actor.EntityId);
}
