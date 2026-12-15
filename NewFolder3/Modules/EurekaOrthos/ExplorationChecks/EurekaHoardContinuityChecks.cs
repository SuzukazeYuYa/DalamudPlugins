using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud.Runtime;

internal static class EurekaHoardContinuityChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        var live = new EurekaHoardIdentity(123, 456, 789, 100, 3, 1099, 9, 200);
        var saved = new EurekaHoardCheckpoint(live, 5, true);
        Check(EurekaHoardContinuityPolicy.CanRestore(saved, live, 5), "same uninterrupted floor keeps actual acquisition");
        Check(!EurekaHoardContinuityPolicy.CanRestore(null, live, 5), "missing checkpoint cannot invent success");
        Check(!EurekaHoardContinuityPolicy.CanRestore(saved with { Acquired = false }, live, 5), "unproved hoard never restored");
        foreach (int count in new[] { -1, 0, 4, 6 })
            Check(!EurekaHoardContinuityPolicy.CanRestore(saved, live, count), "native count must match exactly");
        foreach (var other in new[] { live with { Process = 124 }, live with { ProcessStart = 457 },
            live with { Character = 790 }, live with { PlayerEntity = 101 }, live with { Dungeon = 1 },
            live with { Territory = 1100 }, live with { Floor = 8 }, live with { PassageEntity = 201 } })
            Check(!EurekaHoardContinuityPolicy.CanRestore(saved, other, 5), "never carry success to another floor/character/process");
        foreach (var invalid in new[] { live with { Process = 0 }, live with { ProcessStart = 0 },
            live with { Character = 0 }, live with { PlayerEntity = 0 }, live with { PlayerEntity = 0xE0000000 },
            live with { PassageEntity = 0 }, live with { PassageEntity = 0xE0000000 }, live with { Floor = 31 } })
            Check(!EurekaHoardContinuityPolicy.CanRestore(new(invalid, 5, true), invalid, 5), "invalid identity rejected even if equal");
        var floor = new FloorKnowledge(1, 3, 9, 10, 5);
        floor.ObserveHoardCount(5);
        long revision = floor.Revision;
        floor.RestoreEurekaHoardAcquired();
        Check(floor.HoardAcquired && floor.Revision == revision + 1, "restored truth invalidates the stale route");
        Check(floor.LatestHoardCount == 5 && floor.HoardBaseline == 5, "restoration never changes native inventory counts");
        floor.RestoreEurekaHoardAcquired();
        Check(floor.Revision == revision + 1, "restoration is idempotent");
        Check(!floor.ObserveHoardCount(5) && floor.HoardAcquired, "regular native ingest preserves the restored truth");
        var roundtrip = System.Text.Json.JsonSerializer.Deserialize<EurekaHoardCheckpoint>(System.Text.Json.JsonSerializer.Serialize(saved));
        Check(roundtrip == saved && EurekaHoardContinuityPolicy.CanRestore(roundtrip, live, 5), "disk roundtrip keeps full identity");
        return checks;
    }
}
