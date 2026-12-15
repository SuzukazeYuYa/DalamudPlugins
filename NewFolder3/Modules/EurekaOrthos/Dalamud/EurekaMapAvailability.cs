using DeepDungeon.Fsd.Dalamud.Map;

namespace DeepDungeon.Fsd.Dalamud;

internal static class EurekaMapAvailability
{
    internal static bool ValidateCurrent(uint dungeon, int floor, out string error) =>
        ValidateCurrent(dungeon, floor, out _, out error);

    internal static unsafe bool ValidateCurrent(uint dungeon, int floor, out bool missing, out string error)
    {
        missing = false;
        var framework = FFXIVClientStructs.FFXIV.Client.Game.Event.EventFramework.Instance();
        var dd = framework == null ? null : framework->GetInstanceContentDeepDungeon();
        if (dd == null || dd->DeepDungeonId != dungeon || dd->Floor != floor ||
            !Core.EurekaOrthos.EurekaFloorPolicy.Matches(dungeon, Service.ClientState.TerritoryType, floor))
        { error = "U宫现场已变化，请等待楼层数据稳定。"; return false; }
        if (FloorMapKey.For(dd) is { } key)
        {
            if (!Has(key))
            { missing = true; error = $"缺少U宫导航底图 {key}。"; return false; }
            if (FloorMap.Get(key, (byte)floor) == null)
            { missing = true; error = $"U宫底图 {key} 未通过原版读取校验：{FloorMap.Error}"; return false; }
        }
        error = string.Empty;
        return true;
    }

    internal static Stream? Open(FloorMapKey key) => key.Dungeon == 3
        ? typeof(EurekaMapAvailability).Assembly.GetManifestResourceStream($"Fsd.EurekaOrthos.FloorMaps.{key}.map.gz")
        : null;

    internal static bool Has(FloorMapKey key)
    {
        using var map = Open(key);
        return map != null;
    }
}
