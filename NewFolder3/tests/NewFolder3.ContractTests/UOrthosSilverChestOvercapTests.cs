using DeepDungeon.Fsd.Core;

namespace NewFolder3;

internal static class UOrthosSilverChestOvercapTests
{
    internal static int Run()
    {
        var policy = new UOrthosSilverChestOvercapPolicy();
        long arrival = 10_000;
        Require(policy.Evaluate(41, arrival, 3, false, false, atChest: true) == UOrthosSilverChestRelief.Waiting,
            "U Orthos overcap waits when no magicite can be safely used");
        Require(policy.Evaluate(41, arrival + 7_999, 3, false, false, atChest: true) == UOrthosSilverChestRelief.Waiting,
            "U Orthos silver chest gets one bounded recovery window");
        Require(policy.Evaluate(41, arrival + UOrthosSilverChestOvercapPolicy.ReliefWindowMilliseconds, 3, false, false, atChest: true) == UOrthosSilverChestRelief.Skip,
            "U Orthos overcap abandons the chest at timeout instead of looping");
        policy.Abandon(41);
        Require(policy.IsAbandoned(41), "abandoned chest stays skipped for this floor");
        Require(policy.Evaluate(42, arrival, 3, false, true, atChest: false) == UOrthosSilverChestRelief.Waiting,
            "do not consume magicite before reaching the chest");
        Require(policy.Evaluate(42, arrival + 1, 3, true, true, atChest: true) == UOrthosSilverChestRelief.Waiting,
            "wait for an in-flight magicite use confirmation");
        Require(policy.Evaluate(42, arrival + 2, 3, false, true, atChest: true) == UOrthosSilverChestRelief.Use,
            "use one allowed magicite only at the chest");
        Require(policy.Evaluate(42, arrival + 3, 2, false, false, atChest: true) == UOrthosSilverChestRelief.Ready,
            "retry the same chest after inventory space is confirmed");
        Require(policy.Evaluate(42, arrival + 4, 3, false, false, atChest: true) == UOrthosSilverChestRelief.Waiting,
            "re-overflow starts a new per-chest relief window");
        return 1;
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
