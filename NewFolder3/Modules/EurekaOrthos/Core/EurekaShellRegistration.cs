using System.Runtime.CompilerServices;

namespace DeepDungeon.Fsd.Core.EurekaOrthos;

internal static class EurekaShellRegistration
{
    [ModuleInitializer]
    internal static void Register() => ExtensionDungeonCatalog.Register(new(3, "正统优雷卡", "U宫", 100, new[] { 1, 21 }));
}
