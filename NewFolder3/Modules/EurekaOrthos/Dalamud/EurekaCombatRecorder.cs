using MasterPlayer.MechanicRuntime;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud.Encounter;
using DeepDungeon.Fsd.Dalamud.Runtime;

namespace DeepDungeon.Fsd.Dalamud;

/// <summary>Run-owned incoming-hit evidence, subscribed to the original mechanic event stream.</summary>
internal sealed class EurekaCombatRecorder(RunContext context) : IDisposable
{
    private EncounterMechanicHost? host;
    private readonly Dictionary<ulong, (int Step, uint Sequence, DateTime At)> rushes = [];
    private readonly Dictionary<ulong, DateTime> boosted = [];
    private int chainFloor;
    private ulong quakeActor;
    private long nextQuakeSample;

    internal string? FollowupHint(int floor, ulong id, uint name, DateTime now)
    {
        if (chainFloor != floor) return null;
        if (name == 12231 && rushes.TryGetValue(id, out var rush) && now - rush.At < TimeSpan.FromSeconds(5))
            return rush.Step < 4 ? $"狂奔已观测 {rush.Step}/4，注意下一次击退" : "狂奔已观测 4/4，注意魔科学炮";
        if (name == 12226 && boosted.TryGetValue(id, out var until) && now < until)
            return "蒸汽清洗强化期，注意正面猛扫";
        return null;
    }
    private (byte Floor, string Phase) phase;
    private long phaseSince;
    private EurekaAssistanceMode execution;
    private readonly HashSet<(byte Floor, ulong Actor)> observedElites = [];

    internal void Update()
    {
        var current = context.Encounters as EncounterMechanicHost;
        if (ReferenceEquals(current, host)) return;
        if (host != null) host.EurekaObservedFrame -= OnFrame;
        host = current;
        if (host != null)
        {
            host.EurekaObservedFrame += OnFrame;
            EurekaDiagnostics.Record("eureka-combat-evidence-attached", new { floor = context.Duty.Floor });
        }
    }

    internal void ObservePhase(EurekaAssistanceMode? capability = null)
    {
        if (capability.HasValue) execution = capability.Value;
        var current = (context.Duty.Floor, Phase().Name);
        if (phase != current) { phase = current; phaseSince = Environment.TickCount64; }
    }

    private (string Name, float? Offset) Phase() => execution == EurekaAssistanceMode.Manual ? ("Manual", null)
        : execution == EurekaAssistanceMode.Reward ? ("Reward", 0)
        : context.Duty.IsBossFloor ? ("Boss", 0)
        : EurekaRuntime.TryRead(3, Service.ClientState.TerritoryType, context.Duty.Floor,
            Environment.TickCount64, out var decision) ? (decision.Phase.ToString(), decision.Offset) : ("Unknown", null);

    // This sampler is owned by the attempt, not the floor controller. Missing
    // navigation maps must not also switch off passive evidence collection.
    // Observations are not baked navigation maps and never authorize movement.
    internal unsafe void SampleFloor()
    {
        if (!Scoped() || Service.LocalPlayer is not { } player) return;
        var framework = FFXIVClientStructs.FFXIV.Client.Game.Event.EventFramework.Instance();
        var dd = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        if (dd == null || dd->DeepDungeonId != context.Duty.DungeonId || dd->Floor != context.Duty.Floor) return;
        var current = Phase();
        EurekaDiagnostics.Record("eureka-passive-floor-sample", new
        {
            dungeon = dd->DeepDungeonId, floor = dd->Floor, territory = Service.ClientState.TerritoryType,
            layout = Map.FloorMapKey.For(dd)?.ToString(), layoutInitializationType = dd->LayoutInitializationType,
            capability = execution.ToString(), phase = current.Name, requestedOffset = current.Offset,
            navigationReady = execution is EurekaAssistanceMode.Explore or EurekaAssistanceMode.Boss,
            observationOnly = true,
            position = new { player.Position.X, player.Position.Y, player.Position.Z },
            player.CurrentHp, player.MaxHp, player.IsCasting, player.CastActionId,
            actors = Service.GameObjects.OfType<global::Dalamud.Game.ClientState.Objects.Types.IBattleChara>()
                .Where(m => m.ObjectKind == global::Dalamud.Game.ClientState.Objects.Enums.ObjectKind.BattleNpc)
                .Select(m => new { entityId = m.EntityId, baseId = m.BaseId, nameId = m.NameId,
                    position = new { m.Position.X, m.Position.Y, m.Position.Z },
                    m.CurrentHp, m.MaxHp, m.IsDead, m.IsTargetable, m.IsCasting, m.CastActionId,
                    m.CurrentCastTime, m.TotalCastTime,
                    statuses = m.StatusList.Where(s => s.StatusId != 0).Select(s => new { s.StatusId, s.Param }).ToArray()
                }).ToArray()
        });
    }

    internal void SampleElites()
    {
        if (!Scoped()) return;
        foreach (var obj in Service.GameObjects)
            if (obj is global::Dalamud.Game.ClientState.Objects.Types.IBattleChara mob &&
                mob.StatusList.Any(s => s.StatusId == EurekaCombatGate.DreadBeastAura) &&
                observedElites.Add((context.Duty.Floor, mob.GameObjectId)))
                EurekaDiagnostics.Record("eureka-elite-observed", new { floor = context.Duty.Floor,
                    entityId = mob.EntityId, baseId = mob.BaseId, nameId = mob.NameId, name = mob.Name.TextValue,
                    policy = "no-voluntary-pull", x = mob.Position.X, y = mob.Position.Y, z = mob.Position.Z });
    }

    private bool Scoped() => EurekaRuntime.Enabled && context.EntryReadyForDuty && !context.AttemptAborted &&
        !context.StatusIsError && context.Duty.IsInDuty && !context.Duty.IsTransitioning && !context.Duty.StateReadFailed &&
        EurekaFloorPolicy.Matches(context.Duty.DungeonId, Service.ClientState.TerritoryType, context.Duty.Floor);

    private void OnFrame(EncounterWorldFrame frame)
    {
        if (!Scoped()) return;
        if (context.Duty.Floor is >= 41 and <= 49 && frame.Territory == 1103)
        {
            foreach (var cast in frame.Events.OfType<EncounterCastStarted>())
                if (cast.Cast.ActionId == 32470)
                    context.RecordDiagnostic?.Invoke("eureka-earthquake-start", new { floor=context.Duty.Floor,
                        cast.ActorId, cast.Cast.TotalTime, observedAtUtc=frame.Now });
            long now = Environment.TickCount64;
            if (now >= nextQuakeSample)
            {
                var source = frame.Actors.FirstOrDefault(x => x.OID == 15874 && x.NameID == 12166 &&
                    !x.IsDead && x.Cast?.ActionId == 32470);
                if (source?.Cast is { } quake && Service.LocalPlayer is { } pc)
                {
                    nextQuakeSample = now + 500;
                    quakeActor = source.EntityId;
                    context.RecordDiagnostic?.Invoke("eureka-earthquake-progress", new { floor=context.Duty.Floor,
                        observedAtUtc=frame.Now, source.EntityId, quake.ElapsedTime, quake.TotalTime,
                        playerX=pc.Position.X, playerZ=pc.Position.Z, casterX=source.Position.X, casterZ=source.Position.Z,
                        pc.IsCasting, pc.CastActionId });
                }
                else if (quakeActor != 0)
                {
                    context.RecordDiagnostic?.Invoke("eureka-earthquake-cast-lost",
                        new { floor=context.Duty.Floor, actor=quakeActor, observedAtUtc=frame.Now });
                    quakeActor = 0;
                }
                else nextQuakeSample = now + 100;
            }
        }
        if (context.Duty.Floor < 40)
            foreach (var started in frame.Events.OfType<EncounterCastStarted>())
                if (frame.Actors.FirstOrDefault(x => x.EntityId == started.ActorId) is { } source &&
                    context.EurekaPace.Eligible(context.Duty.Floor,source.OID,source.NameID))
                    context.EurekaPace.Retire(source.OID);
        foreach (var effect in frame.Events.OfType<MechanicEventActionEffect>())
        {
            var rotation = context.EurekaRotation;
            if (effect.ActionType == 1 && Service.LocalPlayer is { } local && effect.CasterId == local.EntityId &&
                rotation.Pending != 0 && rotation.Pending == effect.ActionId)
            {
                uint target = rotation.PendingTarget;
                int? iceDamage = effect.ActionId == 3576 ? DamageTo(effect,target) : null;
                bool confirmed = effect.ActionId != 3576 || (target != 0 && iceDamage > 0);
                rotation.ObserveResult(effect.ActionId,Environment.TickCount64,confirmed);
                if (effect.ActionId == 3576 && confirmed) rotation.LoggedMp = (int)local.CurrentMp;
                EurekaDiagnostics.Record("eureka-rotation-effect", new { floor = context.Duty.Floor, effect.ActionId,
                    local.Level, local.CurrentMp, local.MaxMp, target, iceDamage });
            }
            if (frame.Actors.FirstOrDefault(a => a.EntityId == effect.CasterId) is { } caster) OnEffect(frame.Now, caster, effect);
        }
    }

    private void OnEffect(DateTime at, MechanicActorSnapshot caster, MechanicEventActionEffect effect)
    {
        try
        {
            if (!Scoped() || Service.LocalPlayer is not { } player || caster.EntityId == player.EntityId ||
                caster.ObjectKind != 2 || caster.IsAlly || caster.SubKind is not (5 or 11)) return;
            if (context.Duty.Floor == 70 && caster.OID == 0x3D1B && effect.ActionType == 1 &&
                effect.ActionId is 31443 or 31444)
                EurekaDiagnostics.Record("eureka-ferocity-result", new { floor = 70, observedAtUtc = at,
                    boss = caster.EntityId, actionId = effect.ActionId, stretched = effect.ActionId == 31443,
                    localTarget = effect.MainTargetId == player.EntityId, effect.GlobalSequence });
            if (effect.ActionType == 1 && EurekaThreatPolicy.FinalSet(context.Duty.DungeonId,
                Service.ClientState.TerritoryType, context.Duty.Floor) &&
                (caster.NameID, effect.ActionId) is (12231, 32904 or 33200) or (12226, 32894 or 32893)
                    or (12235, 32925 or 32928) or (12227, 32895) or (12224, 32877))
            {
                if (chainFloor != context.Duty.Floor)
                { chainFloor = context.Duty.Floor; rushes.Clear(); boosted.Clear(); }
                int step = 0;
                if (effect.ActionId == 32904 && (effect.MainTargetId == player.EntityId ||
                    effect.Targets.Any(t => t.Id == player.EntityId)))
                {
                    // Count actual server effects only. Each displacement is taken
                    // from the shared motion observer, never a guessed knockback.
                    rushes.TryGetValue(caster.EntityId, out var last);
                    if (effect.GlobalSequence != 0 && last.Sequence == effect.GlobalSequence) return;
                    step = last.Step >= 4 || at - last.At > TimeSpan.FromSeconds(5) ? 1 : last.Step + 1;
                    rushes[caster.EntityId] = (step, effect.GlobalSequence, at);
                }
                if (effect.ActionId == 33200) rushes.Remove(caster.EntityId);
                if (effect.ActionId == 32894) boosted[caster.EntityId] = at.AddSeconds(12);
                EurekaDiagnostics.Record("eureka-final-set-effect", new { floor = chainFloor, at,
                    caster.EntityId, caster.NameID, effect.ActionId, effect.GlobalSequence, step,
                    displaced = effect.Displaces(player.EntityId), player.Position.X, player.Position.Z,
                    targetX = effect.TargetPos.X, targetZ = effect.TargetPos.Z });
            }
            if (effect.ActionType == 1 && caster.NameID == 12227 && effect.ActionId == 32896)
                EurekaDiagnostics.Record("eureka-fitter-gaze-effect", new { floor = context.Duty.Floor,
                    at, caster.EntityId, effect.GlobalSequence, heading = player.Rotation,
                    holdFire = EurekaGazePolicy.Holds(context),
                    playerPosition = new { player.Position.X, player.Position.Z },
                    casterPosition = new { caster.Position.X, caster.Position.Z },
                    rawEffects = effect.Targets.Where(t => t.Id == player.EntityId)
                        .SelectMany(t => t.RawEffects).ToArray() });
            int damage = DamageTo(effect, player.EntityId);
            if (damage <= 0) return;
            if (context.Duty.Floor <= 39 && Phase().Offset == 14)
                context.EurekaPace.Retire(caster.OID);
            ObservePhase();
            var current = Phase();
            long stableMs = Environment.TickCount64 - phaseSince;
            // The standard NF3 export carries DeepDungeonRuns alone. Keep the evidence there as well.
            context.RecordDiagnostic?.Invoke("eureka-damage-received", new { floor = context.Duty.Floor,
                observedAtUtc = at, casterId = caster.EntityId, baseId = caster.OID, nameId = caster.NameID,
                casterName = caster.Name, actionId = effect.ActionId, effect.GlobalSequence, damage,
                observedHp = player.CurrentHp, maxHp = player.MaxHp, offset = current.Offset });
            EurekaDiagnostics.Record("eureka-incoming-hit", new { floor = context.Duty.Floor,
                territory = Service.ClientState.TerritoryType, phase = current.Name,
                requestedOffset = current.Offset, phaseStableMs = stableMs,
                highPhaseCandidate = !context.Duty.IsBossFloor && current.Offset == 14 && stableMs >= 2000,
                observedAtUtc = at, casterId = caster.EntityId, baseId = caster.OID,
                nameId = caster.NameID, casterName = caster.Name, actionId = effect.ActionId,
                actionType = effect.ActionType, effect.GlobalSequence, damage,
                targetHp = player.CurrentHp, targetMaxHp = player.MaxHp,
                playerPosition = new { player.Position.X, player.Position.Y, player.Position.Z },
                casterPosition = new { caster.Position.X, caster.Position.Y, caster.Position.Z },
                casterStatuses = caster.Statuses.Where(s => s.Id != 0).Select(s => s.Id).ToArray(),
                rawEffects = effect.Targets.Where(t => t.Id == player.EntityId)
                    .SelectMany(t => t.RawEffects).ToArray() });
        }
        catch (Exception error)
        { Service.Log.Warning($"[EurekaEvidence] 受击记录暂不可用：{error.Message}"); }
    }

    internal static int DamageTo(MechanicEventActionEffect effect, ulong target)
    {
        int total = 0;
        foreach (var affected in effect.Targets)
            if (affected.Id == target)
                foreach (ulong raw in affected.RawEffects)
                {
                    byte type = (byte)raw, flags = (byte)(raw >> 40);
                    if ((flags & 0xA0) == 0 && type is 3 or 5 or 6)
                        total += (ushort)(raw >> 48) + ((flags & 0x40) != 0 ? (byte)(raw >> 32) << 16 : 0);
                }
        return total;
    }

    public void Dispose() { if (host != null) host.EurekaObservedFrame -= OnFrame; host = null; }
}
