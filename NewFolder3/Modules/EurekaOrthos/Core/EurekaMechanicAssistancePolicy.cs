namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public readonly record struct EurekaMechanicAssistanceFacts(uint Dungeon, uint Territory, int Floor,
    bool Enabled = true, bool InDuty = true, bool Ready = true, bool Alive = true,
    bool Transitioning = false, bool Cancelled = false, bool Failed = false, bool Complete = false);

public static class EurekaMechanicAssistancePolicy
{
    public static bool Allows(in EurekaMechanicAssistanceFacts f) => f.Enabled && f.InDuty && f.Ready && f.Alive &&
        !f.Transitioning && !f.Cancelled && !f.Failed && !f.Complete &&
        EurekaAssistancePolicy.Decide(f.Dungeon, f.Territory, f.Floor, true, false) == EurekaAssistanceMode.Manual;
}
