using Dalamud.Bindings.ImGui;
using DeepDungeon.Fsd.Core;

namespace DeepDungeon.Fsd.Dalamud;

public sealed partial class FsdApplication
{
    public Action<uint>? ExtensionDungeonPanel { set => _module.ExtensionDungeonPanel = value; }
}

internal partial class FsdEngine
{
    internal Action<uint>? ExtensionDungeonPanel { private get; set; }
    private void DrawExtensionDungeonPanel()
    {
        if (ExtensionDungeonCatalog.TryGet(_configuration.Farming.DungeonId, out _))
            ExtensionDungeonPanel?.Invoke(_configuration.Farming.DungeonId);
    }

}
