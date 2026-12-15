using System.Numerics;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud.Actions;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Dalamud.Movement;
using DeepDungeon.Fsd.Dalamud.Runtime.Helpers;
using DeepDungeon.Fsd.Dalamud.Runtime.Navigation;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Floor;

internal sealed partial class FloorExplorationController
{
    private enum CloneStage { Idle, Position, ThunderSent, Retreat }
    private CloneStage cloneStage;
    private DreadSnapshot clone;
    private ulong cloneId;
    private long cloneAt, cloneNext;
    private Vector3 cloneExit;
    private bool cloneAttempted, cloneDispatched;
    private int cloneStock;
    private uint cloneSlot;
    internal bool CloneHuntCommitted => cloneStage is CloneStage.ThunderSent or CloneStage.Retreat;
    internal bool CloneHuntActive => cloneStage != CloneStage.Idle;

    private static float CloneDistance(Vector3 a, Vector3 b) => new Vector2(a.X-b.X, a.Z-b.Z).Length();

    private bool CloneRoute(Vector3 feet, Vector3 enemy, out Vector3 stand, out Vector3 exit)
    {
        stand = exit = feet;
        float distance = CloneDistance(feet, enemy);
        if (_navBitmap == null || distance is < 1 or > 36) return false;
        var away = (feet - enemy) / distance;
        away.Y = 0;
        stand = EurekaCloneHunt.InBand(distance) ? feet :
            feet + away * (EurekaCloneHunt.Stand - distance);
        if (!_navBitmap.CanTraverse(feet, stand) || !_navBitmap.CanStand(stand)) return false;
        foreach (float length in new[] { 16f, 12f, 8f })
            foreach (float angle in new[] { 0f, .45f, -.45f, .8f, -.8f })
            {
                var end = stand + length * Vector3.Transform(away, Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle));
                if (!_navBitmap.CanStand(end) || !_navBitmap.CanTraverse(stand, end)) continue;
                exit = end;
                return true;
            }
        return false;
    }

    private void EndCloneHunt(string reason)
    {
        if (!CloneHuntActive) return;
        cloneStage = CloneStage.Idle;
        _ctx.CloneHoldUntil = 0;
        _ctx.CloneOutputStopped = false;
        cloneNext = Environment.TickCount64 + 3000;
        _navigation?.Cancel();
        DreadEvent("clone-end", new { target = cloneId, reason });
    }

    internal unsafe bool TickCloneHunt(InstanceContentDeepDungeon* dd)
    {
        long now = Environment.TickCount64;
        if (!CloneHuntActive && (cloneAttempted || now < cloneNext || eurekaStormDispatched)) return false;
        if (dd == null || dd->DeepDungeonId != 3 || dd->Floor != Floor || _phase != FloorPhase.FloorActive ||
            Kind != FloorRuntimeKind.Normal || IsDisposed || !EurekaRuntime.Enabled || _navBitmap == null ||
            _ctx is not { EntryReadyForDuty:true, StatusIsError:false, AttemptAborted:false,
                DutyFailureObserved:false, FarmingPlan: { DungeonId:3, FreeExploration:true } } ||
            !_ctx.Duty.IsInDuty || _ctx.Duty.IsTransitioning || _ctx.Duty.StateReadFailed || _ctx.Token.IsCancellationRequested ||
            _ctx.Duty.Floor != Floor || _ctx.Duty.DungeonId != 3 || Service.PartyList.Length > 1 ||
            Service.LocalPlayer is not { IsDead:false, ClassJob.RowId:25 } player ||
            UserMovementInput.IsActive || _navigation == null || _navigation.NeedsSafetyPlan ||
            MasterPlayer.MechanicRuntime.MechanicExecutionState.ActionsBlocked ||
            !EurekaFloorPolicy.Matches(3, Service.ClientState.TerritoryType, Floor))
        { EndCloneHunt("scope-or-safety"); return false; }

        var feet = player.Position;
        bool Move(Vector3 dest, float tolerance)
        {
            if (_navigation.Navigate(dest, feet, tolerance) is NavigationState.Failed or NavigationState.StuckGiveUp)
            { EndCloneHunt("route-failed"); return false; }
            return true;
        }
        if (cloneStage == CloneStage.Retreat)
        {
            if (now-cloneAt > 3500 || CloneDistance(feet, cloneExit) < .8f || !_navBitmap.CanTraverse(feet, cloneExit))
            { EndCloneHunt("retreat-complete"); return false; }
            return Move(cloneExit, .6f);
        }
        bool stock = TryFindVortex(dd, out uint slot) && dd->Items[(int)slot].Count > 0 &&
            FloorItemExecutor.CanUsePomanderOnFloor(slot, dd) && Items.IsPomanderAvailableForFloorUse(slot) &&
            _ctx.Knowledge.Floor?.WasPomanderUseConfirmed(slot) != true;
        if (cloneStage == CloneStage.ThunderSent)
        {
            if (CombatTargetingHelpers.GetBattleCharaByGameObjectId(cloneId) is not IBattleNpc victim ||
                !clone.Matches(victim) || victim.IsDead || victim.CurrentHp == 0)
            { EndCloneHunt("target-lost"); return false; }
            _ctx.CloneHoldUntil = now + 350;
            bool dot = victim.StatusList.Any(s => s.StatusId == EurekaCloneHunt.Dot && s.SourceId == player.EntityId);
            bool aggro = EnemyChaseHelper.IsAggroedToPlayer(cloneId);
            long elapsed = now - cloneAt;
            bool confirmed = dd->Items[(int)cloneSlot].Count < cloneStock ||
                _ctx.Knowledge.Floor?.WasPomanderUseConfirmed(cloneSlot) == true;
            // Submit every eligible update. The item executor owns animation lock and pending deduplication.
            if (!confirmed && elapsed < 5000 && slot == cloneSlot && stock && ItemUse.Pending == null &&
                EurekaCloneHunt.CanStorm(cloneAttempted, dot, aggro, victim.CurrentHp < clone.Hp,
                    !ItemUse.DispatchedThisUpdate) &&
                Items.TryUsePomander(slot, dd, "U Meracydian Clone after Thunder III"))
            {
                cloneDispatched = eurekaStormDispatched = true;
                DreadEvent("clone-storm", new { target = cloneId, elapsedMs = elapsed, dot, aggro });
            }
            if (!confirmed && elapsed < 5000)
            {
                if (!cloneDispatched && elapsed < 1000) return true;
                if (CloneDistance(feet, cloneExit) < .8f) { _navigation.Cancel(); return true; }
                if (_navBitmap.CanTraverse(feet, cloneExit)) return Move(cloneExit, .6f);
            }
            DreadEvent("clone-storm-result", new { target = cloneId, elapsedMs = elapsed, confirmed });
            cloneStage = CloneStage.Retreat;
            cloneAt = now;
            _ctx.CloneHoldUntil = 0;
            _ctx.CloneOutputStopped = false;
            return Move(cloneExit, .6f);
        }

        var manager = ActionManager.Instance();
        bool ready = manager != null && !manager->ActionQueued && !player.IsCasting &&
            manager->GetAdjustedActionId(EurekaCloneHunt.Thunder) == EurekaCloneHunt.Thunder &&
            manager->IsActionOffCooldown(ActionType.Action, EurekaCloneHunt.Thunder) &&
            ActionManager.GetAdjustedCastTime(ActionType.Action, EurekaCloneHunt.Thunder, true) == 0;
        if (!EurekaCloneHunt.CanStart(player.ClassJob.RowId, EurekaCloneHunt.Clone, true,
                HasLocalPlayerStatus(EurekaCloneHunt.Thunderhead), ready, stock && ItemUse.Pending == null &&
                !ItemUse.DispatchedThisUpdate && CanAttemptPomanderUse(), Service.Condition[ConditionFlag.InCombat], _ctx.Duty.PassageOpen) ||
            !EurekaRuntime.TryRead(3, Service.ClientState.TerritoryType, Floor, now, out var phase) ||
            phase.Phase != EurekaPhase.OpenPassage || !phase.AllowNewTargets)
        { EndCloneHunt("not-ready"); return false; }
        if (!CloneHuntActive)
        {
            cloneNext = now + 250;
            var candidate = Service.GameObjects.OfType<IBattleNpc>()
                .Where(m => m.NameId == EurekaCloneHunt.Clone && IsLivingDread(m) &&
                    !EnemyChaseHelper.IsAggroedToPlayer(m.GameObjectId) && m.CurrentHp == m.MaxHp)
                .OrderBy(m => Math.Abs(CloneDistance(feet,m.Position) - EurekaCloneHunt.Stand))
                .FirstOrDefault(m => CloneRoute(feet, m.Position, out _, out _));
            if (candidate == null) return false;
            clone = DreadSnapshot.Capture(candidate);
            cloneId = candidate.GameObjectId;
            cloneStage = CloneStage.Position;
            cloneAt = now;
            _ctx.CloneOutputStopped = false;
            CancelCoordMovement();
        }
        _ctx.CloneHoldUntil = now + 350;
        if (now-cloneAt > 6000 || CombatTargetingHelpers.GetBattleCharaByGameObjectId(cloneId) is not IBattleNpc mob ||
            !clone.Matches(mob) || !IsLivingDread(mob) || mob.CurrentHp != clone.Hp ||
            EnemyChaseHelper.IsAggroedToPlayer(cloneId) || !CloneRoute(feet, mob.Position, out var stand, out cloneExit))
        { EndCloneHunt("lost-setup"); return false; }
        if (!_ctx.CloneOutputStopped)
        {
            if (now-cloneAt < 800) return true;
            cloneAttempted = true; EndCloneHunt("rotation-not-confirmed"); return false;
        }
        if (!EurekaCloneHunt.InBand(CloneDistance(feet, mob.Position))) return Move(stand, .15f);
        _navigation.Cancel();
        if (!CombatPositionNavigation.CheckAttack(feet, mob.Position, 25).Allowed ||
            manager->GetActionStatus(ActionType.Action, EurekaCloneHunt.Thunder, cloneId) != Service.ActionStatus_Ready)
        { EndCloneHunt("thunder-unavailable"); return false; }

        bool accepted = FsdActionExecutor.TryUseAction(ActionType.Action, EurekaCloneHunt.Thunder, cloneId, requireReady:true);
        if (!accepted) { EndCloneHunt("thunder-rejected"); return false; }
        cloneAttempted = true;
        cloneSlot = slot;
        cloneStock = dd->Items[(int)slot].Count;
        cloneDispatched = false;
        cloneStage = CloneStage.ThunderSent;
        cloneAt = now;
        DreadEvent("clone-thunder", new { target = cloneId, distance = CloneDistance(feet, mob.Position), slot });
        // Process the queued Vortex immediately, now in ThunderSent.
        return TickCloneHunt(dd);
    }
}
