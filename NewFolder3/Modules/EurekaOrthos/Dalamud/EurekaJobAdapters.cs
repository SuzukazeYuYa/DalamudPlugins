using global::Dalamud.Game.ClientState.JobGauge.Types;
using global::Dalamud.Game.ClientState.Objects.Types;
using DeepDungeon.Fsd.Core.EurekaOrthos;

namespace DeepDungeon.Fsd.Dalamud;

// One adapter per supported job. Native gauge access stays out of the pure policy.
internal interface IEurekaJobAdapter
{
    uint Job { get; }
    bool Supports(int level);
    uint DotStatus(bool area);
    uint AdditionalPull { get; }
    IEnumerable<EurekaSpell> Choose(EurekaCombatFrame frame, IBattleChara player);
}

internal static class EurekaJobs
{
    private static readonly string[] ExternalRotationChannels =
    [
        "AEAssist.CombatRoutine.IsRunning", "AEAssist4.AutorotationActive", "PromeRotation.IPC.IsRunning",
        "RotationSolverReborn.AutorotationActive", "WrathCombo.GetAutoRotationState"
    ];

    internal static bool CheckExternal(Func<string, bool?> read, out string error)
    {
        foreach (var name in ExternalRotationChannels)
        {
            try
            {
                // Missing IPC is common. Never toggle an unknown provider to probe it.
                if (read(name) != true) continue;
                error = $"检测到外部循环正在运行（{name}），请先停用，避免重复出招。";
                return false;
            }
            catch
            {
                error = $"无法确认外部循环状态（{name}），已暂停内置循环。";
                return false;
            }
        }
        error = string.Empty;
        return true;
    }

    private static readonly IEurekaJobAdapter[] Available = [new BlackMageAdapter()];
    internal static IEurekaJobAdapter? For(uint job, int level)
    {
        foreach (var adapter in Available)
            if (adapter.Job == job && adapter.Supports(level)) return adapter;
        return null;
    }
}

internal sealed class BlackMageAdapter : IEurekaJobAdapter
{
    private readonly EurekaBlackMage policy = new();
    public uint Job => policy.Job;
    public bool Supports(int level) => policy.Supports(level);
    public uint DotStatus(bool area) => area ? 1210u : 163u;
    public uint AdditionalPull => 0; // Active pulls suspended in BLM03.
    public IEnumerable<EurekaSpell> Choose(EurekaCombatFrame frame, IBattleChara player)
    {
        var gauge = Service.JobGauges.Get<BLMGauge>();
        bool Has(uint id) => player.StatusList.Any(s => s.StatusId == id);
        return policy.Choose(frame,new(gauge.AstralFireStacks,gauge.UmbralIceStacks,
            gauge.UmbralHearts,gauge.PolyglotStacks,gauge.IsParadoxActive,
            Has(165),Has(3870),Has(167) || Has(1211)));
    }
}
