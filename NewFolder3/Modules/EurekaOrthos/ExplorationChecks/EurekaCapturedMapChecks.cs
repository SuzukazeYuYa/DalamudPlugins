using System.Numerics;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.Coord;
using DeepDungeon.Fsd.Dalamud.Map;
using MasterPlayer.MechanicRuntime;

internal static class EurekaCapturedMapChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        // Native room flags from the captured observations.
        (int Floor, int Layout, ushort[] Flags)[] floors41To47 =
        [
            (42, 0, [0,0,146,0,0,0,0,163,0,0,0,138,133,0,0,0,131,0,0,0,0,193,0,0,0]),
            (44, 0, [0,130,0,0,0,216,167,0,0,0,0,137,134,0,0,0,0,129,0,0,0,0,0,0,0]),
            (45, 0, [0,0,0,0,0,0,0,0,130,0,0,0,0,203,164,0,0,0,147,0,0,0,0,129,0]),
            (46, 0, [0,194,0,0,0,24,135,0,0,0,0,139,4,0,0,8,165,0,0,0,0,0,0,0,0]),
            (47, 0, [0,0,0,0,0,0,0,0,10,4,0,0,0,35,0,0,0,0,139,196,0,0,0,17,0]),
            (41, 1, [0,0,130,146,0,0,168,141,205,132,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
            (43, 1, [0,2,130,162,0,136,205,141,149,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
        ];
        (int Floor, int Layout, ushort[] Flags)[] floors51To59 =
        [
            (51, 1, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,154,44,12,4,0,193,0,0,0]),
            (51, 1, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,154,172,140,132,0,193,0,0,0]),
            (52, 0, [0,162,0,0,0,200,135,0,0,0,136,135,0,0,0,136,135,0,0,0,0,145,0,0,0]),
            (53, 1, [0,2,2,0,0,0,9,135,0,0,216,140,165,0,0,0,0,0,0,0,0,0,0,0,0]),
            (54, 0, [0,0,130,0,0,0,0,195,0,0,0,0,139,172,148,0,0,131,0,0,0,0,129,0,0]),
            (55, 1, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,200,142,158,134,0,0,161,129,129,0]),
            (56, 1, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,10,30,204,4,0,161,1,0,0]),
            (57, 0, [0,0,2,0,0,0,0,195,0,0,0,154,133,0,0,0,161,0,0,0,0,0,0,0,0]),
            (58, 1, [0,0,0,194,0,8,12,158,141,4,0,0,161,0,0,0,0,0,0,0,0,0,0,0,0]),
            (59, 1, [0,0,146,0,0,0,0,139,164,0,0,0,137,196,0,0,0,0,0,0,0,0,0,0,0]),
        ];
        (int Floor, int Layout, ushort[] Flags)[] floors61To69 =
        [
            (63, 0, [0,0,0,0,0,0,0,0,0,0,136,142,156,134,0,136,133,0,169,196,0,0,0,0,0]),
            (66, 0, [0,0,0,0,0,0,0,130,0,0,0,0,139,142,132,0,0,131,201,148,0,0,161,0,0]),
            (67, 0, [0,0,0,0,0,8,22,0,0,0,0,9,140,206,4,0,0,0,137,164,0,0,0,0,0]),
            (68, 0, [0,0,0,162,0,0,0,0,139,132,0,0,0,211,0,0,0,0,139,132,0,0,0,129,0]),
            (69, 0, [0,0,2,0,0,0,0,19,0,0,0,8,199,0,0,0,0,163,0,0,0,0,129,0,0]),
            (61, 1, [0,0,130,146,0,136,140,173,197,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
            (62, 1, [0,0,0,194,0,136,140,142,165,0,0,0,137,140,148,0,0,0,0,0,0,0,0,0,0]),
            (64, 1, [0,0,2,0,0,0,0,195,0,0,136,156,141,140,164,0,0,0,0,0,0,0,0,0,0]),
            (65, 1, [0,0,2,0,0,152,140,205,172,132,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
        ];
        (int Floor, int Layout, ushort[] Flags)[] floors71To75 =
        [
            (71, 0, [0,162,0,0,0,0,131,0,0,0,0,195,0,0,0,152,133,0,0,0,0,0,0,0,0]),
            (73, 0, [0,0,0,0,0,0,0,0,34,0,0,0,0,19,0,0,0,0,203,4,0,0,0,1,0]),
            (71, 1, [0,0,0,0,0,0,0,0,0,0,168,204,142,148,0,0,0,137,134,0,0,0,0,129,0]),
            (72, 1, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,136,172,222,142,132,0,0,129,129,0]),
            (72, 1, [0,0,0,0,0,0,0,0,0,0,136,156,166,0,0,0,0,195,0,0,0,0,129,0,0]),
            (73, 1, [0,130,0,0,0,136,173,158,204,132,0,0,131,0,0,0,0,129,0,0,0,0,0,0,0]),
            (74, 1, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,152,204,142,142,164,0,0,129,129,0]),
            (75, 1, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,200,142,14,14,4,0,1,33,17,0]),
        ];
        CheckGroup(5, 1103, 41, floors41To47, 106, 78);
        CheckGroup(6, 1104, 51, floors51To59, 90, 126);
        CheckGroup(7, 1105, 61, floors61To69, 120, 102);
        CheckGroup(8, 1106, 71, floors71To75, 72, 128);
        (int Floor, int Layout, ushort[] Flags)[] floors81To87 =
        [
            (81, 1, [0,0,0,130,0,0,0,170,141,212,0,136,133,0,0,0,0,0,0,0,0,0,0,0,0]),
            (82, 0, [0,162,0,0,0,0,131,0,0,0,0,137,142,134,0,0,0,129,209,0,0,0,0,0,0]),
            (83, 0, [0,146,0,0,0,0,131,0,0,0,0,131,0,0,0,168,197,0,0,0,0,0,0,0,0]),
            (84, 0, [0,0,130,0,0,0,162,131,0,0,136,141,199,0,0,0,0,131,0,0,0,0,145,0,0]),
            (85, 0, [0,0,0,194,0,0,0,0,139,148,0,0,0,131,0,0,0,0,163,0,0,0,0,129,0]),
            (86, 0, [0,0,0,0,0,0,0,0,0,0,200,142,156,134,0,168,135,0,129,0,0,129,0,0,0]),
            (87, 0, [0,0,0,0,0,0,0,0,26,4,136,206,44,13,4,0,1,0,0,0,0,0,0,0,0]),
        ];
        CheckGroup(9, 1107, 81, floors81To87, 128, 66);
        CheckGroup(10, 1108, 91, [(91, 0, [0,0,0,0,0,0,0,0,0,0,136,198,0,0,0,24,39,0,0,0,0,1,0,0,0]),
            (92, 1, [0,0,0,0,0,0,0,0,0,0,0,0,18,0,0,0,10,199,0,0,0,1,33,0,0])], 64, 64);
        Check(EurekaAssistancePolicy.Decide(3, 1108, 99, true, true) == EurekaAssistanceMode.Boss &&
            EurekaAssistancePolicy.Decide(3, 1108, 100, true, true) == EurekaAssistanceMode.Reward, "U99/100 do not explore");
        FloorMap.Reset();
        return checks;

        void CheckGroup(int group, uint territory, byte firstFloor,
            (int Floor, int Layout, ushort[] Flags)[] observations, int expectedA, int expectedB)
        {
            int lastFloor = group == 10 ? 98 : firstFloor + 8;
            for (int layout = 0; layout < (expectedB == 0 ? 1 : 2); layout++)
            {
                var key = new FloorMapKey(3, group, territory, layout);
                FloorMap.Reset();
                var map = FloorMap.Get(key, firstFloor) ?? throw new Exception($"Unable to load embedded map {key}");
                var origin = (group, layout) switch
                {
                    (9 or 10, 0) => new Vector3(-480.75f, 0, 118.5f),
                    (9 or 10, 1) => new Vector3(118.5f, 0, -480.75f),
                    (8, 0) => new Vector3(-436.25f, 0, 166.5f),
                    (7, 0) => new Vector3(-436.25f, 0, 167.75f),
                    (7 or 8, 1) => new Vector3(167.5f, 0, -430.75f),
                    (_, 0) => new Vector3(-433.75f, 0, 167),
                    _ => new Vector3(169, 0, -430.75f),
                };
                Check(map.Key == key && map.Source == "built-in" && map.Origin == origin && map.PixelSize == .25f, $"U{firstFloor}–{lastFloor} loads its own map: {key}");
                Check(map.Centers.Count(c => c.HasValue) == 21 && map.Doors.Length == 28, $"{key}: geometry counts");
                var noConnections = map.Centers.Select(c => c.HasValue ? (ushort)16 : (ushort)0).ToArray();
                var closed = new NavBitmap(map, key, noConnections);
                var open = new NavBitmap(map, key, noConnections.Select(f => f != 0 ? (ushort)31 : f).ToArray());
                Check(open.RoomAnchors.All(a => open.CanStand(a.Pos)), $"{key}: room anchors provide safe standing points");
                int routes = 0;
                foreach (var door in map.Doors)
                {
                    var (delta, opposite) = door.Connection switch { 1 => (-5, 2), 2 => (5, 1), 4 => (-1, 8), 8 => (1, 4), _ => throw new Exception() };
                    var doorCenter = new Vector3(door.Box.M41, 0, door.Box.M43);
                    Check(open.CanStand(doorCenter) && !closed.CanStand(doorCenter), $"{key}: door {door.Cell}/{door.Connection} closes");
                    int other = door.Cell + delta;
                    Check(Plan(closed, door.Cell, other).Kind != EncounterRouteKind.Ready, $"{key}: closed link {door.Cell}->{other} cannot be crossed");
                    var flags = (ushort[])noConnections.Clone();
                    flags[door.Cell] |= (ushort)door.Connection;
                    flags[other] |= (ushort)opposite;
                    var singleDoor = new NavBitmap(map, key, flags);
                    CheckRoute(singleDoor, door.Cell, other, "single open door");
                    CheckRoute(singleDoor, other, door.Cell, "single open door");
                }
                foreach (var (floor, _, flags) in observations.Where(o => o.Layout == layout))
                {
                    var nav = new NavBitmap(map, key, flags);
                    Check(nav.RoomAnchors.Count == flags.Count(f => f != 0), $"{key}: U{floor} native room indices resolve");
                    var from = nav.RoomAnchors[0].Room;
                    foreach (var to in nav.RoomAnchors.Skip(1))
                    {
                        CheckRoute(nav, from, to.Room, $"U{floor}");
                        CheckRoute(nav, to.Room, from, $"U{floor}");
                    }
                }
                for (int floor = firstFloor; floor <= lastFloor; floor++)
                    Check(EurekaAssistancePolicy.Decide(3, territory, floor, true, EurekaMapAvailability.Has(key)) == EurekaAssistanceMode.Explore,
                        $"{key}: U{floor} automatically enters exploration");
                int expected = layout == 0 ? expectedA : expectedB;
                Check(routes == expected, $"{key}: unexpected route coverage {routes}/{expected}");
                Console.WriteLine($"U{firstFloor}–{lastFloor} layout {(layout == 0 ? 'A' : 'B')} embedded routes: {routes}/{expected}; doors: 28/28; gameTest=false");

                EncounterRoute Plan(NavBitmap nav, int from, int to)
                {
                    var a = map.Centers[from]!.Value;
                    var b = map.Centers[to]!.Value;
                    return new NavigationPlanner().Plan(new(DateTime.UtcNow, new(a.X, a.Z), new(b.X, b.Z), .5f, 6, nav), CancellationToken.None);
                }
                void CheckRoute(NavBitmap nav, int from, int to, string state)
                {
                    var route = Plan(nav, from, to);
                    Check(route.Kind == EncounterRouteKind.Ready && route.Points.Length > 0, $"{key} {state}: {from}->{to} {route.Reason}");
                    var goal = map.Centers[to]!.Value;
                    Check(Vector2.Distance(route.Points[^1].Position, new(goal.X, goal.Z)) < .8f, $"{key}: route reaches room {to}");
                    var previous = map.Centers[from]!.Value;
                    foreach (var point in route.Points)
                    {
                        var next = new Vector3(point.Position.X, 0, point.Position.Y);
                        Check(nav.CanTraverse(previous, next), $"{key}: route must not cross terrain or closed doors");
                        previous = next;
                    }
                    routes++;
                }
            }
            Check(!EurekaMapAvailability.Has(new(3, group, territory, 2))
                && EurekaAssistancePolicy.Decide(3, territory, lastFloor, true, false) == EurekaAssistanceMode.Manual,
                $"unknown layout in U group {group} remains manual");
            Check(!EurekaMapAvailability.Has(new(3, group, territory - 1, 0)), $"U group {group} cannot borrow a nearby territory map");
            Check(EurekaAssistancePolicy.Decide(3, territory, lastFloor + 1, true, false) == EurekaAssistanceMode.Boss,
                $"U{lastFloor + 1} keeps independent boss assistance");
        }
    }
}
