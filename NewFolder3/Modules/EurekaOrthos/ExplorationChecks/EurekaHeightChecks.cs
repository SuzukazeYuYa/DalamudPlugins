using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud;
using System.Reflection;

internal static class EurekaHeightChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
        // U36: 47886/57751, no regeneration, passage open, two deferred chests.
        foreach (float offset in new[] { -7f, 14f, 0f, 11f, float.NaN })
        {
            bool? access = EurekaHeightPolicy.SilverAccess(3, 1102, 36, offset);
            Check((access ?? (47886 >= 57751 * .85)) == (offset == -7), "U36 low HP silver chest only at -7");
            Check((access ?? true) == (offset != 14), "U36 high HP still cannot reach a chest at +14");
        }
        Check(EurekaHeightPolicy.SilverAccess(3,1102,40,-7) == null &&
              EurekaHeightPolicy.SilverAccess(3,1108,99,14) == null &&
              EurekaHeightPolicy.SilverAccess(3,1108,100,14) == null &&
              EurekaHeightPolicy.SilverAccess(2,1102,36,-7) == null &&
              EurekaHeightPolicy.SilverAccess(3,1103,36,14) == null, "silver override scoped to U ordinary floors");
        const BindingFlags silverFlags = BindingFlags.Static | BindingFlags.NonPublic;
        var gate = typeof(FsdChestInteraction).GetMethod("EurekaSilverAccess", silverFlags)!;
        Check(EurekaStartupChecks.Calls(typeof(FsdChestInteraction).GetMethod("get_SilverSafe", silverFlags)!).Contains(gate) &&
            EurekaStartupChecks.Calls(gate).Any(m => m.Name == "get_CurrentYOffset") &&
            EurekaStartupChecks.Calls(gate).Any(m => m.Name == "SilverAccess"), "shared silver gate checks effective height");
        var initial = new EurekaFacts(true, true, true, false, true, 3, 1102, 31, 0,
            false, false, false, false, false);
        var policy = new EurekaHeightPolicy();
        void Phase(in EurekaFacts f, EurekaPhase phase, float offset, bool automatic = true, EurekaDecision? scheduled = null)
        {
            var d = policy.Update(automatic, f, scheduled);
            Check(d.Phase == phase && d.Offset == offset && !d.AllowNewTargets,
                "height-only phase and original automatic switch");
        }
        Phase(initial, EurekaPhase.InitialRoom, -7);
        Phase(initial with { InitialRoomResolved = true }, EurekaPhase.OpenPassage, 14);
        // Exact regression: missing-map execution clears the AI authorization,
        // but must not make the height controller require that authorization.
        EurekaRuntime.Enabled = true;
        EurekaRuntime.Clear();
        Phase(initial, EurekaPhase.OpenPassage, 14);
        Check(EurekaRuntime.Frame == null, "height decision never authorizes AI navigation or targeting");
        Phase(initial with { PassageOpen = true, InCombat = true }, EurekaPhase.FinishCombat, 14);
        Phase(initial with { PassageOpen = true }, EurekaPhase.Explore, -7);
        Phase(initial with { PassageOpen = true, InCombat = true }, EurekaPhase.FinishCombat, 14);
        Phase(initial with { Floor = 32 }, EurekaPhase.InitialRoom, -7);
        Phase(initial, EurekaPhase.Inactive, 0, automatic: false);
        Phase(initial, EurekaPhase.InitialRoom, -7);
        Phase(initial, EurekaPhase.OpenPassage, 14, scheduled: new(EurekaPhase.OpenPassage, 14, true, true));
        Phase(initial, EurekaPhase.InitialRoom, -7, scheduled: new(EurekaPhase.Explore, 100, true, true));
        Phase(initial, EurekaPhase.InitialRoom, -7, scheduled: new(EurekaPhase.Explore, -7, false, false));
        foreach (var invalid in new[] { initial with { Enabled = false }, initial with { Running = false },
            initial with { Valid = false }, initial with { Alive = false }, initial with { Transitioning = true },
            initial with { Dungeon = 1 }, initial with { Territory = 1101 }, initial with { Floor = 101 } })
            Phase(invalid, EurekaPhase.Inactive, 0, scheduled: new(EurekaPhase.OpenPassage, 14, true, true));
        for (int floor = 1; floor <= 100; floor++)
        {
            var f = initial with { Floor = floor, Territory = (uint)(1099 + (floor - 1) / 10) };
            bool fixedFloor = floor % 10 == 0 || floor == 99;
            if (fixedFloor)
                Phase(f, floor == 100 ? EurekaPhase.Reward : EurekaPhase.Boss, 0,
                    scheduled: new(EurekaPhase.OpenPassage, 14, true, true));
            else
            {
                Phase(f, EurekaPhase.InitialRoom, -7);
                Phase(f with { InCombat = true }, EurekaPhase.OpenPassage, 14);
                Phase(f with { PassageOpen = true, InCombat = true }, EurekaPhase.FinishCombat, 14);
                Phase(f with { PassageOpen = true }, EurekaPhase.Explore, -7);
            }
            Phase(f, EurekaPhase.Inactive, 0, automatic: false);
            Check(EurekaRuntime.Frame == null, "automatic height cannot publish AI ownership at any U floor");
        }
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var resolver = typeof(FsdEngine).GetMethod("ResolveEurekaHeight", flags)!;
        var read = typeof(FsdEngine).GetMethod("ReadEurekaHeightFacts", flags)!;
        Check(EurekaStartupChecks.Calls(resolver).Any(m => m.DeclaringType == typeof(EurekaHeightPolicy) && m.Name == "Update"),
            "actual FSD height entry calls the tested height policy");
        Check(EurekaStartupChecks.Calls(read).All(m => m.DeclaringType?.Name is not "FloorMap" and not "EurekaMapAvailability"),
            "native room/passage height observations never require a navigation map");
        Check(!EurekaStartupChecks.Calls(resolver).Any(m => m.Name == "Publish" && m.DeclaringType == typeof(EurekaRuntime)),
            "height entry cannot publish floor movement authorization");
        EurekaRuntime.Enabled = false;
        return checks;
    }
}
