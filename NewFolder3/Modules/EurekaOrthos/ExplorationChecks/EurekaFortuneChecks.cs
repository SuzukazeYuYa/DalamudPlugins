using System.Reflection;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud.Runtime.Floor;

internal static class EurekaFortuneChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
        foreach (int level in Enumerable.Range(81, 18).Where(n => n != 90))
        foreach (int count in Enumerable.Range(0, 4))
        foreach (bool active in new[] { false, true })
        {
            var strength = new ProgressionItemStock(count,
                EurekaStrengthPolicy.Allows(3, level, count) && count > 0, active);
            var snapshot = new ProgressionItemSnapshot(ProgressionItemPolicy.Stage(level, 100),
                ProgressionFloorPressure.None, 1, false, false, false, false, default, default, default,
                default, strength, default);
            Check((ProgressionItemPolicy.Decide(snapshot).Item == ProgressionItem.Strength) ==
                (count >= 2 && !active), $"U{level} active Strength spending preserves one for the boss");
        }
        foreach (int level in new[] { 80, 90, 99 })
            Check(EurekaStrengthPolicy.Allows(3, level, 1) && EurekaStrengthPolicy.Allows(3, level, 2),
                "boss can still spend the reserve");
        Check(EurekaStrengthPolicy.Allows(4, 95, 1) && EurekaStrengthPolicy.Allows(3, 79, 1),
            "other dungeons and earlier floors are unchanged");
        foreach (int level in new[] { 11, 61, 81, 91, 98 })
        foreach (int stock in new[] { 1, 2, 3 })
        {
            var facts = new ProgressionItemSnapshot(ProgressionItemPolicy.Stage(level, 100),
                ProgressionFloorPressure.None, 5, false, false, true, false, default,default,default,
                default,new(stock,true,false),default);
            Check((EurekaStrengthPolicy.Choose(level,facts).Item == ProgressionItem.Strength) ==
                (stock == 3 || level >= 81 && stock == 2), "strength while clearing");
            Check(EurekaStrengthPolicy.Choose(level,facts with {PassageOpen=true}).Item == ProgressionItem.None &&
                !EurekaStrengthPolicy.AllowDispatch(level,stock,true,false) &&
                EurekaStrengthPolicy.AllowDispatch(level,stock,true,true) == (stock==3), "loot preserves strength");
        }
        var fullAt67 = new ProgressionItemSnapshot(ProgressionItemStage.Earlier,ProgressionFloorPressure.Single,
            3,false,false,true,false,default,new(3,true),default,new(3,true),new(3,true),default);
        Check(EurekaStrengthPolicy.Choose(67,fullAt67).Item==ProgressionItem.Serenity &&
            EurekaStrengthPolicy.Choose(67,fullAt67 with { CurrentFloorItemUsed=true }).Item==ProgressionItem.Flight &&
            EurekaStrengthPolicy.Choose(67,fullAt67 with { Serenity=default,Flight=default }).Item==ProgressionItem.Strength,
            "U67 full stocks no longer saved indefinitely");
        var at91 = fullAt67 with { Stage=ProgressionItemStage.Final, RemainingMobFloors=8,
            Serenity=default,Strength=default,Flight=new(2,true) };
        Check(EurekaStrengthPolicy.Choose(91,at91).Item==ProgressionItem.None &&
            EurekaStrengthPolicy.Choose(95,at91 with {RemainingMobFloors=4}).Item==ProgressionItem.Flight &&
            EurekaStrengthPolicy.Choose(98,at91 with {NextFloorIsMob=false}).Item==ProgressionItem.None,
            "reserve flight until later eligible floors");
        const uint fortune = FloorInitPlanner.FortunePomanderSlotIndex;
        var entry = new EurekaFortuneFacts(3, 1099, 1, true, true, true, false, false);
        Check(EurekaFortunePolicy.AllowsUse(fortune, entry), "retained Fortune is useful at floor entry");
        foreach (int floor in Enumerable.Range(1, 100))
        {
            var facts = entry with { Floor = floor, Territory = (uint)(1099 + (floor - 1) / 10) };
            Check(EurekaFortunePolicy.AllowsUse(fortune, facts) == (floor % 10 != 0 && floor != 99),
                "only normal U floors spend Fortune at entry");
            foreach (var late in new[] { facts with { InitialRoom = false }, facts with { PassageOpen = true },
                facts with { InCombat = true }, facts with { Ready = false }, facts with { Enabled = false },
                facts with { Territory = facts.Territory + 1 } })
            {
                bool allowed = EurekaFortunePolicy.AllowsUse(fortune, late);
                Check(!allowed, "clearing, post-door sweep, transition and stale scopes withhold Fortune");
                var snapshot = new GeneralAutoPomanderSnapshot
                    { CanAttemptPomanderUse = true, FortuneUsable = allowed, NextFloorIsMob = true };
                Check(!GeneralAutoPomanderPlanner.Decide(snapshot).ShouldUse,
                    "general automatic spending cannot use Fortune after the entry window");
                Check(!GeneralAutoPomanderPlanner.ShouldUseSlot(snapshot with { AllowStatusOverlap = true }, fortune),
                    "gold chest overflow cannot bypass Fortune entry timing");
            }
        }
        foreach (uint dungeon in new uint[] { 0, 1, 2, 4 })
            Check(EurekaFortunePolicy.AllowsUse(fortune, entry with
                { Dungeon = dungeon, Enabled = false, Ready = false, InitialRoom = false, PassageOpen = true }),
                "other dungeon Fortune policies remain unchanged");
        for (uint slot = 0; slot < 16; slot++)
            if (slot != fortune)
                Check(EurekaFortunePolicy.AllowsUse(slot, entry with
                    { Ready = false, InitialRoom = false, PassageOpen = true }),
                    "this restriction does not affect other pomanders");
        var buffs = new GeneralAutoPomanderSnapshot { CanAttemptPomanderUse = true,
            StrengthUsable = true, FortuneUsable = false };
        Check(GeneralAutoPomanderPlanner.Decide(buffs).SlotIndex == FloorInitPlanner.StrengthPomanderSlotIndex,
            "withholding Fortune never suppresses independent combat buffs");

        var window = new EurekaFortuneEntryWindow();
        Check(window.ShouldWait(1000, true, true, true, false), "allow an animation lock to clear before combat");
        Check(window.ShouldWait(2000, true, true, true, false), "normal cooldown preserves a short entry wait");
        Check(!window.ShouldWait(2100, true, true, true, true), "confirmation releases entry immediately");
        Check(!window.ShouldWait(3000, true, true, true, false), "later inventory pickup never reopens completed entry wait");
        window = new();
        Check(!window.ShouldWait(0, true, true, false, false), "no retained Fortune does not delay exploration");
        Check(window.ShouldWait(100, true, true, true, false), "populated entry inventory can still be prepared");
        Check(!window.ShouldWait(5100, true, true, true, false), "failed request cannot stall setup forever");
        Check(!window.ShouldWait(5200, true, true, true, false), "expired entry wait never restarts");
        foreach (var block in new[] { (Setup: false, Allowed: true), (Setup: true, Allowed: false) })
        {
            window = new();
            Check(!window.ShouldWait(0, block.Setup, block.Allowed, true, false),
                "late phases and revoked permissions release the entry flow");
            Check(!window.ShouldWait(1000, true, true, true, false), "revoked entry wait stays closed");
        }
        window = new(); window.ShouldWait(1000, true, true, true, false);
        Check(!window.ShouldWait(999, true, true, true, false), "clock reversal cannot extend item ownership");

        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        Check(EurekaStartupChecks.Calls(typeof(FloorItemExecutor).GetMethod("RestrictOptionalPomanderUse", flags)!)
            .Any(m => m.DeclaringType == typeof(EurekaStrengthPolicy) && m.Name == "Allows"),
            "automatic and chest overflow requests share the U strength reserve");
        var available = typeof(FloorItemExecutor).GetMethod("IsPomanderAvailableForFloorUse")!;
        Check(EurekaStartupChecks.Calls(available).Any(m => m.Name == "RestrictOptionalPomanderUse"),
            "real item availability includes the optional U timing restriction");
        Check(EurekaStartupChecks.Calls(typeof(FloorItemExecutor).GetMethod("RestrictOptionalPomanderUse", flags)!)
            .Any(m => m.Name == "WasPomanderUseConfirmed"),
            "confirmed use prevents duplicate Fortune spending while native active flags catch up");
        Check(EurekaStartupChecks.Calls(typeof(FloorItemExecutor).GetMethod("TryUsePomander")!)
            .Any(m => m.Name == "IsPomanderAvailableForFloorUse"),
            "actual automatic and overflow dispatch recheck the same timing permission");
        var calls = EurekaStartupChecks.Calls(typeof(FloorPhaseController).GetMethod("Update")!).Select(m => m.Name).ToArray();
        Check(Array.IndexOf(calls, "TryUseEurekaEntryFortune") >= 0 &&
            Array.IndexOf(calls, "TryUseEurekaEntryFortune") < Array.IndexOf(calls, "PrepareNormalDecision"),
            "retained Fortune is prepared before ordinary floor decisions start combat");
        Check(EurekaStartupChecks.Calls(typeof(FloorExplorationController)
            .GetMethod("TryUseEurekaEntryFortune", flags)!).Any(m => m.Name == "TryUsePomander"),
            "entry Fortune uses the existing confirmed and throttled item channel");
        return checks;
    }
}
