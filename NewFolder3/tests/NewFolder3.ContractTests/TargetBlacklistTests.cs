using System.Text.Json;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Runtime;

namespace NewFolder3;

/// <summary>怪物黑名單：名稱比對、去重與序列化指紋。</summary>
internal static class TargetBlacklistTests
{
    public static int Run()
    {
        int passed = 0;
        passed += Check("blacklist-matches-trimmed-and-case-insensitive", () =>
        {
            var list = new List<string> { "  Deep Palace Knight ", "深宮亡靈" };
            Assert(TargetBlacklistPolicy.IsBlacklisted("deep palace knight", list));
            Assert(TargetBlacklistPolicy.IsBlacklisted("DEEP PALACE KNIGHT", list));
            Assert(TargetBlacklistPolicy.IsBlacklisted("深宮\u3000亡靈", list));
            Assert(!TargetBlacklistPolicy.IsBlacklisted("Deep Palace Priest", list));
            Assert(!TargetBlacklistPolicy.IsBlacklisted("Deep Palace Knight", null));
            Assert(!TargetBlacklistPolicy.IsBlacklisted("", list));
        });

        passed += Check("blacklist-normalizes-and-deduplicates", () =>
        {
            var list = new List<string> { "深宮亡靈" };
            Assert(TargetBlacklistPolicy.NormalizeEntry(" 深宮亡靈 ") == "深宮亡靈");
            Assert(TargetBlacklistPolicy.NormalizeEntry(null) == string.Empty);
            Assert(TargetBlacklistPolicy.IsDuplicate(" 深宮亡靈", list));
            Assert(TargetBlacklistPolicy.IsDuplicate("", list));
            Assert(!TargetBlacklistPolicy.IsDuplicate("深宮骸骨", list));
            Assert(!TargetBlacklistPolicy.IsDuplicate("深宮骸骨", null));
        });

        passed += Check("blacklist-settings-keep-default-fingerprint", () =>
        {
            var settings = new FsdSettings();
            string json = JsonSerializer.Serialize(settings);
            Assert(!json.Contains("CombatTargetBlacklistEnabled"));
            Assert(!json.Contains("CombatTargetBlacklist"));

            settings.CombatTargetBlacklistEnabled = true;
            settings.CombatTargetBlacklist = new List<string> { "深宮亡靈" };
            var restored = JsonSerializer.Deserialize<FsdSettings>(JsonSerializer.Serialize(settings))!;
            Assert(restored.CombatTargetBlacklistEnabled);
            Assert(restored.CombatTargetBlacklist is { Count: 1 } && restored.CombatTargetBlacklist[0] == "深宮亡靈");
        });

        return passed;
    }

    private static int Check(string name, Action body)
    {
        body();
        Console.WriteLine($"  ok  {name}");
        return 1;
    }

    private static void Assert(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Target blacklist contract failed");
    }
}
