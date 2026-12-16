using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Runtime;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using OmenTools;

namespace NewFolder3;

internal sealed unsafe partial class YAxisAdjustController
{
    private bool eurekaOwnsHeight;
    // 模組接管高度時只登記運行期偏移，不回寫手動設定，離開 U 宮後手動值立即恢復。
    private bool eurekaHeightOwned;
    private float eurekaHeightOffset;
    private long eurekaHeightAt = long.MinValue;
    private string? eurekaExportNotice;
    internal Func<bool> EurekaRunActive { private get; set; } = static () => false;

    internal void UpdateEurekaHeight(FsdApplication application)
    {
        var state = application.CurrentDeepDungeonState;
        eurekaOwnsHeight = state.DungeonId == 3 && state.IsInDeepDungeonTerritory;
        var decision = application.ResolveEurekaHeight(_configuration.AutoYAxisAdjustment);
        bool active = eurekaOwnsHeight && _configuration.AutoYAxisAdjustment &&
            state is { IsValid: true, IsInDuty: true, IsTransitioning: false } &&
            decision.OwnsFlow && EurekaHeightLive(state);
        eurekaHeightOwned = active;
        eurekaHeightOffset = active ? decision.Offset : 0f;
        eurekaHeightAt = active ? Environment.TickCount64 : long.MinValue;
    }

    // NaN 代表模組此刻沒有接管高度，呼叫端改用手動偏移。
    internal float ResolveEurekaHeightOffset()
    {
        if (!eurekaHeightOwned) return float.NaN;
        if (Environment.TickCount64 - eurekaHeightAt > 1000) return float.NaN;
        return eurekaHeightOffset;
    }

    private bool EurekaHeightLive(in DeepDungeonStateSnapshot state)
    {
        if (_disposed || !EurekaRuntime.Enabled || !EurekaRunActive()) return false;
        if (_objects.LocalPlayer is not { IsDead: false }) return false;
        if (_configuration.MovementYDisableInParty && _party.Length > 1) return false;
        var framework = EventFramework.Instance();
        var dd = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        if (dd == null || dd->DeepDungeonId != 3 || dd->Floor != state.Floor) return false;
        if (!EurekaFloorPolicy.Matches(dd->DeepDungeonId, DService.Instance().ClientState.TerritoryType, dd->Floor))
            return false;
        var conditions = DService.Instance().Condition;
        return !conditions[ConditionFlag.BetweenAreas] && !conditions[ConditionFlag.BetweenAreas51] &&
            !conditions[ConditionFlag.WatchingCutscene] && !conditions[ConditionFlag.OccupiedInCutSceneEvent];
    }

    internal void DrawEurekaSettings(FsdApplication application)
    {
        var settings = _configuration.Eureka ??= new();
        bool steadyLoot = settings.SteadyChestStrategy;
        if (ImGui.Checkbox("稳健的箱子策略##eureka_steady_chest_strategy", ref steadyLoot))
        {
            settings.SteadyChestStrategy = EurekaRuntime.SteadyChestStrategy = steadyLoot;
            _configuration.Save(_configuration.Fsd);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("开启后，门开了也会继续搜遍全层，尽量开完你勾选的箱子。\n关闭后，优先下楼，顺路开箱，时间紧就少绕路。\n强化不高、药不多时，推荐开启。");
        if (ImGui.Button("导出U宫日志##eureka_export"))
        {
            try { eurekaExportNotice = "已导出：" + application.ExportEurekaLogs(); }
            catch (Exception error) { eurekaExportNotice = "导出失败：" + error.Message; }
        }
        if (eurekaExportNotice != null) ImGui.TextWrapped(eurekaExportNotice);
        ImGui.TextWrapped("31–100层由U宫模块决定自动或手动。暂停、保留存档与循环统一使用上方所选模式设置。");
        ImGui.Separator();
        ImGui.TextWrapped("通用移速、最大加速度、防踢、强制移动、GCD保护和输出预设沿用扩展壳，请在说明页设置。地图按地宫隔离。普通层的-7开箱和+14战斗需实测。");
    }
}
