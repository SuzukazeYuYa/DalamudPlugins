using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.Runtime.Floor;
using System.Reflection;
using MasterPlayer.MechanicRuntime;

internal static class EurekaEntryAndAssistanceChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        EurekaDemicloneDecision Tick(EurekaDemiclonePolicy p, long now, int u, int d, int o,
            int floor = 1, bool ready = true, bool allowed = true) =>
            p.Update(3, (uint)(1099 + (floor - 1) / 10), floor, now, ready, allowed, u, d, o);

        for (int u = 0; u <= 3; u++)
            for (int d = 0; d <= 3 - u; d++)
                for (int o = 0; o <= 3 - u - d; o++)
                    foreach (int floor in new[] { 1, 10, 31, 40, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99, 100 })
                    {
                        var p = new EurekaDemiclonePolicy(true);
                        Tick(p, 0, u, d, o, floor);
                        var decision = Tick(p, 1000, u, d, o, floor);
                        bool bossFloor = floor % 10 == 0 || floor == 99;
                        byte expected = floor == 100 ? (byte)0
                            : bossFloor ? o > 0 ? (byte)3 : u > 0 ? (byte)1 : d > 0 ? (byte)2 : (byte)0
                            : u + d + o < (floor >= 95 ? 2 : 3) ? (byte)0 : d > 0 ? (byte)2 : u > 0 ? (byte)1 : (byte)3;
                        Check(decision.Stone == expected, "entry inventory and boss/normal priority");
                        if (expected != 0)
                        {
                            p.Attempted(1000);
                            Check(Tick(p, 1500, u, d, o, floor).Stone == 0, "rejected dispatch is not spammed each frame");
                            var consumed = Tick(p, 2100, u - (expected == 1 ? 1 : 0),
                                d - (expected == 2 ? 1 : 0), o - (expected == 3 ? 1 : 0), floor);
                            Check(!consumed.Wait && consumed.Stone == 0, "inventory decrease confirms completion");
                            Check(Tick(p, 3000, u, d, o, floor).Stone == 0, "later pickup cannot summon a second entry clone");
                        }
                    }
        var reserve = new EurekaDemiclonePolicy(true);
        Tick(reserve, 0, 0, 1, 1, 94);
        Check(Tick(reserve, 1000, 0, 1, 1, 94).Stone == 0, "save the pair through 94");
        Tick(reserve, 1200, 0, 1, 1, 95);
        Check(Tick(reserve, 2200, 0, 1, 1, 95).Stone == 2, "use spare Doga at 95 and keep Onion");
        reserve.Attempted(2200);
        Check(Tick(reserve, 3300, 0, 1, 0, 95).Stone == 0, "another slot changed, retry cannot spend the reserve");
        Tick(reserve, 3500, 0, 0, 1, 98);
        Check(Tick(reserve, 4500, 0, 0, 1, 98).Stone == 0, "keep final Onion for 99");
        Tick(reserve, 5000, 0, 0, 1, 99);
        Check(Tick(reserve, 6000, 0, 0, 1, 99).Stone == 3, "release reserve on boss");
        var partial = new EurekaDemiclonePolicy(true);
        Check(Tick(partial, 0, 0, 0, 0).Wait, "first zero frame is not final inventory");
        Check(Tick(partial, 600, 0, 3, 0).Stone == 0, "wait for stable entry inventory");
        Check(Tick(partial, 1100, 0, 3, 0).Stone == 2, "late populated native inventory is recognized");
        var late = new EurekaDemiclonePolicy(true);
        Tick(late, 0, 1, 1, 0); Tick(late, 1000, 1, 1, 0);
        Check(Tick(late, 2000, 1, 2, 0).Stone == 0, "exploration overcap never triggers entry rule");
        var attach = new EurekaDemiclonePolicy(false);
        Check(!Tick(attach, 0, 0, 3, 0, 7).Wait && Tick(attach, 1000, 0, 3, 0, 7).Stone == 0,
            "mid-floor resume skips the current floor even when inventory is full");
        Tick(attach, 2000, 0, 3, 0, 8);
        Check(Tick(attach, 3000, 0, 3, 0, 8).Stone == 2, "resumed run uses entry rule from next floor");
        var expired = new EurekaDemiclonePolicy(true);
        Tick(expired, 0, 0, 3, 0);
        Check(Tick(expired, 15001, 0, 3, 0).Stone == 0 && !Tick(expired, 15002, 0, 3, 0).Wait,
            "blocked entry cannot turn into a late exploration use");
        var prohibited = new EurekaDemiclonePolicy(true);
        Check(!Tick(prohibited, 0, 0, 3, 0, allowed: false).Wait &&
            Tick(prohibited, 1000, 0, 3, 0).Stone == 0, "floor prohibition is respected");
        var unstable = new EurekaDemiclonePolicy(true);
        Check(!Tick(unstable, 0, 0, 3, 0, ready: false).Wait, "invalid observation cannot acquire entry ownership");
        foreach (uint dungeon in new uint[] { 0, 1, 2, 4 })
            Check(!unstable.Update(dungeon, 1099, 1, 0, true, true, 0, 3, 0).Wait, "clone rule isolated to U");
        var manualAttach = new EurekaDemiclonePolicy(false);
        Tick(manualAttach, 0, 0, 0, 0, 31); // Same seed used when the current floor has no map.
        Tick(manualAttach, 2000, 0, 0, 3, 40);
        Check(Tick(manualAttach, 3000, 0, 0, 3, 40).Stone == 3,
            "next boss after unmapped manual floors is a new entry, not the original attachment");

        foreach (var boss in new (uint Oid, string Module)[] { (0x3D1D, "Eureka40Encounter"),
            (0x3D9C, "Eureka50Encounter"), (0x3DA1, "Eureka60Encounter"),
            (0x3D1B, "Eureka70Encounter"), (0x3D18, "Eureka80Encounter"), (0x3D23, "Eureka90Encounter"),
            (0x3CFC, "Eureka99Encounter") })
        {
            var info = EurekaEncounterCatalog.Create(boss.Oid);
            Check(info?.GetType().Name == boss.Module,
                $"compiled built-in boss registry recognizes {boss.Module}");
        }
        var floorPolicy = new EurekaFloorPolicy();
        foreach (int floor in new[] { 31, 39, 40, 49, 50, 59, 60, 69, 70, 79, 80, 89, 90, 98, 99, 100 })
        {
            var facts = new EurekaFacts(true, true, true, false, true, 3,
                (uint)(1099 + (floor - 1) / 10), floor, floor, false, false, true, false, false);
            var phase = floorPolicy.Update(facts);
            bool boss = floor % 10 == 0 || floor == 99;
            Check(phase.Phase == (floor == 100 ? EurekaPhase.Reward : boss ? EurekaPhase.Boss : EurekaPhase.OpenPassage)
                && phase.Offset == (boss ? 0 : 14), "later normal/boss/reward height separation");
        }

        for (int floor = 1; floor <= 100; floor++)
        {
            int group = (floor - 1) / 10 * 10 + 1;
            uint territory = (uint)(1099 + (floor - 1) / 10);
            var f = new ContinueExplorationFacts(true, false, true, true, false, true, 1, 31,
                3, 3, floor, group, group + 9, true);
            Check(EurekaAssistancePolicy.TryAttach(f, territory, out var actual, out _) == (floor >= 31),
                "half automatic attach range independent of 1-30 loop");
            if (floor < 31) continue;
            Check(actual == group, "assisted scenario binds current ten-floor group");
            foreach (bool map in new[] { false, true })
            {
                var expected = floor == 100 ? EurekaAssistanceMode.Reward
                    : floor % 10 == 0 || floor == 99 ? EurekaAssistanceMode.Boss
                    : map ? EurekaAssistanceMode.Explore : EurekaAssistanceMode.Manual;
                Check(EurekaAssistancePolicy.Decide(3, territory, floor, true, map) == expected,
                    "boss does not need a random map; absent normal map yields manual control");
            }
            foreach (var bad in new[] { f with { Running = true }, f with { InDuty = false },
                f with { ObservationValid = false }, f with { PlayerAlive = false }, f with { Transitioning = true },
                f with { Character = 0 }, f with { Job = 0 }, f with { DungeonId = 4 }, f with { RangeStart = 1 } })
                Check(!EurekaAssistancePolicy.TryAttach(bad, territory, out _, out _), "assisted attach identity guard");
            Check(EurekaAssistancePolicy.Decide(3, territory, floor, false, true) == EurekaAssistanceMode.Inactive,
                "observation loss suspends all assisted actions");
            foreach (uint other in new uint[] { 0, 1, 2, 4 })
                Check(EurekaAssistancePolicy.Decide(other, territory, floor, true, true) == EurekaAssistanceMode.Inactive,
                    "other dungeon cannot acquire assisted exploration");
            Check(!EurekaStartPolicy.TryAttach(f, territory, out _, out _), "existing 1-30 loop rejects later floors");
        }
        var update = typeof(FloorPhaseController).GetMethod("Update")!;
        Check(EurekaStartupChecks.Calls(update).Any(m => m.Name == "RefreshEurekaBossAuthorization"),
            "boss authorization must refresh without ordinary-room scheduling");
        Check(EurekaStartupChecks.Calls(update).Any(m => m.Name == "TryUseEurekaEntryDemiclone"),
            "actual controller calls U entry adapter before normal/boss scheduling");
        var use = typeof(FloorExplorationController).GetMethod("TryUseEurekaEntryDemiclone", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Check(EurekaStartupChecks.Calls(use).Any(m => m.Name == "TryDispatchFloorStone"),
            "entry clone uses existing confirmed/retried item channel");
        Check(!EurekaStartupChecks.Calls(typeof(EurekaShellBridge).GetMethod("AllowControllers")!)
            .Any(m => m.DeclaringType?.Name is "GenericDeleteSaveFlow" or "DungeonEntryController"),
            "module execution callback cannot enter or delete saves; shared task owns those decisions");
        // The same task must recover from a missing ordinary map without a second
        // start button, at any floor, and still record evidence while yielding.
        for (int floor = 1; floor <= 100; floor++)
        {
            uint territory = (uint)(1099 + (floor - 1) / 10);
            foreach (bool map in new[] { false, true })
            {
                var expected = floor == 100 ? EurekaAssistanceMode.Reward
                    : floor % 10 == 0 || floor == 99 ? EurekaAssistanceMode.Boss
                    : map ? EurekaAssistanceMode.Explore : EurekaAssistanceMode.Manual;
                Check(EurekaAssistancePolicy.Decide(3, territory, floor, true, map) == expected,
                    "one native-floor capability policy for the entire shared task");
                Check(EurekaAssistancePolicy.Decide(3, territory + 1, floor, true, map) == EurekaAssistanceMode.Inactive,
                    "stale territory cannot authorize automatic or boss assistance");
            }
        }
        Check(EurekaAssistancePolicy.Decide(3, 1102, 31, true, false) == EurekaAssistanceMode.Manual &&
            EurekaAssistancePolicy.Decide(3, 1102, 32, true, true) == EurekaAssistanceMode.Explore &&
            EurekaAssistancePolicy.Decide(3, 1102, 40, true, false) == EurekaAssistanceMode.Boss,
            "manual exploration reattaches automatically on mapped floors and bosses");
        var bridgeCalls = EurekaStartupChecks.Calls(typeof(EurekaShellBridge).GetMethod("AllowControllers")!).ToArray();
        Check(bridgeCalls.Any(m => m.Name == "SampleFloor") && bridgeCalls.Any(m => m.Name == "Update" &&
            m.DeclaringType == typeof(EurekaCombatRecorder)), "passive samples and hit subscription run outside floor controllers");
        return checks;
    }
}
