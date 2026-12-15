using System.Numerics;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud.Coord;

internal sealed partial class NavigationSurface
{
    private readonly EurekaBoss40Navigation eurekaBoss40 = new();

    // Capture the native floor gate on the framework thread. The direction lock
    // is deliberately restricted to the Eureka Orthos floor-40 boss encounter.
    private static unsafe bool IsEurekaBoss40(EncounterPlanningSnapshot? snapshot)
    {
        if (snapshot is not { Territory: 1102, BossOID: 0x3D1D, EurekaTwister: not null }
            || Service.ClientState.TerritoryType != 1102
            || Service.LocalPlayer is not { IsDead: false }
            || GameState.DutyState.IsClientTransitioning) return false;
        var framework = EventFramework.Instance();
        var dungeon = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        return dungeon != null && dungeon->DeepDungeonId == 3 && dungeon->Floor == 40
            && EurekaRuntime.TryRead(3, 1102, 40, Environment.TickCount64, out var phase)
            && phase.Phase == EurekaPhase.Boss;
    }

    private bool eurekaTwisterDriving;

    private bool DriveEurekaTwister(EncounterPlanningSnapshot? snapshot, Vector3 player, NavigationObservation observation, DateTime now)
    {
        NavigationCommand? command = null;
        if (IsEurekaBoss40(snapshot)) command = eurekaBoss40.Step(snapshot!, observation, _lastDirection);
        else eurekaBoss40.Reset();
        if (command == null)
        {
            if (eurekaTwisterDriving)
            {
                eurekaTwisterDriving = false;
                ReleaseDirect();
            }
            return false;
        }
        if (!eurekaTwisterDriving)
        {
            InvalidatePlanning(now);
            DropRoute();
            eurekaTwisterDriving = true;
            _issuedPlanId = 0;
        }
        _commandedTarget = new(command.Value.Target.X, player.Y, command.Value.Target.Y);
        try { ApplyEurekaMechanicMove(command.Value, player, now); }
        catch (Exception ex)
        {
            _failure = ex.Message;
            ReleaseDirect();
            Diag(now, "u40-twister-input-unavailable");
            return true;
        }
        Diag(now, command.Value.Kind == NavigationCommandKind.Move ? "u40-twister-straight" : "u40-twister-hold");
        return true;
    }
}
