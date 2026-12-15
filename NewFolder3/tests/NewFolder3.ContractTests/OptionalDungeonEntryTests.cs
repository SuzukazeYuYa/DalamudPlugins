using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Runtime;
using DeepDungeon.Fsd.Dalamud;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NewFolder3;

internal static class OptionalDungeonEntryTests
{
    internal static int Run()
    {
#if NEWFOLDER3_U_MODULE
        const bool enabled = true;
#else
        const bool enabled = false;
#endif
        void Assert(bool value) { if (!value) throw new Exception("Optional dungeon entry isolation failed."); }
        Assert(ExtensionDungeonCatalog.TryGet(3, out _) == enabled);
        Assert(FreeExplorationPolicy.TryCreate(3, 21, 100, 4, true, default, false, false, out var plan, out _) == enabled);
        Assert(FreeExplorationPolicy.NewSaveStarts(3).SequenceEqual(enabled ? new[] { 1, 21 } : Array.Empty<int>()));
        foreach (bool ordinary in new[] { false, true })
        {
            Assert(FarmingPlan.TryCreate(FarmingMode.DeepProgression, SaveUse.Create, ordinary ? 21 : 1,
                1, false, false, true, true, false, out var descent, out _, 3, ordinary) == enabled);
            if (descent != null) Assert(TaskContinuationPolicy.ValidateMode(descent, 31, out _));
        }
        Assert(RelicFarmingPolicy.TryCreate(3, SaveUse.Create, 21, 1, false, new(false,true,true,false),
            out var grip, out _) == enabled);
        if (grip != null) Assert(TaskContinuationPolicy.ValidateMode(grip, 21, out _) && RelicFarmingPolicy.GetEndFloor(grip) == 30);
        var candidate = plan ?? new FarmingPlan(FarmingMode.DeepProgression, SaveUse.Create, 21, 4, true,
            false, false, false, false) { DungeonId = 3, FreeExploration = true, EndFloor = 100 };
        Assert(FloorsetPausePolicy.Supports(candidate) == enabled);
        Assert(!TaskContinuationPolicy.ValidateMode(candidate with { FreeExploration = false }, 31, out _));
        foreach (uint id in new uint[] { 0, 5, 99 }) Assert(!ExtensionDungeonCatalog.Supports(id));
        foreach (uint id in new uint[] { 1, 2, 4 }) Assert(ExtensionDungeonCatalog.Supports(id));
        void RejectedSelection(uint dungeon)
        {
            var engine = (FsdEngine)RuntimeHelpers.GetUninitializedObject(typeof(FsdEngine));
            var settings = new FsdSettings(); settings.Farming.DungeonId = dungeon;
            typeof(FsdEngine).GetField("_configuration", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(engine, settings);
            Assert(!engine.StartSelectedFarming(new()).Ok);
        }
        RejectedSelection(5);
#if NEWFOLDER3_U_MODULE
        var attached = candidate with { ManagedContinuation = true, ExternalSave = true,
            ExternalSaveCharacter = 123, ExternalSaveJob = 25, ContinuationStartFloor = 51 };
        Assert(TaskContinuationPolicy.FreeRestartFloor(3, 100, 1) == 1);
        Assert(TaskContinuationPolicy.FreeRestartFloor(3, 100, 21) == 21);
        Assert(TaskContinuationPolicy.FreeRestartFloor(3, 20, 21) == 1);
        Assert(TaskContinuationPolicy.FreeRestartFloor(2, 100, 1) == 21);
        Assert(!FloorsetPausePolicy.Supports(attached with { StartFloor = 11 }));
        var legacy = new FloorsetPauseCheckpoint(123, 25, attached, FloorsetResumeKind.RestartCycle, null, 2, 0);
        var pinned = legacy with { Kind = FloorsetResumeKind.ContinueSave,
            Slot = new SaveSlotSnapshot(1, false, 81, "81", "BLM") { RowFingerprint = new string('A', 64) } };
        var resumed = pinned.WithConfiguredRestart(1);
        Assert(resumed.IsValid() && resumed.Plan.StartFloor == 1 && resumed.Slot == pinned.Slot);
        Assert(resumed.Plan.ContinuationStartFloor == 51 && resumed.Slot?.StartFloor == 81);
        var bad = pinned with { Job = 31 };
        Assert(!bad.IsValid() && bad.WithConfiguredRestart(1) == bad);
        var corrected = legacy.WithConfiguredRestart(1);
        Assert(legacy.IsValid() && corrected.IsValid() && corrected.Plan.StartFloor == 1);
        Assert(corrected.Plan.ContinuationStartFloor == 51 && corrected.CompletedCycles == 2);
        Assert(legacy.WithConfiguredRestart(11) == legacy && legacy.WithConfiguredRestart(21) == legacy);
        Assert(FarmingSessionPolicy.Decide(corrected.Plan, new(71, true, false, false, false)).NextFloor == 81);
        var terminal = FarmingSessionPolicy.Decide(corrected.Plan, new(91, true, false, false, false));
        Assert(terminal.CountCycle && terminal.NextFloor == 1);
        Assert(FarmingSessionPolicy.Decide(legacy.Plan, new(91, true, false, false, false)).NextFloor == 21);
        Console.WriteLine("  ok  U continuation keeps source and honors configured restart");
#endif
#if !NEWFOLDER3_U_MODULE
        RejectedSelection(3); // Removing a module must never fall through into a different dungeon.
#endif
        Console.WriteLine("  ok  optional-dungeon-entry-isolation-" + (enabled ? "on" : "off"));
        return 1;
    }
}
