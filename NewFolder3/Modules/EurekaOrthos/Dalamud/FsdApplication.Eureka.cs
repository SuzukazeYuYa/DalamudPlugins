using DeepDungeon.Fsd.Core.EurekaOrthos;

namespace DeepDungeon.Fsd.Dalamud;

public sealed partial class FsdApplication
{
    public void SetEurekaDisplacementProtection(Func<uint, uint, int, bool> isActive)
    {
        if (_ownedEncounter != null) _ownedEncounter.EurekaDisplacementProtection = isActive;
    }

    public void StopEurekaOrthos() => _module.StopEurekaOrthos();
    public string ExportEurekaLogs() => EurekaDiagnostics.ExportToDesktop();
}

internal partial class FsdEngine
{
    internal void StopEurekaOrthos()
    {
        if (_ddHost?.Context?.FarmingPlan?.DungeonId == 3)
            _ddHost.StopFsd("eureka-stop", new { dungeon = 3 });
        EurekaRuntime.Clear();
        EurekaDemicloneRuntime.End();
        EurekaDiagnostics.End("requested-stop");
    }
}
