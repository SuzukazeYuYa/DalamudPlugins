namespace DeepDungeon.Fsd.Core;

/// <summary>Optional modules declare entry capabilities; no map, combat or movement policy lives here.</summary>
public sealed record ExtensionDungeonDefinition(uint Id, string Name, string ShortName, int MaxFloor,
    IReadOnlyList<int> NewSaveStarts);

public static class ExtensionDungeonCatalog
{
    private static readonly Dictionary<uint, ExtensionDungeonDefinition> Definitions = new();

    public static void Register(ExtensionDungeonDefinition definition)
    {
        if (definition.Id is 0 or 1 or 2 or 4 || string.IsNullOrWhiteSpace(definition.Name) ||
            string.IsNullOrWhiteSpace(definition.ShortName) || definition.MaxFloor != 100 ||
            definition.NewSaveStarts.Count == 0 || definition.NewSaveStarts.Distinct().Count() != definition.NewSaveStarts.Count ||
            definition.NewSaveStarts.Any(x => x < 1 || x + 9 > definition.MaxFloor || x % 10 != 1))
            throw new ArgumentException("Invalid optional dungeon definition.", nameof(definition));
        lock (Definitions)
        {
            if (Definitions.ContainsKey(definition.Id)) throw new InvalidOperationException("Dungeon already registered.");
            Definitions.Add(definition.Id, definition with
            { NewSaveStarts = Array.AsReadOnly(definition.NewSaveStarts.Order().ToArray()) });
        }
    }

    public static bool TryGet(uint id, out ExtensionDungeonDefinition definition)
    { lock (Definitions) return Definitions.TryGetValue(id, out definition!); }

    public static uint[] AdditionalIds()
    { lock (Definitions) return Definitions.Keys.Order().ToArray(); }

    public static bool Supports(uint id) => id is 1 or 2 or 4 || TryGet(id, out _);
    public static bool SupportsPlan(FarmingPlan plan) => plan.DungeonId is 1 or 2 or 4 ||
        TryGet(plan.DungeonId, out _) && plan.SaveUse == SaveUse.Create &&
        (plan.RelicMaterial ? RelicFarmingPolicy.IsValid(plan) :
         plan.Mode == FarmingMode.DeepProgression && !plan.CurrentDutyOnly &&
         (plan.FreeExploration ? !plan.OrdinaryDescent :
          plan.StartFloor == (plan.OrdinaryDescent ? OrdinaryDescentPolicy.HighestStartFloor(plan.DungeonId) : 1)));
    public static string Name(uint id) => id switch
    { 1 => "死者宮殿", 2 => "天之御柱", 4 => "朝聖交錯路", _ => TryGet(id, out var d) ? d.Name : "未知地宮" };
    public static string ShortName(uint id) => id switch
    { 1 => "死宮", 2 => "天宮", 4 => "PT", _ => TryGet(id, out var d) ? d.ShortName : "?" };
}
