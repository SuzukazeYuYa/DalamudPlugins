using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.Runtime;
using DeepDungeon.Fsd.Dalamud.GameState;

namespace DeepDungeon.Fsd.Dalamud;

/// <summary>Execution-only module seam. Retention, pauses, slots, cleanup and loops stay with the shell.</summary>
internal interface IExtensionDungeonAttempt : IDisposable
{
    void DutyEntered(RunContext context, bool attached);
    bool Validate(RunContext context, out string error);
    bool AllowControllers(RunContext context);
    // Runs after ordinary navigation has released its input owner. A module can
    // retain bounded mechanic assistance while yielding automatic exploration.
    void UpdateHeldControllers(RunContext context) { }
}

internal static class ExtensionDungeonExecution
{
    private sealed record Registration(Func<string?> ValidateStart, Func<FarmingPlan, IExtensionDungeonAttempt> Factory);
    private static readonly Dictionary<uint, Registration> Registrations = new();

    internal static void Register(uint dungeon, Func<string?> validateStart, Func<FarmingPlan, IExtensionDungeonAttempt> factory)
    {
        if (!ExtensionDungeonCatalog.TryGet(dungeon, out _) || !DungeonCatalog.TryGetByDungeonId(dungeon, out _))
            throw new ArgumentException("Missing dungeon definition/native entry binding.");
        lock (Registrations) Registrations.Add(dungeon, new(validateStart, factory));
    }

    internal static bool ValidateStart(uint dungeon, out string error)
    {
        error = string.Empty;
        if (dungeon is 1 or 2 or 4) return true;
        Registration? registration;
        lock (Registrations) Registrations.TryGetValue(dungeon, out registration);
        error = registration == null ? "此地宮的執行模組尚未接入。" : registration.ValidateStart() ?? string.Empty;
        return error.Length == 0;
    }

    internal static IExtensionDungeonAttempt? Create(FarmingPlan plan)
    {
        if (plan.DungeonId is 1 or 2 or 4) return null;
        if (!ExtensionDungeonCatalog.SupportsPlan(plan)) throw new InvalidOperationException("此地宮不支援目前的任務設定。");
        if (!ValidateStart(plan.DungeonId, out var error)) throw new InvalidOperationException(error);
        lock (Registrations) return Registrations[plan.DungeonId].Factory(plan);
    }

    internal static FarmingPlan BindIdentity(FarmingPlan plan) => !ExtensionDungeonCatalog.TryGet(plan.DungeonId, out _) ? plan
        : plan with { ExternalSaveCharacter = Service.PlayerState.ContentId, ExternalSaveJob = Service.LocalPlayer?.ClassJob.RowId ?? 0 };
}
