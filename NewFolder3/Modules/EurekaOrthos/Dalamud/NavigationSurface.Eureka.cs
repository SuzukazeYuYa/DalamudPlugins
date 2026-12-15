using System.Numerics;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud.Coord;

internal sealed partial class NavigationSurface
{
    private readonly EurekaBoss30Navigation eurekaBoss30 = new();
    private bool eurekaLineDriving;

    private bool DriveEurekaBoss30Line(EncounterPlanningSnapshot? snapshot, Vector3 player, Vector3 goal,
        float radius, float speed, INavigationGrid? map, NavigationObservation observation, DateTime now)
    {
        NavigationCommand? command = null;
        if (IsEurekaBoss30(snapshot))
            command = eurekaBoss30.StepLine(new(now, _observed.Position, new(goal.X, goal.Z), radius, speed, map, snapshot)
                { PlayerId = _playerId(), Observation = observation, PlayerHeight = player.Y });
        else eurekaBoss30.ResetLine();
        if (command == null)
        {
            if (eurekaLineDriving)
            {
                eurekaLineDriving = false;
                ReleaseDirect();
                _nextReplan = now;
            }
            return false;
        }
        if (!eurekaLineDriving)
        {
            InvalidatePlanning(now);
            DropRoute();
            _issuedPlanId = 0;
            eurekaLineDriving = true;
        }
        _commandedTarget = new(command.Value.Target.X, player.Y, command.Value.Target.Y);
        try { ApplyEurekaMechanicMove(command.Value, player, now); }
        catch (Exception ex)
        {
            _failure = ex.Message;
            ReleaseDirect();
            Diag(now, "u30-line-input-unavailable");
            return true;
        }
        Diag(now, command.Value.Kind == NavigationCommandKind.Move ? "u30-line-escape" : "u30-line-hold");
        return true;
    }

    private long nextEurekaCastCancelAt;

    private unsafe bool CanPrioritizeEurekaMovement(EncounterPlanningSnapshot? snapshot, bool held)
    {
        if (!EurekaRuntime.Enabled || GameState.DutyState.IsClientTransitioning ||
            Service.LocalPlayer is not { IsDead: false } ||
            snapshot is not { BossDead: false } ||
            !(snapshot.RequiresTimedPlanning || snapshot.EurekaTwister != null || snapshot.EurekaFerocity != null) ||
            held || _observed.ForcedMovement || _observed.Displacement != null) return false;

        var framework = EventFramework.Instance();
        var dungeon = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        return dungeon != null && EurekaFloorPolicy.Matches(dungeon->DeepDungeonId,
            Service.ClientState.TerritoryType, dungeon->Floor);
    }

    private unsafe void PrioritizeEurekaMovement(DateTime now)
    {
        // The rotation provider stays in control. Cancel only a cast already in progress.
        var tick = Environment.TickCount64;
        if (tick < nextEurekaCastCancelAt || Service.LocalPlayer is not { IsCasting: true } player) return;
        var ui = UIState.Instance();
        if (ui == null) return;
        var castAction = player.CastActionId;
        ui->Hotbar.CancelCast();
        nextEurekaCastCancelAt = tick + 250;
        _record("eureka-movement-cast-cancel", new { castAction, at = now, _observed.NativeInputAllowed });
    }

    private void ApplyEurekaMechanicMove(NavigationCommand command, Vector3 player, DateTime now)
    {
        if (command.Kind == NavigationCommandKind.Move)
        {
            PrioritizeEurekaMovement(now);
            if (_observed.MovementLocked || _observed.ForcedMovement)
            {
                ReleaseDirect();
                return;
            }
        }
        NativeNavigationOutput.Apply(_direct, command, player);
    }

    // Capture native authorization/casting on the framework thread, never in a worker.
    private static unsafe bool IsEurekaBoss30(EncounterPlanningSnapshot? snapshot)
    {
        if (snapshot is not { Territory: 1101, BossOID: 0x3D9A, BossDead: false } ||
            Service.ClientState.TerritoryType != 1101 ||
            Service.LocalPlayer is not { IsDead: false } ||
            GameState.DutyState.IsClientTransitioning) return false;
        var framework = EventFramework.Instance();
        var dungeon = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        if (dungeon == null || dungeon->DeepDungeonId != 3 || dungeon->Floor != 30 ||
            !EurekaRuntime.TryRead(3, 1101, 30, Environment.TickCount64, out var phase) ||
            phase.Phase != EurekaPhase.Boss) return false;
        return true;
    }

    private static bool TryEurekaBoss30(in NavigationRequest request, out float castRemaining)
    {
        castRemaining = 0;
        if (!IsEurekaBoss30(request.Encounter)) return false;
        if (Service.LocalPlayer is { IsCasting: true } player)
            castRemaining = Math.Max(0, player.TotalCastTime - player.CurrentCastTime);
        return true;
    }

    private PlanCompletion ImproveEurekaBoss30(in NavigationRequest request, PlanCompletion original,
        float castRemaining, CancellationToken cancellation)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var route = eurekaBoss30.Improve(request, original.Route, original.Terrain, castRemaining, cancellation);
        if (ReferenceEquals(route, original.Route)) return original;
        return original with { Route = route, CompletedUtc = DateTime.UtcNow,
            ComputeMilliseconds = original.ComputeMilliseconds + System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            Diagnostics = original.Diagnostics with { Work = route.Reason ?? "u30", Solver = "u30-validated" } };
    }
}
