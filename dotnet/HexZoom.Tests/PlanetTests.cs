using System.Numerics;
using HexZoom.Cli;

namespace HexZoom.Tests;

public class PlanetTests
{
    public static TheoryData<int> Radii => [1, 2, 3, 5];

    private static HexAddress At(string text) => HexAddress.TryParse(text, out var a) ? a! : throw new ArgumentException(text);

    [Fact]
    public void Every_hex_belongs_to_exactly_one_flower()
    {
        foreach (Hex hex in default(Hex).Within(60))
        {
            Assert.Equal(hex, hex.Parent.Child(hex.Petal));
            for (int petal = 0; petal < 7; petal++) Assert.Equal(hex, hex.Child(petal).Parent);
        }
    }

    [Theory, MemberData(nameof(Radii))]
    public void Every_hex_is_the_same_size_with_six_neighbours(int radius)
    {
        var planet = new Planet(radius);
        for (int level = 1; level <= 3; level++)
        {
            var all = planet.AllAt(level).Select(h => h.Cell).ToHashSet();
            Assert.Equal(planet.CountAt(level), all.Count);
            double step = Math.Pow(7, -(level - 1) / 2.0);
            foreach (PlanetCell cell in all)
            {
                var around = planet.Neighbors(cell).ToList();
                Assert.Equal(6, around.Distinct().Count());
                Assert.All(around, n => Assert.True(all.Contains(n) && n != cell && planet.Neighbors(n).Contains(cell)));
                // Really identical: every neighbour is exactly one step away, even across the joined edges.
                Assert.All(around, n => Assert.Equal(step, planet.Way(planet.Position(cell), planet.Position(n)).Magnitude, 9));
                Assert.All(around, n => Assert.Equal(1, planet.Distance(cell, n)));
            }
        }
    }

    [Theory, MemberData(nameof(Radii))]
    public void Parents_children_addresses_and_positions_agree(int radius)
    {
        var planet = new Planet(radius);
        foreach (var (address, cell) in planet.AllAt(3))
        {
            Assert.Equal(cell, planet.Find(address));
            Assert.Equal(address, planet.AddressOf(cell));
            Assert.Equal(cell, planet.At(3, planet.Position(cell)));
            Assert.Equal(cell, planet.Wrap(3, cell.Hex));
            for (int petal = 0; petal < 7; petal++) Assert.Equal(cell, planet.Parent(planet.Child(cell, petal)));
        }
    }

    [Fact]
    public void Going_straight_on_brings_you_back()
    {
        var planet = new Planet(5);
        foreach (int level in new[] { 1, 2, 3, 4 })
            foreach (HexDirection direction in Enum.GetValues<HexDirection>())
            {
                PlanetCell start = planet.At(level, new Complex(1.3, 2.1)), here = start;
                int steps = 0;
                do here = planet.Wrap(level, here.Hex.Neighbor(direction)); while (++steps < 100_000 && here != start);
                Assert.Equal(start, here);
            }
    }

    [Fact]
    public void Distance_is_the_fewest_steps()
    {
        var planet = new Planet(2);
        PlanetCell start = planet.Find(At("18-3"))!.Value;
        var steps = new Dictionary<PlanetCell, int> { [start] = 0 };
        var queue = new Queue<PlanetCell>([start]);
        while (queue.TryDequeue(out PlanetCell here))
            foreach (PlanetCell next in planet.Neighbors(here))
                if (steps.TryAdd(next, steps[here] + 1)) queue.Enqueue(next);
        Assert.All(steps, s => Assert.Equal(s.Value, planet.Distance(start, s.Key)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("-3")]
    [InlineData("8-")]
    [InlineData("8-7")]
    [InlineData("x")]
    [InlineData("8-3-4")]
    [InlineData("8-00000000")]
    public void Bad_addresses_are_refused(string text) => Assert.False(HexAddress.TryParse(text, out _));
}

public class WorldTests
{
    private static HexAddress At(string text) => HexAddress.TryParse(text, out var a) ? a! : throw new ArgumentException(text);
    private static IEnumerable<HexAddress> Inside(HexWorld world, string address, int depth) =>
        world.Planet.Descendants(At(address), depth).Select(d => d.Address);

    [Fact]
    public void Same_seed_same_world_and_different_seed_different_world()
    {
        static List<Land> Lands(int seed)
        {
            var world = new HexWorld { Seed = seed };
            return world.Planet.AllAt(4).Select(h => world.TerrainAt(h.Address).Land).ToList();
        }
        Assert.Equal(Lands(1), Lands(1));
        Assert.NotEqual(Lands(1), Lands(2));
    }

    [Fact]
    public void Land_follows_the_weights()
    {
        var world = new HexWorld();
        for (int root = 0; root < world.Planet.CountAt(1); root++)
            world.Edits[root.ToString()] = new HexEdit { Biome = Biome.Mountain, Altitude = Altitude.High, HighLow = HighLow.High };
        var all = world.Planet.AllAt(4).Select(h => world.TerrainAt(h.Address).Land).ToList();
        Assert.InRange(all.Count(l => l == Land.Peak) / (double)all.Count, 0.47, 0.53);
        Assert.InRange(all.Count(l => l == Land.IceCap) / (double)all.Count, 0.47, 0.53);
    }

    [Fact]
    public void The_world_has_seas_mountains_rivers_lakes_and_resources()
    {
        var world = new HexWorld { Radius = 20, Seed = 5 };
        WorldMap map = world.Map;
        int sim = WorldMap.SimLevel;
        WaterKind[] waters = map.Waters[sim];
        Assert.InRange(waters.Count(w => w == WaterKind.Ocean) / (double)waters.Length, 0.55, 0.75);
        Assert.Contains(WaterKind.Lake, waters);
        Assert.Contains(Land.Peak, map.Lands[sim]);
        Assert.Contains(Land.Mountain, map.Lands[sim]);
        Assert.Contains(Land.Forest, map.Lands[sim]);
        Assert.True(map.Resources[sim].Distinct().Count() >= 8);
        Assert.True(map.Heights[sim].Max() > 4000 && map.Heights[sim].Min() < -4000);
        // The land on every level matches what TerrainAt says, with no edits.
        for (int level = 1; level <= 3; level++)
        {
            Land[] lands = world.LandsOn(level);
            Assert.Equal(map.Lands[level], lands);
        }
        // Sea is water, land isn't, on every level.
        for (int level = 1; level <= WorldMap.Deepest; level++)
            for (int n = 0; n < map.Lands[level].Length; n++)
                Assert.Equal(map.Waters[level][n] is WaterKind.Ocean or WaterKind.Lake, map.Lands[level][n] <= Land.ShallowWater);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void Neighbour_tables_match_the_planet(int radius)
    {
        var planet = new Planet(radius);
        int[][] tables = planet.NeighbourTables(4);
        for (int level = 1; level <= 4; level++)
            foreach (var (_, cell) in planet.AllAt(level).Where((_, i) => i % 13 == 0))
            {
                long n = planet.NumberOf(cell);
                var expected = planet.Neighbors(cell).Select(planet.NumberOf).ToArray();
                Assert.Equal(expected, Enumerable.Range(0, 6).Select(d => (long)tables[level][n * 6 + d]).ToArray());
            }
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(20, 42)]
    public void Rivers_run_downhill_and_join_up(int radius, int seed)
    {
        WorldMap map = new HexWorld { Radius = radius, Seed = seed }.Map;
        int sim = WorldMap.SimLevel;
        int[] down = map.Downstream;
        int[] surfaces = map.Surfaces[sim];
        int rivers = 0;
        for (int c = 0; c < down.Length; c++)
        {
            if (down[c] < 0) continue;
            rivers++;
            // Each river runs downhill (or along the flat) until it reaches water, or a lake basin where it's used up.
            int at = c;
            for (int steps = 0; down[at] >= 0; steps++)
            {
                Assert.True(steps < down.Length, "a river goes round in circles");
                if (map.Waters[sim][at] == WaterKind.None) Assert.True(surfaces[down[at]] <= surfaces[at], $"{at} flows uphill");
                at = down[at];
            }
            Assert.True(map.Waters[sim][at] != WaterKind.None || map.Rivers[sim][at] != 0);
        }
        Assert.True(rivers > 0);
        // Every river has some water in it, and nothing else does. The biggest carry far more than the smallest.
        for (int level = 1; level <= WorldMap.Deepest; level++)
            for (int c = 0; c < map.Rivers[level].Length; c++)
                Assert.True((map.Rivers[level][c] != 0) == (map.Flows[level][c] != 0), $"level {level}, hex {c}");
        if (radius >= 20) Assert.True(map.Flows[sim].Max() > 150 && map.Flows[sim].Where(f => f > 0).Min() < 40);
        // The same on level 4, down every gorge and past every lake.
        int[] beds = map.Surfaces[WorldMap.Deepest];
        for (int c = 0; c < down.Length; c++)
        {
            if (down[c] < 0) continue;
            int side = Enumerable.Range(0, 6).First(d => map.Neighbours[sim][c * 6 + d] == down[c]);
            int[] path = { c * 7, c * 7 + side + 1, down[c] * 7 + (side + 3) % 6 + 1, down[c] * 7 };
            for (int i = 0; i < 3; i++)
                Assert.True(beds[path[i + 1]] <= beds[path[i]], $"level 4: uphill from {path[i]} at {beds[path[i]]} to {path[i + 1]} at {beds[path[i + 1]]}");
        }
        // Nothing starts on ice, and there are about as many rivers as in an atlas of the Earth, where 15% of hexes have one
        // both overall and above 1500 m.
        var fed = new HashSet<int>(down.Where(to => to >= 0));
        for (int c = 0; c < down.Length; c++)
            if (map.Lands[sim][c] == Land.IceCap) Assert.True(down[c] < 0 || fed.Contains(c), $"a river starts on ice at {c}");
        if (radius >= 20)
        {
            double Share(int above)
            {
                var land = Enumerable.Range(0, down.Length).Where(c => map.Waters[sim][c] != WaterKind.Ocean && map.Heights[sim][c] >= above).ToArray();
                return land.Count(c => down[c] >= 0) / (double)land.Length;
            }
            Assert.InRange(Share(int.MinValue), 0.11, 0.20);
            Assert.InRange(Share(1500), 0.06, 0.22);
        }
        // Every river side on every level meets the same side of the hex next door.
        for (int level = 1; level <= WorldMap.Deepest; level++)
        {
            int[] nb = map.Neighbours[level];
            byte[] sides = map.Rivers[level];
            for (int n = 0; n < sides.Length; n++)
                for (int d = 0; d < 6; d++)
                    if ((sides[n] & 1 << d) != 0) Assert.True((sides[nb[n * 6 + d]] & 1 << (d + 3) % 6) != 0, $"level {level} hex {n}");
        }
    }

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    [InlineData(99)]
    public void Climate_zones_sit_apart_on_land_and_the_land_is_like_the_Earths(int seed)
    {
        var world = new HexWorld { Radius = HexWorld.NewRadius, Seed = seed };
        WorldMap map = world.Map;
        Planet planet = world.Planet;
        PlanetCell Middle(Zone zone) => planet.Find(new HexAddress(zone.Middle))!.Value;
        Assert.True(map.Zones.Count >= 5);
        // One each of these, and the rest have ordinary weather.
        foreach (Climate climate in new[] { Climate.Cold, Climate.Dry, Climate.Wet }) Assert.Single(map.Zones, z => z.Climate == climate);
        foreach (Zone zone in map.Zones)
        {
            // The 7 hexes of a zone never touch another zone's.
            Assert.All(map.Zones.Where(z => z != zone), other => Assert.True(planet.Distance(Middle(zone), Middle(other)) > 5));
            int[] inside = planet.Neighbors(Middle(zone)).Append(Middle(zone))
                .SelectMany(c => Enumerable.Range((int)planet.NumberOf(c) * 49, 49)).ToArray();
            int[] land = inside.Where(c => map.Lands[3][c] > Land.ShallowWater).ToArray();
            Assert.True(land.Length * 2 > inside.Length, $"{zone.Climate} {zone.Middle} is mostly water");
            int desert = land.Count(c => map.Lands[3][c] is Land.Sand or Land.Dunes);
            double rain = land.Average(c => map.Rains[3][c]);
            if (zone.Climate == Climate.Dry) Assert.True(rain < 100, $"dry {zone.Middle} gets {rain:0} mm");
            else Assert.True(desert * 4 < land.Length, $"{zone.Climate} {zone.Middle} has {desert} desert of {land.Length}");
        }
        var figures = Census.Of(map).Figures()
            .ToDictionary(f => f.Name.Trim(), f => f.Value);
        Assert.InRange(figures["Desert, % of the land"], 2, 15); // the Earth has 12, from several dry areas
        Assert.InRange(figures["desert beside ice, %"], 0, 2); // 0
        Assert.InRange(figures["desert beside forest or jungle, %"], 0, 8); // 1
        // Ridges and island arcs lie deep, so no dashes of lighter sea follow the plate edges. The Earth has 135 small patches.
        Assert.InRange(figures["Lighter patches with deep sea all round"], 0, 15);
        // Wide plains and tablelands, not the same lumps everywhere with thin ranges sticking out.
        Assert.InRange(figures["Plains: under 500 m, under 150 m of relief, %"], 27, 40); // 33
        Assert.InRange(figures["Plateaus: over 500 m, under 300 m of relief, %"], 8, 18); // 11
        Assert.InRange(figures["over 1000 m"], 2, 7); // 3
        Assert.InRange(figures["Hilly: 300 to 900 m of relief, %"], 22, 36); // 30
        Assert.InRange(figures["Height: half the land that isn't ice is below, m"], 280, 450); // 364
    }

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    public void Waves_cut_cliffs_and_gather_sand_in_calmer_water(int seed)
    {
        WorldMap map = new HexWorld { Radius = HexWorld.NewRadius, Seed = seed }.Map;
        int[] nb = map.Neighbours[3];
        int Land(int c) => Enumerable.Range(0, 6).Count(d => map.Waters[3][nb[c * 6 + d]] != WaterKind.Ocean);
        int[] sea = Enumerable.Range(0, map.Waves.Length).Where(c => map.Waters[3][c] == WaterKind.Ocean).ToArray();
        Assert.All(map.Waves, w => Assert.InRange(w, 0, 1000));
        Assert.All(Enumerable.Range(0, map.Waves.Length).Except(sea), c => Assert.Equal(0, map.Waves[c]));
        // Inlets are calmer than the open sea.
        Assert.True(sea.Where(c => Land(c) >= 4).Average(c => map.Waves[c]) * 2 < sea.Where(c => Land(c) == 0).Average(c => map.Waves[c]));

        var figures = Census.Of(map).Figures().ToDictionary(f => f.Name.Trim(), f => f.Value);
        Assert.InRange(figures["Beaches, % of the coast that isn't ice"], 22, 40); // 31
        Assert.InRange(figures["Cliffs, % of the coast"], 35, 60); // 52

        // On level 4, only the sea and the land beside it have shores, and beaches run on from hex to hex instead of lying in dots.
        nb = map.Neighbours[4];
        int beaches = 0, alone = 0;
        for (int c = 0; c < map.Shores[4].Length; c++)
        {
            if (map.Waters[4][c] == WaterKind.Ocean) continue;
            int[] around = Enumerable.Range(0, 6).Select(d => nb[c * 6 + d]).ToArray();
            if (around.All(n => map.Waters[4][n] != WaterKind.Ocean)) Assert.Equal(0, map.Shores[4][c]);
            if ((map.Shores[4][c] & 3) == 0) continue;
            beaches++;
            if (around.All(n => map.Waters[4][n] == WaterKind.Ocean || (map.Shores[4][n] & 3) == 0)) alone++;
        }
        Assert.True(alone * 20 < beaches, $"{alone} of {beaches} beaches are on their own");
    }

    [Fact]
    public void Smoothing_joins_lone_hexes_leaves_edits_alone_and_matches_hex_by_hex()
    {
        var world = new HexWorld { Seed = 7, Levels = 5 };
        world.Edits["3"] = new HexEdit { Biome = Biome.Water };
        world.Edits["5-1"] = new HexEdit { Land = Land.Peak };
        world.Edits["5-123"] = new HexEdit { Land = Land.Forest };
        Planet planet = world.Planet;
        Land[] lands = world.LandsOn(4);

        // The whole-level answer and the hex-by-hex answer agree.
        foreach (var (address, cell) in planet.AllAt(4))
            Assert.Equal(lands[planet.NumberOf(cell)], world.TerrainAt(address).Land);
        Land[] five = world.LandsOn(5);
        foreach (var (address, cell) in planet.AllAt(5).Where((_, i) => i % 97 == 0))
            Assert.Equal(five[planet.NumberOf(cell)], world.TerrainAt(address).Land);

        // Painted hexes stay as painted, even a lone one.
        Assert.Equal(Land.Forest, world.TerrainAt(At("5-123")).Land);
        Assert.All(Inside(world, "5-1", 2).Where(a => a.ToString() != "5-123"), a => Assert.Equal(Land.Peak, world.TerrainAt(a).Land));

        // Inside the biome edit, few hexes are left almost alone among neighbours that agree on something else.
        int lone = 0;
        foreach (var (_, cell) in planet.AllAt(4).Where(h => h.Address.Root == 3))
        {
            Land own = lands[planet.NumberOf(cell)];
            var around = planet.Neighbors(cell).Select(n => lands[planet.NumberOf(n)]).ToList();
            if (around.Count(l => l == own) <= 1 && around.GroupBy(l => l).Max(g => g.Count()) >= 3) lone++;
        }
        Assert.True(lone < 343 / 50, $"{lone} lone hexes");
    }

    [Fact]
    public void Numbers_count_children_in_petal_order()
    {
        var planet = new Planet(4);
        for (int level = 1; level <= 3; level++)
        {
            long expected = 0;
            foreach (var (_, cell) in planet.AllAt(level)) Assert.Equal(expected++, planet.NumberOf(cell));
        }
    }

    [Fact]
    public void Edits_reach_everything_inside_and_the_deepest_wins()
    {
        var world = new HexWorld { Levels = 6 };
        world.Edits["8"] = new HexEdit { Biome = Biome.Water };
        world.Edits["8-2"] = new HexEdit { Land = Land.Peak };
        world.Edits["8-21"] = new HexEdit { Biome = Biome.Desert, Altitude = Altitude.Low };
        Assert.All(Inside(world, "8-1", 2), a => Assert.True(world.TerrainAt(a).Land <= Land.ShallowWater));
        Assert.All(Inside(world, "8-20", 2), a => Assert.Equal(Land.Peak, world.TerrainAt(a).Land));
        Assert.All(Inside(world, "8-21", 2), a => Assert.True(world.TerrainAt(a).Land is Land.Sand or Land.Dunes or Land.LowLand));
        Assert.Equal(world.TerrainAt(At("5-123")).Land, world.TerrainAt(At("5-12345")).Land);
    }

    [Fact]
    public void Paths_are_connected_stay_dry_and_take_the_short_way_round()
    {
        var world = new HexWorld();
        Planet planet = world.Planet;
        for (int root = 0; root < 91; root++) world.Edits[root.ToString()] = new HexEdit { Land = Land.Land };
        // Far east to far west: straight over the joined edge, rather than all the way back across.
        HexAddress east = planet.AddressOf(planet.At(3, new Complex(4.5, 0))), west = planet.AddressOf(planet.At(3, new Complex(-4.5, 0)));
        HexPath direct = Pathfinder.Find(world, east, west, Travel.Walk)!;
        Assert.Equal(direct.Cost, direct.Steps.Count - 1);
        Assert.Equal(direct.Cost, planet.Distance(planet.Find(east)!.Value, planet.Find(west)!.Value));
        Assert.True(direct.Cost < 9 * 7 * 0.75);

        // Flood something on the way and it has to go round.
        int flooded = direct.Steps[direct.Steps.Count / 2].Root;
        world.Edits[flooded.ToString()] = new HexEdit { Land = Land.DeepWater };
        HexPath dry = Pathfinder.Find(world, east, west, Travel.Walk)!;
        Assert.DoesNotContain(dry.Steps, s => s.Root == flooded);
        Assert.True(dry.Cost >= direct.Cost);
        Assert.All(dry.Steps.Zip(dry.Steps.Skip(1)), p => Assert.Contains(planet.Find(p.Second)!.Value, planet.Neighbors(planet.Find(p.First)!.Value)));
    }

    [Fact]
    public void Routes_are_the_cheapest_possible()
    {
        // Compare against a search with no shortcuts.
        var world = new HexWorld { Seed = 3 };
        Planet planet = world.Planet;
        PlanetCell start = planet.Find(At("8-00"))!.Value;
        var cost = new Dictionary<PlanetCell, int> { [start] = 0 };
        var queue = new PriorityQueue<PlanetCell, int>();
        queue.Enqueue(start, 0);
        while (queue.TryDequeue(out PlanetCell here, out int spent))
        {
            if (spent > cost[here]) continue;
            foreach (PlanetCell next in planet.Neighbors(here))
                if (Pathfinder.CostToEnter(world.TerrainAt(next).Land, Travel.Walk) is { } step && spent + step < cost.GetValueOrDefault(next, int.MaxValue))
                    queue.Enqueue(next, cost[next] = spent + step);
        }
        foreach (string end in new[] { "20-00", "41-00", "15-33", "30-15", "3-21" })
        {
            PlanetCell goal = planet.Find(At(end))!.Value;
            Assert.Equal(cost.TryGetValue(goal, out int c) ? c : null, Pathfinder.Find(world, At("8-00"), At(end), Travel.Walk)?.Cost);
        }
    }

    [Fact]
    public void Painted_land_stands_at_a_height_that_suits_it()
    {
        var world = new HexWorld { Seed = 7 };
        Planet planet = world.Planet;
        var sea = planet.AllAt(3).First(h => world.Map.Lands[3][planet.NumberOf(h.Cell)] == Land.DeepWater).Address;
        var peak = planet.AllAt(3).First(h => world.Map.Lands[3][planet.NumberOf(h.Cell)] >= Land.Mountain).Address;
        Ground before = world.GroundAt(peak);
        world.Edits[sea.ToString()] = new HexEdit { Land = Land.Peak };
        world.Edits[peak.ToString()] = new HexEdit { Land = Land.Water };
        Assert.Equal((4500, 4500, WaterKind.None), (world.GroundAt(sea).Height, world.GroundAt(sea).Surface, world.GroundAt(sea).Water));
        Assert.Equal((before.Surface, WaterKind.Lake), (world.GroundAt(peak).Surface, world.GroundAt(peak).Water)); // a lake up there
        Assert.Equal(before.RiverSides, world.GroundAt(peak).RiverSides);
        world.Edits.Clear();
        Assert.Equal(before, world.GroundAt(peak));
    }

    [Fact]
    public void An_island_cannot_be_walked_off()
    {
        var world = new HexWorld();
        for (int root = 0; root < 91; root++) world.Edits[root.ToString()] = new HexEdit { Land = Land.Land };
        foreach (PlanetCell next in world.Planet.Neighbors(world.Planet.Find(At("0"))!.Value))
            world.Edits[world.Planet.AddressOf(next).ToString()] = new HexEdit { Land = Land.DeepWater };
        Assert.Null(Pathfinder.Find(world, At("0-00"), At("60-00"), Travel.Walk));
    }
}

public class CommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("hexzoom").FullName;
    private string World => Path.Combine(_folder, "w.json");
    public void Dispose() => Directory.Delete(_folder, true);
    private string Run(params string[] args) => Program.Run([.. args, "--world", World]);

    [Fact]
    public void Edits_are_saved_and_can_be_cleared()
    {
        Run("new", "--seed", "7");
        string before = Run("look", "9-364");
        Run("set", "9-364", "land=Peak", "name=Watchtower", "note=Seen from afar");
        Assert.Contains("\"Watchtower\"", Run("look", "9-364"));
        Assert.Contains("Terrain: Peak", Run("look", "9-364"));
        Assert.Contains("9-364", Run("find", "watch"));
        Run("set", "9-364", "name=", "note=");
        Assert.DoesNotContain("Watchtower", Run("info"));
        Run("clear", "9-364");
        Assert.Equal(before, Run("look", "9-364"));
    }

    [Fact]
    public void Every_command_works_on_a_fresh_world()
    {
        Run("new", "--seed", "7");
        Run("info");
        Assert.Contains("Desert, % of the land", Run("compare"));
        foreach (string a in new[] { "0", "0-1", "41-00", "90-666" }) Run("look", a);
        Assert.StartsWith("0  level 1", Run("at", "0.1", "-0.2", "--level", "1"));
        Run("at", "-30", "-12");
        Run("map");
        Run("map", "--level", "1", "--show", "id");
        foreach (string show in new[] { "land", "id", "region" }) Run("map", "0-00", "--radius", "4", "--show", show);
        Assert.Equal(2791, Run("list").Trim().Split('\n').Length);
        Run("find", "Water");
        Run("find", "Water", "--near", "0");
        Run("path", "0-000", "0-000");
        Run("path", "0-000", "41-000", "--by", "fly");
        string png = Path.Combine(_folder, "a.png");
        Run("render", "--out", png, "--size", "64");
        Run("render", "0", "--out", png, "--size", "64");
        Run("render", "9-36", "--out", png, "--size", "64", "--radius", "3");
        Assert.Equal(0x89, File.ReadAllBytes(png)[0]);
    }

    [Fact]
    public void Older_worlds_still_open()
    {
        File.WriteAllText(World, """{ "Seed": 42, "Radius": 3, "Levels": 4, "Edits": { "4-000": { "Name": "Greenhollow" } } }""");
        Assert.Contains("Greenhollow", Run("look", "4-000"));
        File.WriteAllText(World, """{ "Seed": 42, "Size": 3, "Levels": 4, "Edits": { "4-000": { "Name": "Greenhollow" } } }""");
        Assert.Contains("Greenhollow", Run("look", "4-000"));
    }

    [Fact]
    public void Mistakes_get_a_message_and_change_nothing()
    {
        Assert.Throws<UsageException>(() => Run("info"));
        Run("new", "--seed", "7");
        string saved = File.ReadAllText(World);
        Assert.Throws<UsageException>(() => Run("new"));
        Assert.Throws<UsageException>(() => Run("look", "2791"));
        Assert.Throws<UsageException>(() => Run("look", "0-0000"));
        Assert.Throws<UsageException>(() => Run("at", "x", "0"));
        Assert.Throws<UsageException>(() => Run("set", "0", "land=Lava"));
        Assert.Throws<UsageException>(() => Run("set", "0", "land=3"));
        Assert.Throws<UsageException>(() => Run("map", "0", "--wat", "1"));
        Assert.Throws<UsageException>(() => Run("path", "0", "0-1"));
        Assert.Equal(saved, File.ReadAllText(World));
    }
}
