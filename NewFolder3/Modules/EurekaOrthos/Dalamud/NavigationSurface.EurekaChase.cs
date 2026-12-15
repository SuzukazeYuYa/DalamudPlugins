using System.Numerics;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud.Coord;

internal sealed partial class NavigationSurface
{
    private readonly EurekaChaseRecovery chaseRecovery = new();
    private long chaseWrites;
    private bool chasingWaypoint;

    private unsafe bool PrepareEurekaChase(DateTime now, Vector3 player, EncounterPlanningSnapshot? snap,
        ref INavigationGrid? map, NavigationRegionGoal? region, out Vector3 waypoint)
    {
        waypoint = default;
        bool wrote = chaseWrites != _nativeWrites;
        chaseWrites = _nativeWrites;
        string? change = null;
        bool pursuing = EurekaRuntime.Enabled && map != null && region != null && region == _attackRegion &&
            !region.Holding && snap == null && !_observed.ForcedMovement && !_observed.MovementLocked &&
            _observed.NativeInputAllowed == true && _observed.Displacement == null &&
            !MechanicExecutionState.ActionsBlocked && !MechanicExecutionState.MovementBlocked &&
            Service.LocalPlayer is { IsDead:false, IsCasting:false } && !GameState.DutyState.IsClientTransitioning;
        var framework = pursuing ? EventFramework.Instance() : null;
        var dd = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        if (dd != null && dd->Floor % 10 != 0 && dd->Floor != 99 &&
            EurekaRuntime.TryRead(dd->DeepDungeonId, Service.ClientState.TerritoryType, dd->Floor,
                Environment.TickCount64, out var phase) &&
            phase.Phase is EurekaPhase.OpenPassage or EurekaPhase.FinishCombat &&
            EurekaRuntime.Frame is { } frame)
        {
            bool driving = wrote && _direct.Enabled && _nativeAppliedInput.LengthSquared() > .01f &&
                (now-_nativeWriteAtUtc).TotalSeconds is >= 0 and < .25;
            change = chaseRecovery.Update(map!,frame.Generation,now,_observed.Position,
                new(_nativeWriteDestination.X,_nativeWriteDestination.Z),driving);
            map = chaseRecovery.Grid;
            if (change != null)
                _record("eureka-chase-recovery",new { floor = frame.Floor, step = change,
                    target = region!.TargetId, x = player.X, z = player.Z,
                    nextX = chaseRecovery.Waypoint?.X, nextZ = chaseRecovery.Waypoint?.Y });
        }
        else chaseRecovery.Reset();

        bool detour = chaseRecovery.Waypoint.HasValue;
        if (change != null || detour != chasingWaypoint)
        {
            InvalidatePlanning(now);
            DropRoute();
            ReleaseDirect();
            if (change == "reset") region!.ClearRejected();
        }
        chasingWaypoint = detour;
        if (chaseRecovery.Waypoint is not { } p) return false;
        waypoint = new(p.X,player.Y,p.Y);
        return true;
    }
}
