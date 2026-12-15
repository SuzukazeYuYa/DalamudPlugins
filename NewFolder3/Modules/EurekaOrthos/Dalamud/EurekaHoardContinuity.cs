using System.Diagnostics;
using System.Text.Json;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud.Runtime;
using DeepDungeon.Fsd.Dalamud.Runtime.Floor;

namespace DeepDungeon.Fsd.Dalamud;

/// <summary>Preserves a proved acquisition across a plugin reload in the same live floor.</summary>
internal sealed class EurekaHoardContinuity
{
    private static readonly long ProcessStart = Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks;
    private EurekaHoardCheckpoint? saved;
    private EurekaHoardIdentity? inspected;
    private string? path;
    private bool loaded;
    private bool unavailable;

    internal void Update(FloorKnowledge floor, FloorObjectEvidenceSnapshot evidence, uint territory)
    {
        if (unavailable || !evidence.Available || floor.SpawnRoom < 0 || floor.LatestHoardCount < 0 ||
            Service.LocalPlayer is not { IsDead: false } player || Service.PlayerState.ContentId == 0) return;
        // Missing/multiple passage identities cannot safely identify a live floor. Never guess from layout alone.
        var passages = evidence.PassageActors.Where(x => x.EntityId != 0 && x.EntityId != 0xE0000000)
            .Select(x => x.EntityId).Distinct().Take(2).ToArray();
        if (passages.Length != 1) return;
        var identity = new EurekaHoardIdentity(Environment.ProcessId, ProcessStart, Service.PlayerState.ContentId,
            player.EntityId, floor.DungeonId, territory, floor.Floor, passages[0]);
        if (!EurekaHoardContinuityPolicy.Valid(identity)) return;
        try
        {
            if (!loaded)
            {
                loaded = true;
                string config = EurekaDiagnostics.ConfigDirectory();
                path = Path.Combine(config, "eureka-hoard-checkpoint.json");
                if (File.Exists(path)) saved = JsonSerializer.Deserialize<EurekaHoardCheckpoint>(File.ReadAllText(path));
            }
            if (inspected != identity)
            {
                inspected = identity;
                if (!floor.HoardAcquired && EurekaHoardContinuityPolicy.CanRestore(saved, identity, floor.LatestHoardCount))
                {
                    floor.RestoreEurekaHoardAcquired();
                    EurekaDiagnostics.Record("eureka-hoard-restored", new { floor = floor.Floor,
                        count = floor.LatestHoardCount, passage = passages[0], reason = "same-live-floor-acquisition-checkpoint" });
                }
            }
            var next = new EurekaHoardCheckpoint(identity, floor.LatestHoardCount, floor.HoardAcquired);
            if (next == saved) return;
            File.WriteAllText(path! + ".tmp", JsonSerializer.Serialize(next));
            File.Move(path! + ".tmp", path!, overwrite: true);
            saved = next;
        }
        catch (Exception error)
        {
            unavailable = true;
            Service.Log.Warning($"[EurekaLoop] 宝藏衔接记录暂不可用，保留原探索流程：{error.Message}");
        }
    }
}
