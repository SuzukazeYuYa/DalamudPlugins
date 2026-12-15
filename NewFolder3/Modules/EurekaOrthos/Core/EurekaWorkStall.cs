using System.Numerics;

namespace DeepDungeon.Fsd.Core.EurekaOrthos;

// One instance per optional objective. Ignore height changes and time spent under another owner.
public sealed class EurekaWorkStall
{
    private Vector2? anchor;
    private float stalled;
    public bool Update(Vector3 position, bool eligible, float heldSeconds, float limit)
    {
        var point = new Vector2(position.X, position.Z);
        if (!eligible || !float.IsFinite(heldSeconds) || heldSeconds <= 0 ||
            !float.IsFinite(point.X) || !float.IsFinite(point.Y))
        {
            anchor = null;
            stalled = 0;
            return false;
        }
        if (anchor is not { } start || Vector2.DistanceSquared(point, start) >= .25f)
        {
            anchor = point;
            stalled = 0;
        }
        stalled += Math.Min(heldSeconds, .25f);
        return stalled >= limit;
    }
}
