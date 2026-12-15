namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public enum EurekaAssistanceMode { Inactive, Manual, Explore, Boss, Reward }

public static class EurekaAssistancePolicy
{
    public static bool TryAttach(in ContinueExplorationFacts f, uint territory, out int group, out string error)
    {
        group = 0;
        error = f.Running ? "请先停止当前任务。"
            : !f.InDeepDungeonTerritory || !f.InDuty ? "请先进入U宫31–100层。"
            : f.Transitioning ? "请等待过图或过场结束。"
            : !f.PlayerAlive || f.Character == 0 || f.Job == 0 ? "等待角色存活且资料载入完成。"
            : !f.ObservationValid || !f.FloorClassified ? "等待可靠的地宫楼层资料。"
            : f.DungeonId != f.TerritoryDungeonId || f.Floor < 31 ||
                !EurekaFloorPolicy.Matches(f.DungeonId, territory, f.Floor) ? "半自动辅助仅支持U宫31–100层。"
            : f.RangeStart != (f.Floor - 1) / 10 * 10 + 1 || f.RangeEnd != f.RangeStart + 9
                ? "区域与楼层不符，请等待数据稳定。" : string.Empty;
        if (error.Length != 0) return false;
        group = f.RangeStart;
        return true;
    }

    public static EurekaAssistanceMode Decide(uint dungeon, uint territory, int floor, bool ready, bool hasMap)
    {
        // One capability decision for the shared task, including automatic recovery
        // when a missing-map floor is followed by a mapped floor or known boss.
        if (!ready || !EurekaFloorPolicy.Matches(dungeon, territory, floor))
            return EurekaAssistanceMode.Inactive;
        if (floor == 100) return EurekaAssistanceMode.Reward;
        if (floor % 10 == 0 || floor == 99) return EurekaAssistanceMode.Boss;
        return hasMap ? EurekaAssistanceMode.Explore : EurekaAssistanceMode.Manual;
    }
}
