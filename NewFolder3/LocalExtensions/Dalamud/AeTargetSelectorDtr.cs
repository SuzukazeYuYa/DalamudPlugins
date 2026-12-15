using DeepDungeon.Fsd.Runtime;

namespace DeepDungeon.Fsd.Dalamud;

internal static class AeTargetSelectorDtr
{

    internal static AeTargetSelectorState Read()
    {
        try
        {
            // Entries is read-only and includes user-hidden entries. Never call
            // Get/Remove or an OnClick handler belonging to another plugin.
            return AeTargetSelectorReadback.Read(Service.DtrBar.Entries.Select(e => (e.Title, e.Text?.TextValue)));
        }
        catch { return AeTargetSelectorState.Unknown; }
    }
}
