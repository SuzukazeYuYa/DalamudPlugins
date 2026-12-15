using System.Numerics;
using System.Runtime.InteropServices;
using DeepDungeon.Fsd.Dalamud.Utilities;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace DeepDungeon.Fsd.Dalamud;

/// <summary>Existing game collision scene and ordinary walking only. No external
/// navigation service, native hooks, position writes or packet-height inference.</summary>
internal sealed unsafe class EurekaLocalCollisionProbe : IEurekaTerrainProbe
{
    [DllImport("kernel32.dll")] private static extern void AcquireSRWLockShared(nint* address);
    [DllImport("kernel32.dll")] private static extern void ReleaseSRWLockShared(nint* address);
    private static bool Available()
    {
        var f = Framework.Instance(); var m = f == null ? null : f->BGCollisionModule;
        return m != null && !m->ShuttingDown && m->SceneManager != null && m->SceneManager->NumScenes > 0;
    }

    public bool TryStand(Vector3 seed, out Vector3 ground)
    {
        ground = default;
        if (!Available() || !DirectMovementCollision.Floor(seed, out ground, .65f, .9f) || MathF.Abs(ground.Y - seed.Y) > .4f)
            return false;
        // Include the square cell, the player's body and tracking margin.
        const float footprint = .85f;
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
        {
            if (!DirectMovementCollision.Floor(ground + new Vector3(x * footprint, 0, z * footprint), out var support, .3f, .5f)
                || MathF.Abs(support.Y - ground.Y) > .2f) return false;
        }
        // Conservative capsule enclosing a cell and standing player. If this
        // cannot be established, the cell is unavailable to automatic dodging.
        return SweepClear(ground + Vector3.UnitY, ground + Vector3.UnitY * 1.1f, .95f);
    }

    public bool CanTraverse(Vector3 from, Vector3 to) => Available()
        && Vector3.DistanceSquared(from, to) <= 250
        && DirectMovementCollision.WalkConnector(from, to, .4f)
        && SweepClear(from + Vector3.UnitY * .55f, to + Vector3.UnitY * .55f, .45f)
        && SweepClear(from + Vector3.UnitY * 1.35f, to + Vector3.UnitY * 1.35f, .45f);

    private static bool SweepClear(Vector3 from, Vector3 to, float radius)
    {
        var f = Framework.Instance(); var m = f == null ? null : f->BGCollisionModule;
        if (m == null || m->ShuttingDown || m->SceneManager == null) return false;
        var delta = to - from; float length = delta.Length();
        if (!float.IsFinite(length)) return false;
        var direction = length > .0001f ? delta / length : Vector3.UnitY;
        var sphere = new Vector4(from, radius);
        var filter = new RaycastMaterialFilter { Mask = 0x2000, Value = 0x2000 };
        var args = new RaycastParams
        {
            Algorithm = (int)(OmenTools.Interop.Game.Helpers.RaycastHelper.RaycastMode.SweepSphere |
                OmenTools.Interop.Game.Helpers.RaycastHelper.RaycastMode.MaterialFilter),
            Origin = &sphere, Direction = &direction, MaxDistance = &length, MaterialFilter = &filter
        };
        AcquireSRWLockShared(&m->UpdateTaskLock);
        try
        {
            var scenes = m->SceneManager;
            if (m->ShuttingDown || scenes == null || scenes->NumScenes == 0 || scenes->FirstScene == null) return false;
            var hit = new RaycastHit();
            foreach (var scene in scenes->Scenes) if (scene->Raycast(&hit, 1, &args)) return false;
            return true;
        }
        finally { ReleaseSRWLockShared(&m->UpdateTaskLock); }
    }
}
