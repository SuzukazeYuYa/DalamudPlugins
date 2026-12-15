namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public static class EurekaStartPolicy
{
    public static bool TryAttach(in ContinueExplorationFacts f, uint territory, out int group, out string error)
    {
        group = 0;
        error = f.Running ? "FSD已在运行。"
            : !f.InDeepDungeonTerritory || !f.InDuty ? "请先进入U宫1–30层，再点击接续。"
            : f.Transitioning ? "请等待过图或过场结束。"
            : !f.PlayerAlive || f.Character == 0 || f.Job == 0 ? "请等待角色存活且资料载入完成。"
            : !f.ObservationValid || !f.FloorClassified ? "等待可靠的地宫楼层资料。"
            : f.DungeonId != f.TerritoryDungeonId || f.Floor > 30 || !EurekaFloorPolicy.Matches(f.DungeonId, territory, f.Floor)
                ? "此测试版只支持U宫1–30层。"
            : f.RangeStart != (f.Floor - 1) / 10 * 10 + 1 || f.RangeEnd != f.RangeStart + 9
                ? "区域与楼层不符，请等待数据稳定。"
            : string.Empty;
        if (error.Length != 0) return false;
        group = f.RangeStart;
        return true;
    }
}
