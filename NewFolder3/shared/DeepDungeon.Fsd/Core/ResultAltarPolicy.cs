namespace DeepDungeon.Fsd.Core;

public enum ResultAltarEvidence { FreshDutyCompletion, NewExit, OrthosTomestone }
public readonly record struct ResultAltarProfile(uint BaseId, ResultAltarEvidence Evidence);

/// <summary>Use dungeon-specific receipt evidence before releasing the result room.</summary>
public static class ResultAltarPolicy
{
    public const uint OrthosTerminalBaseId = 2013285;
    public const uint OrthosTomestoneItemId = 38942;
    public const uint HohAltarBaseId = 2009505;
    public const uint ExitBaseId = 2005809;

    public static bool TryGet(uint dungeonId, int floor, out ResultAltarProfile profile)
    {
        profile = (dungeonId, floor) switch
        {
            (2, 100) => new(HohAltarBaseId, ResultAltarEvidence.NewExit),
            (3, 100) => new(OrthosTerminalBaseId, ResultAltarEvidence.OrthosTomestone),
            (4, 100) => new(Pt100AltarPolicy.AltarBaseId, ResultAltarEvidence.FreshDutyCompletion),
            _ => default
        };
        return profile.BaseId != 0;
    }

    // Orthos discovers the item at the terminal but only delivers it on departure.
    public static bool CanLeaveOrthos(uint dungeon, int floor, ulong terminal, bool terminalGone,
        long before, long after, ulong priorExit, ulong exit, int? bagBefore, bool failed) =>
        dungeon == 3 && floor == 100 && terminal != 0 && terminalGone && after > before &&
        exit != 0 && exit != priorExit && bagBefore is >= 0 && !failed;

    public static bool CanConfirmTomestone(uint dungeonId, int floor, uint terminal, ulong dispatched,
        int? before, int? current, bool failed) =>
        dungeonId == 3 && floor == 100 && terminal == OrthosTerminalBaseId && dispatched != 0 &&
        before is >= 0 && current > before && !failed;

    public static bool CanConfirm(in ResultAltarProfile profile, ulong interactedId, ulong observedId,
        bool targetable, long completionBefore, long completionNow, ulong exitBefore, ulong targetableExitNow, bool failed)
    {
        if (interactedId == 0 || interactedId != observedId || targetable || failed) return false;
        return profile.Evidence switch
        {
            ResultAltarEvidence.FreshDutyCompletion => completionNow > completionBefore,
            ResultAltarEvidence.NewExit => targetableExitNow != 0 && targetableExitNow != exitBefore,
            _ => false
        };
    }
}
