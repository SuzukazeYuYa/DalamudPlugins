using System.Numerics;
using DeepDungeon.Fsd.Core.EurekaOrthos;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Dalamud.Coord;
using DeepDungeon.Fsd.Dalamud.Map;
using MasterPlayer.MechanicRuntime;

internal static class EurekaMap3140Checks
{
    internal static int Run()
    {
        int checks = 0, routes = 0;
        void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        // Only native room flags from audited captures. No character,
        // position history, local paths, or dependence on a running collector.
        (int Layout, ushort[] Flags)[] captures =
        [
            (1, [0,0,0,0,0,0,0,0,0,0,0,0,26,204,4,0,8,37,0,0,0,0,0,0,0]),
            (1, [0,162,2,0,0,152,205,135,0,0,0,0,129,0,0,0,0,0,0,0,0,0,0,0,0]),
            (1, [0,0,0,0,0,0,0,0,0,0,0,0,138,204,148,0,8,165,0,0,0,0,0,0,0]),
            (0, [0,194,0,0,0,136,167,0,0,0,136,151,0,0,0,0,131,0,0,0,0,129,0,0,0]),
            (1, [0,0,2,18,0,200,172,141,133,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
            (0, [0,0,0,194,0,0,0,0,139,132,0,0,0,43,4,0,0,0,17,0,0,0,0,0,0]),
            (0, [0,162,0,0,0,24,135,0,0,0,0,139,196,0,0,136,133,0,0,0,0,0,0,0,0]),
            (1, [0,0,0,0,0,0,0,0,0,0,0,8,6,0,0,0,0,153,166,0,0,0,0,193,0]),
            // U35, U36 and U38 A: the newer capture bitmap disconnects room 22 with extra clearance.
            (0, [0,0,130,0,0,0,0,147,0,0,0,0,139,132,0,0,0,163,0,0,0,0,193,0,0]),
            (0, [0,0,0,0,0,0,0,194,0,0,152,140,135,0,0,0,0,163,0,0,0,0,129,0,0]),
            (0, [0,0,130,0,0,0,0,131,0,0,0,138,151,0,0,0,161,131,0,0,0,0,193,0,0]),
        ];
        void Routes(NavBitmap nav)
        {
            Check(nav.RoomAnchors.Count > 0, "captured floor resolves native room anchors");
            var from = nav.RoomAnchors[0].Pos;
            foreach (var anchor in nav.RoomAnchors.Skip(1))
            {
                using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var to = anchor.Pos;
                var route = new NavigationPlanner().Plan(new(DateTime.UtcNow,
                    new(from.X, from.Z), new(to.X, to.Z), .5f, 6, nav), cancel.Token);
                Check(route.Kind == EncounterRouteKind.Ready && route.Points.Length > 0,
                    "embedded31-39 map supports actual cross-room planning");
                Check(Vector2.Distance(route.Points[^1].Position, new(to.X, to.Z)) < .8f,
                    "route reaches selected room");
                var previous = from;
                foreach (var point in route.Points)
                {
                    var position = new Vector3(point.Position.X, 0, point.Position.Y);
                    Check(nav.CanTraverse(previous, position), "entire route respects current walls and doors");
                    previous = position;
                }
                routes++;
            }
        }
        for (int layout = 0; layout <= 1; layout++)
        {
            var key = new FloorMapKey(3, 4, 1102, layout);
            FloorMap.Reset();
            var map = FloorMap.Get(key, 31);
            Check(map is { Source: "built-in", Width: 1158, Height: 1158, PixelSize: .25f },
                "self-collected31-39 resources load through the actual built-in source");
            var origin = layout == 0 ? new Vector3(-444.75f, 0, 155.25f) : new Vector3(155.25f, 0, -444.75f);
            Check(map!.Key == key && map.Origin == origin, "31-39 uses its own key and captured origin");
            var flags = new ushort[25];
            for (int room = 0; room < 25; room++) if (map.Centers[room].HasValue) flags[room] = 15;
            var open = new NavBitmap(map, key, flags);
            var closed = new NavBitmap(map, key, new ushort[25]);
            foreach (var door in map.Doors)
            {
                var center = new Vector3(door.Box.M41, 0, door.Box.M43);
                Check(open.CanStand(center) && !closed.CanStand(center), "embedded map retains dynamic door blocking");
            }
            Routes(open);
            foreach (var capture in captures.Where(c => c.Layout == layout)) Routes(new NavBitmap(map, key, capture.Flags));
            for (int floor = 31; floor <= 39; floor++)
                Check(EurekaAssistancePolicy.Decide(3, 1102, floor, true, EurekaMapAvailability.Has(key)) == EurekaAssistanceMode.Explore,
                    "31-39 automatically acquires exploration through existing map policy");
        }
        Check(routes == 95, "both embedded layouts cover 40 all-open and 55 observed-floor routes");
        Check(!EurekaMapAvailability.Has(new(3, 4, 1102, 2)), "unknown layout remains missing");
        Check(!EurekaMapAvailability.Has(new(3, 4, 1101, 0)), "wrong territory cannot borrow31-39 map");
        Check(EurekaAssistancePolicy.Decide(3, 1102, 40, true, false) == EurekaAssistanceMode.Boss,
            "40 retains separate boss assistance without an ordinary map");
        for (int floor = 81; floor < 99; floor++)
        {
            if (floor % 10 == 0) continue;
            uint territory = (uint)(1099 + (floor - 1) / 10);
            for (int layout = 0; layout <= 1; layout++)
            {
                bool mapped = EurekaMapAvailability.Has(new(3, (floor - 1) / 10 + 1, territory, layout));
                Check(mapped && EurekaAssistancePolicy.Decide(3, territory, floor, true, mapped) ==
                    EurekaAssistanceMode.Explore, "high-floor A/B enter exploration");
            }
        }
        FloorMap.Reset();
        Console.WriteLine($"U31–39 embedded-map routes: {routes}/{routes}; gameTest=false");
        return checks;
    }
}


