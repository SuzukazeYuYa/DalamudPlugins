using System.Reflection;
using System.Reflection.Emit;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Dalamud.Runtime.Entry;
using DeepDungeon.Fsd.Runtime;
using System.Runtime.CompilerServices;

// Inspect the actual compiled click path: an unconditional native duty read in the
// UI caused .02 to reject every outside-duty start, despite healthy player state.
internal static class EurekaStartupChecks
{
    internal static int Run()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var draw = typeof(FsdEngine).GetMethod("DrawFarmingSelection", flags)!;
        var start = typeof(FsdEngine).GetMethod("StartFreeExploration", flags)!;
        foreach (var method in new[] { draw, start })
            if (Calls(method).Any(m => m.DeclaringType == typeof(DutyState) && m.Name == "Update"))
                throw new Exception("Outside-duty entry cannot query an absent native director.");
        var scenario = typeof(DeepDungeon.Fsd.Dalamud.Runtime.Scenarios.FarmingScenario);
        if (!Calls(scenario.GetMethod("TryEnterDuty", flags)!)
            .Any(m => m.DeclaringType == typeof(DungeonEntryController) && m.Name == "Update"))
            throw new Exception("Shared exploration must use the native validated entry controller.");
        int checks = 3;
        // Run just the normalization method without constructing native services.
        var engine = (FsdEngine)RuntimeHelpers.GetUninitializedObject(typeof(FsdEngine));
        var settings = new FsdSettings();
        typeof(FsdEngine).GetField("_configuration", flags)!.SetValue(engine, settings);
        var normalize = typeof(FsdEngine).GetMethod("GetEffectiveScenarioIndex", flags)!;
        foreach (uint dungeon in new uint[] { 1, 2, 3, 4 })
        {
            settings.Farming.DungeonId = dungeon;
            normalize.Invoke(engine, null);
            if (settings.Farming.DungeonId != dungeon)
                throw new Exception("Restoring an integrated dungeon choice must retain its identity.");
            checks++;
        }
        var labels = (string[])typeof(FsdEngine).GetField("FarmingDungeonLabels", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        if (labels.Length != 4 || labels[3] != "正统优雷卡")
            throw new Exception("FSD must expose U as a fourth dungeon, not replace another dungeon.");
        checks++;
        return checks;
    }

    private static readonly Dictionary<short, OpCode> Opcodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    internal static IEnumerable<MethodBase> Calls(MethodInfo method)
    {
        var il = method.GetMethodBody()!.GetILAsByteArray()!;
        for (int i = 0; i < il.Length;)
        {
            short code = il[i++];
            if (code == 0xfe) code = unchecked((short)(0xfe00 | il[i++]));
            var op = Opcodes[code];
            if (op.OperandType == OperandType.InlineMethod)
                yield return method.Module.ResolveMethod(BitConverter.ToInt32(il, i))!;
            i += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4,
            };
        }
    }
}
