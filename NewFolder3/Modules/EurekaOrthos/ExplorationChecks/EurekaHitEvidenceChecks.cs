using MasterPlayer.MechanicRuntime;
using DeepDungeon.Fsd.Dalamud;

internal static class EurekaHitEvidenceChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool ok) { checks++; if (!ok) throw new Exception("Incoming damage attribution must exclude heals, reflected/source effects and other targets."); }
        MechanicEventActionEffect Event(ulong target, params ulong[] raw) =>
            new(99, 1, 123, target, 0, default, 1, 1, 0, [new(target, raw)]);
        ulong Raw(byte type, ushort damage, byte flags = 0, byte extra = 0) =>
            type | ((ulong)damage << 48) | ((ulong)flags << 40) | ((ulong)extra << 32);
        foreach (byte type in new byte[] { 3, 5, 6 })
            Check(EurekaCombatRecorder.DamageTo(Event(42, Raw(type, 123)), 42) == 123);
        foreach (byte type in new byte[] { 0, 1, 2, 4, 7, 14, 15, 31 })
            Check(EurekaCombatRecorder.DamageTo(Event(42, Raw(type, 123)), 42) == 0);
        Check(EurekaCombatRecorder.DamageTo(Event(43, Raw(3, 123)), 42) == 0);
        Check(EurekaCombatRecorder.DamageTo(Event(42, Raw(3, 123, 0x20)), 42) == 0);
        Check(EurekaCombatRecorder.DamageTo(Event(42, Raw(3, 123, 0x80)), 42) == 0);
        Check(EurekaCombatRecorder.DamageTo(Event(42, Raw(3, 123, 0x40, 2)), 42) == 131195);
        Check(EurekaCombatRecorder.DamageTo(Event(42, Raw(3, 123), Raw(4, 999), Raw(5, 77)), 42) == 200);
        // Fourth Earthquake, 2026-12-15 03:32:46 KDY replay. Extended damage field.
        Check(EurekaCombatRecorder.DamageTo(Event(42, 0xccf2400300450003UL), 42) == 249074);
        Check(EurekaDiagnostics.OwnConfig("pluginConfigs/NewFolder3/", "NewFolder3"));
        Check(EurekaDiagnostics.OwnConfig("pluginConfigs/NewFolder3UBLM", "NewFolder3UBLM"));
        Check(!EurekaDiagnostics.OwnConfig("pluginConfigs/NewFolder3", "NewFolder3UBLM"));
        Check(!EurekaDiagnostics.OwnConfig("pluginConfigs/Other", "Other"));
        return checks;
    }
}
