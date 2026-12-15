namespace NewFolder3;

public sealed partial class Configuration
{
    public EurekaHostSettings Eureka { get; set; } = new();

    // Runs at config load, including non-UI entry. Existing shared profiles always win.
    internal void InitializeEurekaShellPreferences()
    {
        Eureka ??= new();
        DeepDungeon.Fsd.Core.EurekaOrthos.EurekaRuntime.SteadyChestStrategy = Eureka.SteadyChestStrategy;
        var profiles = Fsd.Farming.FreeExplorationProfiles ??= new();
        if (!profiles.TryGetValue(3, out var preferences) || preferences == null)
            profiles[3] = new DeepDungeon.Fsd.Runtime.FreeExplorationPreferences
            {
                StartFloor = Eureka.StartFloor, EndFloor = Eureka.EndFloor,
                Cycles = Math.Max(1, Eureka.Cycles), Infinite = Eureka.Infinite,
                OpenGold = Eureka.OpenGold, OpenSilver = Eureka.OpenSilver,
                OpenBronze = Eureka.OpenBronze, BandedEnabled = Eureka.Hoard
            };
    }
}

public sealed class EurekaHostSettings
{
    public bool SteadyChestStrategy { get; set; }
    public bool OpenGold { get; set; } = true;
    public bool OpenSilver { get; set; } = true;
    public bool OpenBronze { get; set; }
    public bool Hoard { get; set; }
    public int StartFloor { get; set; } = 1;
    public int EndFloor { get; set; } = 30;
    public int Cycles { get; set; } = 1;
    public bool Infinite { get; set; } = true;
}
