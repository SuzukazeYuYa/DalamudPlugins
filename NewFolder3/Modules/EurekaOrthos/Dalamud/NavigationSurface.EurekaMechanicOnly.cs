using System.Numerics;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud.Coord;

internal sealed partial class NavigationSurface
{
    private Func<INavigationGrid?>? _eurekaLocalTerrain;
    internal void ConfigureEurekaMechanicOnly(Func<INavigationGrid?> terrain, Func<Vector3, Vector3, bool> canWalk)
    {
        _eurekaLocalTerrain = terrain;
        // The original gate (death/status/native displacement) remains first.
        var original = _direct.BeforeWalkInput;
        _direct.BeforeWalkInput = () =>
        {
            original?.Invoke();
            if (_direct.Enabled && (Service.LocalPlayer is not { IsDead: false } p || !canWalk(p.Position, _direct.DesiredPosition)))
                _direct.Release();
        };
    }
}
