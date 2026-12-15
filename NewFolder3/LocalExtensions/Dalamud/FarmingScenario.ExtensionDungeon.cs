namespace DeepDungeon.Fsd.Dalamud.Runtime.Scenarios;

internal sealed partial class FarmingScenario
{
    private IExtensionDungeonAttempt? _extensionAttempt;
    internal bool ExtensionControllersHeld { get; private set; }

    internal void UpdateHeldExtensionControllers()
    {
        if (ExtensionControllersHeld && _context != null)
            _extensionAttempt?.UpdateHeldControllers(_context);
    }

    // The module can yield floor control, but cannot change this session's task/loop/retention decisions.
    internal bool AllowExtensionControllers()
    {
        bool allow = _context != null && (_extensionAttempt?.AllowControllers(_context) ?? true);
        ExtensionControllersHeld = _extensionAttempt != null && _context?.Duty.IsInDuty == true && !allow;
        return allow;
    }
}
