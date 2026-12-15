using System.Numerics;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud.Coord;

internal sealed partial class NavigationSurface
{
    private readonly EurekaBoss70Navigation _ferocity = new();
    private bool _pullDriving;
    private DateTime _nextPullLog;
    private uint _lastPullLine;
    private NavigationCommandKind? _lastPullCommand;

    private static unsafe bool IsEurekaBoss70(EncounterPlanningSnapshot? s)
    {
        if (s is not { Territory: 1105, BossOID: 0x3D1B, BossDead: false, EurekaFerocity: not null } ||
            Service.ClientState.TerritoryType != 1105 || Service.LocalPlayer is not { IsDead: false } ||
            GameState.DutyState.IsClientTransitioning) return false;
        var framework = EventFramework.Instance();
        var dungeon = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        return dungeon != null && dungeon->DeepDungeonId == 3 && dungeon->Floor == 70 &&
            EurekaRuntime.TryRead(3, 1105, 70, Environment.TickCount64, out var phase) && phase.Phase == EurekaPhase.Boss;
    }

    private bool DriveEurekaFerocity(EncounterPlanningSnapshot? s, Vector3 player, NavigationObservation obs,
        DateTime now, float speed, bool held)
    {
        NavigationCommand? command = null;
        if (IsEurekaBoss70(s))
            command = _ferocity.Step(s!, obs with { MovementLocked = held || obs.MovementLocked }, speed);
        else _ferocity.Reset();
        if (command == null)
        {
            if (_pullDriving)
            {
                EurekaFerocitySpeed.Request(0, 0);
                _pullDriving = false;
                ReleaseDirect();
                _nextReplan = now;
                _record("eureka-ferocity-release", new { result = s?.EurekaFerocityResult, fallback = s?.EurekaFerocity != null });
            }
            return false;
        }
        var w = s!.EurekaFerocity!;
        var cmd = command.Value;
        if (!_pullDriving)
        {
            InvalidatePlanning(now);
            DropRoute();
            _issuedPlanId = 0;
            _pullDriving = true;
            _nextPullLog = default;
        }
        var move = cmd.Kind == NavigationCommandKind.Move;
        _commandedTarget = new(cmd.Target.X, player.Y, cmd.Target.Y);
        EurekaFerocitySpeed.Request(move ? s.EncounterId : 0, Environment.TickCount64);
        try { ApplyEurekaMechanicMove(cmd, player, now); }
        catch (Exception ex)
        {
            EurekaFerocitySpeed.Request(0, 0);
            _failure = ex.Message;
            ReleaseDirect();
            Diag(now, "u70-ferocity-input-unavailable");
            return true;
        }
        if (now >= _nextPullLog || w.Tether != _lastPullLine || _lastPullCommand != cmd.Kind)
        {
            _nextPullLog = now.AddMilliseconds(200);
            _lastPullLine = w.Tether;
            _lastPullCommand = cmd.Kind;
            _record("eureka-ferocity", new { w.Start, w.Tether, w.CastTarget, w.ReachBy, w.Deadline,
                boss = s.EncounterId, distance = Vector2.Distance(obs.Position, new(w.Origin.X, w.Origin.Z)),
                x = obs.Position.X, z = obs.Position.Y, targetX = cmd.Target.X, targetZ = cmd.Target.Y,
                move, speed, _ferocity.Retries, _observed.MovementLocked, obs.ForcedMovement });
        }
        Diag(now, move ? "u70-ferocity-pull" : "u70-ferocity-hold");
        return true;
    }
}
