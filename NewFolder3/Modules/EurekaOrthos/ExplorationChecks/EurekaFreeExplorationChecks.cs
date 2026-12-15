using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.Runtime;
using DeepDungeon.Fsd.Dalamud.Runtime.Scenarios;
using DeepDungeon.Fsd.Runtime;

internal static class EurekaFreeExplorationChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var builder = typeof(FsdEngine).GetMethod("TryCreateContinuationPlan", flags)!;
        FarmingPlan Continued(int group, int end, bool keep, bool infinite, int mask = 15)
        {
            var settings = new FsdSettings();
            settings.Farming.DungeonId = 3;
            settings.Farming.FreeExploration = true;
            settings.Farming.Mode = FarmingMode.DeepProgression;
            var p = settings.Farming.GetFreeExplorationPreferences();
            p.EndFloor = end; p.Cycles = 3; p.Infinite = infinite; p.KeepSave = keep;
            p.BandedEnabled = (mask & 1) != 0; p.OpenGold = (mask & 2) != 0;
            p.OpenSilver = (mask & 4) != 0; p.OpenBronze = (mask & 8) != 0;
            p.AggressiveChestInteraction = true;
            p.BlindSearchRangeEnabled = true; p.BlindSearchStartFloor = 5; p.BlindSearchEndFloor = 9;
            var engine = (FsdEngine)RuntimeHelpers.GetUninitializedObject(typeof(FsdEngine));
            typeof(FsdEngine).GetField("_configuration", flags)!.SetValue(engine, settings);
            object?[] args = [3u, group, 123ul, 31u, null, null];
            Check((bool)builder.Invoke(engine, args)!, "actual shared selected-mode continuation builder: " + args[5]);
            Check(settings.Farming.FreeExploration && !settings.Farming.RelicMaterial && !settings.Farming.StartFromHighestFloor,
                "API respects selected free exploration before selecting preferences");
            return (FarmingPlan)args[4]!;
        }
        Check(FreeExplorationPolicy.NewSaveStarts(3).SequenceEqual(new[] { 1, 21 }), "U declares only native new-save starts");
        foreach (int end in Enumerable.Range(1, 10).Select(x => x * 10))
            foreach (int start in new[] { 1, 21 }.Where(x => x + 9 <= end))
                foreach (bool keep in new[] { false, true })
                    foreach (bool infinite in new[] { false, true })
                    {
                        Check(FreeExplorationPolicy.TryCreate(3, start, end, 3, infinite, new(true, true, true, true),
                            true, false, out var raw, out _, true, 5, 9), "shared factory supports all ten-floor endpoints through100");
                        var plan = TaskContinuationPolicy.WithRetention(raw!, keep);
                        Check(plan.KeepSave == keep && plan.TargetCycles == (keep ? 1 : 3) && plan.Infinite == (!keep && infinite),
                            "no automatic single/retained override for later floors");
                        Check(FloorsetPausePolicy.Supports(plan), "shared pause supports optional free-exploration plan");
                        for (int group = start; group < end; group += 10)
                        {
                            var passed = FarmingSessionPolicy.Decide(plan, new(group, true, false, false, false));
                            bool final = group + 9 == end;
                            Check(passed.CountCycle == final && passed.DeleteOwnedSave == (!keep && final) &&
                                passed.StopAfterAttempt == (keep && final) && passed.Error.Length == 0,
                                "only the selected target completes a cycle, including cross30");
                            Check(passed.NextFloor == (final ? keep ? group : start : group + 10), "native group progression is shared");
                            var failed = FarmingSessionPolicy.Decide(plan, new(group, false, true, false, false));
                            Check(!failed.CountCycle && failed.RecoverFailure && failed.DeleteOwnedSave == !keep &&
                                !failed.StopAfterAttempt, "retained recovery must verify before deleting");
                            var source = Slot(1, group);
                            var reconciled = FailedAttemptRecoveryPolicy.Reconcile(plan, failed, source);
                            Check(reconciled.RecoverFailure && !reconciled.DeleteOwnedSave && reconciled.NextFloor == group,
                                "native-enterable failed save resumes; invalid one follows existing cleanup");
                        }
                    }
        foreach (int group in Enumerable.Range(0, 10).Select(x => x * 10 + 1))
            foreach (int end in Enumerable.Range((group + 9) / 10, (100 - group + 1) / 10).Select(x => x * 10))
                foreach (bool keep in new[] { false, true })
                    foreach (bool infinite in new[] { false, true })
                    {
                        var plan = Continued(group, end, keep, infinite);
                        Check(plan is { DungeonId: 3, FreeExploration: true, ExternalSave: true, ManagedContinuation: true } &&
                            plan.ContinuationStartFloor == group && plan.StartFloor == (end >= 30 ? 21 : 1) && plan.EndFloor == end,
                            "first actual progress retained, subsequent rounds use highest legal native start");
                        Check(TaskContinuationPolicy.IsValidManagedPlan(plan) && TaskContinuationPolicy.PreserveSave(plan) == keep,
                            "new source uses shared explicit management consent, not legacy protected-save policy");
                        var session = new FarmingSession(plan);
                        session.AttachCurrentDuty(group);
                        Check(session.NextFloor == group && session.PendingDutyAttachment && session.NeedsContinuationSource,
                            "current-duty continuation needs no guessed slot");
                        session.ConfirmDutyAttachment();
                        session.BindContinuationSource(Slot(1, group));
                        Check(session.OwnedSlot == 1 && !session.NeedsContinuationSource, "source bound only after native verification");
                        if (group + 9 < end)
                        {
                            var pause = new FloorsetPauseCheckpoint(123, 31, plan, FloorsetResumeKind.ContinueSave, Slot(1, group + 10), 0, 2);
                            Check(pause.IsValid() && JsonSerializer.Deserialize<FloorsetPauseCheckpoint>(JsonSerializer.Serialize(pause))!.IsValid(),
                                "shared pause checkpoint serializes/resumes later U floors without another save format");
                        }
                        var restart = new FloorsetPauseCheckpoint(123, 31, plan, FloorsetResumeKind.RestartCycle, null, 1, 2);
                        Check(restart.IsValid() == !keep, "retention excludes next-cycle restart through shared checkpoint validation");
                    }
        foreach (int mask in Enumerable.Range(0, 16))
        {
            var p = Continued(51, 100, false, true, mask);
            Check(p.BandedEnabled == ((mask & 1) != 0) && p.OpenGold == ((mask & 2) != 0) &&
                p.OpenSilver == ((mask & 4) != 0) && p.OpenBronze == ((mask & 8) != 0) && p.FreeAggressiveChestInteraction,
                "all free target choices enter the actual plan unchanged");
            Check(FreeBlindSearchPolicy.AllowsBlind(p, 6) && !FreeBlindSearchPolicy.AllowsBlind(p, 4) &&
                !FreeBlindSearchPolicy.AllowsHoardTool(p, 4, FloorInitPlanner.IntuitionPomanderSlotIndex, false) &&
                FreeBlindSearchPolicy.AllowsHoardTool(p, 4, FloorInitPlanner.IntuitionPomanderSlotIndex, true),
                "shared blind-search and intuition controls retain their meanings");
        }
        for (int floor = 1; floor <= 100; floor++)
        {
            int group = (floor - 1) / 10 * 10 + 1;
            var f = new ContinueExplorationFacts(true, false, true, true, false, true, 123, 31, 3, 3, floor, group, group + 9, true);
            Check(ContinueExplorationPolicy.TryAttach(f, out int actual, out _) && actual == group, "same in-duty continue entry for1–100");
            foreach (var bad in new[] { f with { TerritoryDungeonId = 4 }, f with { ObservationValid = false },
                f with { InDuty = false }, f with { Floor = 101 }, f with { RangeEnd = group + 8 } })
                Check(!ContinueExplorationPolicy.TryAttach(bad, out _, out _), "unreliable source cannot authorize entry");
        }
        foreach (int group in new[] { 1, 11, 21, 31, 91 })
        {
            var chosen = Slot(1, group); var other = Slot(0, group);
            Check(ExternalSavePolicy.TryValidate(chosen, [other, chosen], 3, out _), "same fresh two-slot policy for U later saves");
            foreach (var changed in new[] { chosen with { Empty = true }, chosen with { Enterable = false },
                chosen with { Identity = "other" }, chosen with { RowFingerprint = new('B', 64) } })
                Check(!ExternalSavePolicy.TryValidate(chosen, [other, changed], 3, out _), "source changes reject rather than guess");
            Check(!ExternalSavePolicy.TryValidate(chosen, [chosen], 3, out _), "partial native list is never accepted");
        }
        var selected = typeof(FsdEngine).GetMethod("StartSelectedFarming")!;
        var free = typeof(FsdEngine).GetMethod("StartFreeExploration", flags)!;
        var continued = typeof(FsdEngine).GetMethod("StartModeContinuation", flags)!;
        var resume = typeof(FsdEngine).GetMethod("ResumeLocalFloorsetPause", flags)!;
        var factory = typeof(FsdEngine).GetMethod("CreateLocalFarmingScenario", flags)!;
        Check(EurekaStartupChecks.Calls(selected).Contains(free), "selected entry calls shared free starter");
        foreach (var method in new[] { free, continued, resume })
        {
            // Factories are lambdas; inspect the generated closure as well as the entry method itself.
            var generated = typeof(FsdEngine).Assembly.GetTypes().SelectMany(t => t.GetMethods(flags))
                .Where(m => m.Name.Contains("<" + method.Name + ">", StringComparison.Ordinal)).ToArray();
            Check(generated.Any(m => EurekaStartupChecks.Calls(m).Contains(factory)), "every entry/resume builds the SAME FarmingScenario");
        }
        Check(typeof(FsdEngine).GetMethod("StartEurekaAssisted", flags) == null &&
            typeof(FsdEngine).GetMethod("StartEurekaFreeExploration", flags) == null &&
            typeof(FsdEngine).Assembly.GetType("DeepDungeon.Fsd.Dalamud.EurekaDutyScenario") == null &&
            typeof(FsdEngine).Assembly.GetType("DeepDungeon.Fsd.Dalamud.EurekaAssistedScenario") == null,
            "no parallel U task or assisted entry remains compiled");
        var updateFsd = typeof(RunHost).GetMethod("UpdateFsdMode", flags)!;
        Check(EurekaStartupChecks.Calls(typeof(RunHost).GetMethod("Update")!).Contains(updateFsd) &&
            EurekaStartupChecks.Calls(updateFsd).Any(m => m.Name == "AllowExtensionControllers"),
            "active shared host asks module about execution capability");
        Check(EurekaStartupChecks.Calls(typeof(FarmingScenario).GetMethod("BeginDuty", flags)!).Any(m => m.Name == "DutyEntered"),
            "module receives confirmed real entry/attachment lifecycle");
        foreach (int count in new[] { 1, 2 })
        foreach (int first in new[] { 0, 1 })
        {
            var plan = Continued(51, 100, true, false) with { TargetCycles = count, StartFloor = 1, SecondSaveStart = 21 };
            var session = new FarmingSession(plan, first);
            int clears = 0;
            for (int pass = 0; pass < count; pass++)
            {
                int current = pass == 0 ? first : 1 - first;
                if (pass == 1)
                {
                    session.QueueSecondSave(first);
                    Check(session.PendingSecondSlot == current && session.RequiredEmptySlot == null, "queue only other slot");
                    session.SelectSecondSave(Slot(current, 91), 91, false);
                }
                var pending = FarmingSessionPolicy.Decide(plan, new(91, false, true, false, false));
                Check(pending.RecoverFailure && !pending.CountCycle && !pending.DeleteOwnedSave &&
                    !TaskContinuationPolicy.CanDeleteSave(plan), "wipe never grants general deletion");
                var live = Slot(current, 91);
                var retry = FailedAttemptRecoveryPolicy.Reconcile(plan, pending, live, session.SecondSave);
                session.BindFailedSaveCheckpoint(live);
                session.CompleteAttempt(retry, 0);
                Check(session.OwnedSlot == current && session.NextFloor == 91 && retry.RecoverFailure &&
                    !retry.CountCycle && !retry.DeleteOwnedSave, "resume the same group");
                var lost = Slot(current, 99) with { FailedRun = true, Enterable = false };
                var safe = Slot(1 - current, 101) with { CompletedRun = true, Enterable = false };
                Check(FailedAttemptRecoveryPolicy.TryResolve([safe, lost], current, 91, session.Source.Pinned,
                    out var row, out _) && row == lost, "match failed row, never completed neighbour");
                using (var scenario = new FarmingScenario(session))
                {
                    var type = typeof(FarmingScenario);
                    type.GetField("_entryFloor", flags)!.SetValue(scenario, 91);
                    type.GetField("_verifiedFailedSave", flags)!.SetValue(scenario, lost);
                    bool MayDelete(SaveSlotSnapshot candidate) => type.GetMethod("ValidateOwnedSave", flags)!
                        .Invoke(scenario, [new[] { safe, candidate }]) == null;
                    Check(MayDelete(lost) && !MayDelete(live) && !MayDelete(lost with { RowFingerprint = new('F', 64) }) &&
                        !MayDelete(safe with { Index = current }) && !MayDelete(safe), "re-read exact failed slot before deletion");
                }
                foreach (var invalid in new[] { safe, lost with { FailedRun = false }, lost with { StartFloor = 101 },
                    lost with { CompletedRun = true }, lost with { RowFingerprint = "" }, lost with { Enterable = true } })
                    Check(FailedAttemptRecoveryPolicy.Reconcile(plan, pending, invalid, session.SecondSave) is
                        { StopAfterAttempt: true, RecoverFailure: false, CountCycle: false, DeleteOwnedSave: false },
                        "unknown, inconsistent or achieved saves always preserved");
                for (int i = 0; i < 3; i++)
                {
                    var rebuild = FailedAttemptRecoveryPolicy.Reconcile(plan, pending, lost, session.SecondSave);
                    Check(rebuild is { DeleteOwnedSave: true, RecoverFailure: true, CountCycle: false } &&
                        rebuild.NextFloor == (pass == 0 ? 1 : 21), "rebuild from configured origin for this slot");
                    session.ConfirmOwnedSaveDeleted();
                    session.CompleteAttempt(rebuild, 0);
                    Check(session.RequiredEmptySlot == current && !session.BindCreatedSave(1 - current) &&
                        session.OwnedSlot == -1 && session.BindCreatedSave(current) && session.SecondSave == (pass == 1),
                        "repeated wipes cannot switch slots or lose first completion");
                }
                var finish = FarmingSessionPolicy.Decide(plan, new(91, true, false, false, false));
                if (finish.CountCycle) clears++;
                Check(!finish.DeleteOwnedSave && clears == pass + 1 && session.Failures == 4 * clears, "count only successful targets");
            }
            Check(clears == count, "meet retained target exactly");
            foreach (var p in new[] { plan with { ManagedContinuation = false }, plan with { HoldOnFailure = true },
                plan with { CurrentDutyOnly = true } })
                Check(FarmingSessionPolicy.Decide(p, new(91, false, true, false, false)) is
                    { StopAfterAttempt: true, RecoverFailure: false, DeleteOwnedSave: false }, "protected task stays protected");
            Check(FarmingSessionPolicy.Decide(plan, new(91, false, true, false, true)) is
                { StopAfterAttempt: true, DeleteOwnedSave: false, RecoverFailure: false }, "manual stop overrides recovery");
        }
        foreach (uint unknown in new uint[] { 0, 5, 99 })
            Check(!FreeExplorationPolicy.TryCreate(unknown, 1, 100, 1, true, default, false, false, out _, out _), "no global allow-all dungeon change");
        Check(FarmingPlan.TryCreate(FarmingMode.DeepProgression, SaveUse.Create, 1, 1, false, false, true, true, false,
            out _, out _, 3), "U supports title descent from floor one");
        return checks;
    }

    private static SaveSlotSnapshot Slot(int index, int floor) => new(index, false, floor, floor.ToString(), "self")
    { RowFingerprint = new('A', 64) };
}
