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
    public void The_map_has_continents_seas_islands_lakes_and_mountains()
    {
        var world = new HexWorld { Radius = 20, Seed = 5 };
        WorldMap map = world.Map;
        var level2 = world.Planet.AllAt(2).Select(h => world.TerrainAt(h.Address)).ToList();
        Assert.InRange(level2.Count(t => t.IsWater) / (double)level2.Count, 0.55, 0.72);
        Assert.Contains(map.Territories, t => t.IsIsland);
        Assert.Contains(map.Territories, t => t.Biome == Biome.Mountain);
        Assert.Contains(level2, t => t.Land == Land.Peak);
        Assert.Contains(map.Lakes, lake => lake);
        Assert.Equal(map.Count, level2.Count);
        for (int c = 0; c < map.Count; c++)
        {
            bool water = map.Biomes[c] == Biome.Water;
            var around = Enumerable.Range(0, 6).Select(d => map.Neighbours[c * 6 + d]).ToList();
            // Sea goes shallow, then deeper, away from the shore.
            if (water && !map.Lakes[c] && around.Any(n => map.Biomes[n] != Biome.Water)) Assert.Equal(Altitude.High, map.Altitudes[c]);
            if (water && map.Altitudes[c] == Altitude.Low) Assert.All(around, n => Assert.Equal(Biome.Water, map.Biomes[n]));
            // Neighbours really are next to each other, both ways round.
            Assert.All(around, n => Assert.Contains(c, Enumerable.Range(0, 6).Select(d => map.Neighbours[n * 6 + d])));
            if (map.Owner[c] != WorldMap.Sea && !water) Assert.False(map.Territories[map.Owner[c]].IsIsland && around.Any(n => map.Owner[n] != WorldMap.Sea && !map.Territories[map.Owner[n]].IsIsland && map.Biomes[n] != Biome.Water));
        }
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

        // Few hexes are left almost alone among neighbours that agree on something else.
        int lone = 0;
        foreach (var (_, cell) in planet.AllAt(4))
        {
            Land own = lands[planet.NumberOf(cell)];
            var around = planet.Neighbors(cell).Select(n => lands[planet.NumberOf(n)]).ToList();
            if (around.Count(l => l == own) <= 1 && around.GroupBy(l => l).Max(g => g.Count()) >= 3) lone++;
        }
        Assert.True(lone < planet.CountAt(4) / 50, $"{lone} lone hexes");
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
        foreach (string a in new[] { "0", "0-1", "41-00", "90-666" }) Run("look", a);
        Assert.StartsWith("0  level 1", Run("at", "0.1", "-0.2", "--level", "1"));
        Run("at", "-30", "-12");
        Run("map");
        Run("map", "--level", "1", "--show", "id");
        foreach (string show in new[] { "land", "id", "region" }) Run("map", "0-00", "--radius", "4", "--show", show);
        Assert.Equal(1261, Run("list").Trim().Split('\n').Length);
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
        Assert.Throws<UsageException>(() => Run("look", "1261"));
        Assert.Throws<UsageException>(() => Run("look", "0-0000"));
        Assert.Throws<UsageException>(() => Run("at", "x", "0"));
        Assert.Throws<UsageException>(() => Run("set", "0", "land=Lava"));
        Assert.Throws<UsageException>(() => Run("set", "0", "land=3"));
        Assert.Throws<UsageException>(() => Run("map", "0", "--wat", "1"));
        Assert.Throws<UsageException>(() => Run("path", "0", "0-1"));
        Assert.Equal(saved, File.ReadAllText(World));
    }
}
