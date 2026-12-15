using System.Diagnostics;
using System.Numerics;
using MasterPlayer.MechanicRuntime;

namespace DeepDungeon.Fsd.Dalamud;

internal interface IEurekaTerrainProbe
{
    bool TryStand(Vector3 seed, out Vector3 ground);
    bool CanTraverse(Vector3 from, Vector3 to);
}

/// <summary>A bounded, immutable collision observation, never an exploration map.
/// Unknown cells/edges are blocked. Native probes run only in the framework-thread
/// builder; the existing planner receives detached arrays.</summary>
internal sealed class EurekaObservedTerrain : INavigationGrid
{
    // 13.5 m per axis lets a player near Gamma's centre leave a 10 m
    // circle along a corridor, including stop margin and snapshot drift.
    internal const int Size = 37;
    internal const float Step = .75f;
    internal static readonly TimeSpan ObservationLifetime = TimeSpan.FromSeconds(12);
    private readonly Vector3 origin;
    private readonly Vector3[] ground;
    private readonly bool[] free;
    private readonly byte[] edges;
    internal DateTime ObservedAt { get; }
    internal Vector3 Center => GridToWorld(Size / 2, Size / 2);
    public int Width => Size;
    public int Height => Size;

    private EurekaObservedTerrain(Vector3 origin, Vector3[] ground, bool[] free, byte[] edges, DateTime observedAt)
    { this.origin = origin; this.ground = ground; this.free = free; this.edges = edges; ObservedAt = observedAt; }

    public (int x, int y) WorldToGrid(Vector3 p) =>
        ((int)MathF.Floor((p.X - origin.X) / Step + .5f), (int)MathF.Floor((p.Z - origin.Z) / Step + .5f));
    public Vector3 GridToWorld(int x, int y) => (uint)x < Size && (uint)y < Size && free[y * Size + x]
        ? ground[y * Size + x] : origin + new Vector3(x * Step, 0, y * Step);
    public bool IsFree(int x, int y) => (uint)x < Size && (uint)y < Size && free[y * Size + x];
    public bool CanStand(Vector3 p) { var (x, y) = WorldToGrid(p); return IsFree(x, y); }
    public bool HasStopClearance(Vector3 p) => CanStand(p);
    internal bool Fresh(DateTime now, Vector3 p) => now >= ObservedAt && now - ObservedAt < ObservationLifetime && CanStand(p);

    public bool CanTraverse(Vector3 from, Vector3 to)
    {
        // Supercover rejects blocked corners as well as blocked endpoints.
        if (!NavigationGridTraversal.CanTraverse(new(from.X, from.Z), new(to.X, to.Z),
            new(origin.X - Step / 2, origin.Z - Step / 2), Step, Size, Size, IsFree)) return false;
        var (px, py) = WorldToGrid(from);
        int count = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(new(from.X, from.Z), new(to.X, to.Z)) / (Step * .2f)));
        for (int i = 1; i <= count; i++)
        {
            var (x, y) = WorldToGrid(Vector3.Lerp(from, to, (float)i / count));
            if (x == px && y == py) continue;
            int direction = Array.IndexOf(NavigationGrid.Directions, (x - px, y - py));
            if (direction < 0 || (edges[py * Size + px] & (1 << direction)) == 0) return false;
            px = x; py = y;
        }
        return true;
    }

    internal sealed class Builder(Vector3 center, DateTime started, IEurekaTerrainProbe probe)
    {
        private readonly Vector3 origin = center - new Vector3(Size / 2 * Step, 0, Size / 2 * Step);
        private readonly Vector3[] ground = new Vector3[Size * Size];
        private readonly bool[] free = new bool[Size * Size];
        private readonly byte[] edges = new byte[Size * Size];
        // Probe each undirected edge once. This keeps the wider scan bounded
        // without relaxing either diagonal clearance or the physical sweep.
        private static readonly int[] forward = Enumerable.Range(0, NavigationGrid.Directions.Length)
            .Where(d => { var (x, z) = NavigationGrid.Directions[d]; return z > 0 || z == 0 && x > 0; }).ToArray();
        private int index, edge;
        private bool complete;
        internal Vector3 Center => center;
        internal EurekaObservedTerrain? Advance(int maximumOperations = 40, double milliseconds = 2)
        {
            if (complete) throw new InvalidOperationException("Completed observations cannot be mutated.");
            var stamp = Stopwatch.GetTimestamp();
            for (int op = 0; op < maximumOperations; op++)
            {
                if (index < free.Length)
                {
                    int i = index++;
                    free[i] = probe.TryStand(origin + new Vector3(i % Size * Step, 0, i / Size * Step), out ground[i]);
                }
                else if (edge < free.Length * forward.Length)
                {
                    int i = edge / forward.Length, d = forward[edge++ % forward.Length];
                    var (dx, dz) = NavigationGrid.Directions[d];
                    int x = i % Size, z = i / Size, nx = x + dx, nz = z + dz;
                    bool Free(int xx, int zz) => (uint)xx < Size && (uint)zz < Size && free[zz * Size + xx];
                    if (Free(x, z) && Free(nx, nz) && (dx == 0 || dz == 0 || Free(x + dx, z) && Free(x, z + dz)))
                    {
                        int j = nz * Size + nx;
                        // Store both directions after one physical connector query.
                        if (j > i && probe.CanTraverse(ground[i], ground[j]))
                        {
                            edges[i] |= (byte)(1 << d);
                            int back = Array.IndexOf(NavigationGrid.Directions, (-dx, -dz));
                            edges[j] |= (byte)(1 << back);
                        }
                    }
                }
                else { complete = true; return new(origin, ground, free, edges, started); }
                if (Stopwatch.GetElapsedTime(stamp).TotalMilliseconds >= milliseconds) break;
            }
            return null;
        }
    }
}
