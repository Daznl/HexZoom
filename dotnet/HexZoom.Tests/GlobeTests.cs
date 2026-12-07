using System.Numerics;
using HexZoom.Cli;

namespace HexZoom.Tests;

public class GlobeTests
{
    public static TheoryData<int> Sizes => [1, 2, 3];

    private static HexAddress At(string text) => HexAddress.TryParse(text, out var a) ? a! : throw new ArgumentException(text);

    [Fact]
    public void Every_flat_hex_belongs_to_exactly_one_flower()
    {
        foreach (Hex hex in default(Hex).Within(60))
        {
            Assert.Equal(hex, hex.Parent.Child(hex.Petal));
            for (int petal = 0; petal < 7; petal++) Assert.Equal(hex, hex.Child(petal).Parent);
        }
    }

    [Theory, MemberData(nameof(Sizes))]
    public void The_sphere_is_covered_exactly_once(int size)
    {
        var globe = new Globe(size);
        for (int level = 1; level <= 3; level++)
        {
            var all = globe.AllAt(level).Select(h => h.Cell).ToHashSet();
            Assert.Equal(globe.CountAt(level), all.Count);
            Assert.Equal(globe.CountAt(level), globe.AllAt(level).LongCount());
            Assert.Equal(12, all.Count(globe.IsPentagon));
            foreach (GlobeCell cell in all)
            {
                var around = globe.Neighbors(cell).ToList();
                Assert.Equal(globe.IsPentagon(cell) ? 5 : 6, around.Count);
                Assert.All(around, n => Assert.True(all.Contains(n) && n != cell && globe.Neighbors(n).Contains(cell)));
                // Neighbours are really next door, including across the joins between faces.
                Assert.All(around, n => Assert.True(Pathfinder.Angle(globe.Position(cell), globe.Position(n)) <= globe.WidestStep(level)));
            }
        }
    }

    [Theory, MemberData(nameof(Sizes))]
    public void Parents_children_addresses_and_positions_agree(int size)
    {
        var globe = new Globe(size);
        foreach (var (address, cell) in globe.AllAt(3))
        {
            Assert.Equal(cell, globe.Find(address));
            Assert.Equal(address, globe.AddressOf(cell));
            Assert.Equal(cell, globe.At(3, globe.Position(cell)));
            Assert.Equal(globe.IsPentagon(cell) ? 6 : 7, globe.Children(cell).Count);
            Assert.All(globe.Children(cell), c => Assert.Equal(cell, globe.Parent(c.Cell)));
        }
    }

    [Fact]
    public void The_hex_at_a_spot_is_the_nearest_one()
    {
        // Faces are flat, so a spot very close to a border can go either way. It must never be further off than that.
        var globe = new Globe(2);
        var random = new Random(1);
        var all = globe.AllAt(2).Select(h => globe.Position(h.Cell)).ToList();
        for (int i = 0; i < 2000; i++)
        {
            var spot = Vector3.Normalize(new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f));
            double chosen = Pathfinder.Angle(spot, globe.Position(globe.At(2, spot)));
            Assert.True(chosen < all.Min(p => Pathfinder.Angle(spot, p)) + globe.WidestStep(2) * 0.2);
        }
    }

    [Fact]
    public void The_poles_are_where_they_should_be()
    {
        var globe = new Globe(2);
        Assert.Equal(1, globe.Position(globe.Find(At("0"))!.Value).Y, 5);
        Assert.Equal(At("0"), globe.AddressOf(globe.At(1, Vector3.UnitY)));
    }

    [Fact]
    public void Pentagons_have_one_missing_petal()
    {
        var globe = new Globe(2);
        Assert.Single(Enumerable.Range(0, 7), petal => globe.Find(At($"0-{petal}")) == null);
        Assert.Null(globe.Find(At("42")));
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
        world.Globe.Descendants(At(address), world.Globe.Find(At(address))!.Value, depth).Select(d => d.Address);

    [Fact]
    public void Same_seed_same_world_and_different_seed_different_world()
    {
        static List<Land> Lands(int seed)
        {
            var world = new HexWorld { Seed = seed };
            return world.Globe.AllAt(4).Select(h => world.TerrainAt(h.Address).Land).ToList();
        }
        Assert.Equal(Lands(1), Lands(1));
        Assert.NotEqual(Lands(1), Lands(2));
    }

    [Fact]
    public void Land_follows_the_Unity_weights()
    {
        var world = new HexWorld();
        for (int root = 0; root < world.Globe.CountAt(1); root++)
            world.Edits[root.ToString()] = new HexEdit { Biome = Biome.Mountain, Altitude = Altitude.High, HighLow = HighLow.High };
        var all = world.Globe.AllAt(4).Select(h => world.TerrainAt(h.Address).Land).ToList();
        Assert.InRange(all.Count(l => l == Land.Peak) / (double)all.Count, 0.09, 0.11);
        Assert.InRange(all.Count(l => l == Land.Mountain) / (double)all.Count, 0.28, 0.32);
    }

    [Fact]
    public void Biomes_and_altitudes_are_rolled_about_equally_often()
    {
        var world = new HexWorld { Size = 10, Seed = 5 };
        var all = world.Globe.AllAt(2).Select(h => world.TerrainAt(h.Address)).ToList();
        Assert.All(Enum.GetValues<Biome>(), b => Assert.InRange(all.Count(t => t.Biome == b) / (double)all.Count, 0.2, 0.3));
        Assert.All(Enum.GetValues<Altitude>(), h => Assert.InRange(all.Count(t => t.Altitude == h) / (double)all.Count, 0.31, 0.36));
    }

    [Fact]
    public void Edits_reach_everything_inside_and_the_deepest_wins()
    {
        var world = new HexWorld { Levels = 6 };
        world.Edits["8"] = new HexEdit { Biome = Biome.Water };
        world.Edits["8-2"] = new HexEdit { Land = Land.Peak };
        world.Edits["8-21"] = new HexEdit { Biome = Biome.Desert };
        Assert.All(Inside(world, "8-1", 2), a => Assert.True(world.TerrainAt(a).Land <= Land.ShallowWater));
        Assert.All(Inside(world, "8-20", 2), a => Assert.Equal(Land.Peak, world.TerrainAt(a).Land));
        Assert.All(Inside(world, "8-21", 2), a => Assert.True(world.TerrainAt(a).Land is Land.Sand or Land.Dunes));
        Assert.Equal(world.TerrainAt(At("5-123")).Land, world.TerrainAt(At("5-12345")).Land);
    }

    [Fact]
    public void Paths_are_connected_stay_dry_and_can_go_right_round()
    {
        var world = new HexWorld();
        Globe globe = world.Globe;
        for (int root = 0; root < 42; root++) world.Edits[root.ToString()] = new HexEdit { Land = Land.Land };
        HexAddress north = At("0-00"), south = globe.AddressOf(globe.At(3, -Vector3.UnitY));
        HexPath direct = Pathfinder.Find(world, north, south, Travel.Walk)!;
        Assert.Equal(direct.Cost, direct.Steps.Count - 1);

        // Flood something on the way and it has to go round.
        int flooded = direct.Steps[direct.Steps.Count / 2].Root;
        world.Edits[flooded.ToString()] = new HexEdit { Land = Land.DeepWater };
        HexPath dry = Pathfinder.Find(world, north, south, Travel.Walk)!;
        Assert.DoesNotContain(dry.Steps, s => s.Root == flooded);
        Assert.True(dry.Cost >= direct.Cost);
        Assert.All(dry.Steps.Zip(dry.Steps.Skip(1)), p => Assert.Contains(globe.Find(p.Second)!.Value, globe.Neighbors(globe.Find(p.First)!.Value)));
    }

    [Fact]
    public void Routes_are_the_cheapest_possible()
    {
        // Compare against a search with no shortcuts.
        var world = new HexWorld { Seed = 3 };
        Globe globe = world.Globe;
        GlobeCell start = globe.Find(At("8-00"))!.Value;
        var cost = new Dictionary<GlobeCell, int> { [start] = 0 };
        var queue = new PriorityQueue<GlobeCell, int>();
        queue.Enqueue(start, 0);
        while (queue.TryDequeue(out GlobeCell here, out int spent))
        {
            if (spent > cost[here]) continue;
            foreach (GlobeCell next in globe.Neighbors(here))
                if (Pathfinder.CostToEnter(world.TerrainAt(next).Land, Travel.Walk) is { } step && spent + step < cost.GetValueOrDefault(next, int.MaxValue))
                    queue.Enqueue(next, cost[next] = spent + step);
        }
        foreach (string end in new[] { "20-00", "41-00", "15-33", "30-15", "3-21" })
        {
            GlobeCell goal = globe.Find(At(end))!.Value;
            Assert.Equal(cost.TryGetValue(goal, out int c) ? c : null, Pathfinder.Find(world, At("8-00"), At(end), Travel.Walk)?.Cost);
        }
    }

    [Fact]
    public void An_island_cannot_be_walked_off()
    {
        var world = new HexWorld();
        for (int root = 0; root < 42; root++) world.Edits[root.ToString()] = new HexEdit { Land = Land.Land };
        foreach (GlobeCell next in world.Globe.Neighbors(world.Globe.Find(At("0"))!.Value))
            world.Edits[world.Globe.AddressOf(next).ToString()] = new HexEdit { Land = Land.DeepWater };
        Assert.Null(Pathfinder.Find(world, At("0-00"), world.Globe.AddressOf(world.Globe.At(3, -Vector3.UnitY)), Travel.Walk));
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
        foreach (string a in new[] { "0", "0-1", "41-00", "16-666" }) Run("look", a);
        Assert.StartsWith("0  level 1", Run("at", "90", "0", "--level", "1"));
        Run("at", "-30", "-120");
        Run("map");
        Run("map", "--level", "1", "--show", "region");
        foreach (string show in new[] { "land", "id", "region" }) Run("map", "0-00", "--radius", "4", "--show", show);
        Assert.Equal(42, Run("list").Trim().Split('\n').Length);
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
    public void Flat_worlds_from_before_open_as_planets()
    {
        File.WriteAllText(World, """{ "Seed": 42, "Radius": 3, "Levels": 4, "Edits": { "4-000": { "Name": "Greenhollow" } } }""");
        Assert.Contains("Greenhollow", Run("look", "4-000"));
    }

    [Fact]
    public void Mistakes_get_a_message_and_change_nothing()
    {
        Assert.Throws<UsageException>(() => Run("info"));
        Run("new", "--seed", "7");
        string saved = File.ReadAllText(World);
        Assert.Throws<UsageException>(() => Run("new"));
        Assert.Throws<UsageException>(() => Run("look", "999"));
        Assert.Throws<UsageException>(() => Run("look", "0-0000"));
        Assert.Throws<UsageException>(() => Run("at", "95", "0"));
        Assert.Throws<UsageException>(() => Run("set", "0", "land=Lava"));
        Assert.Throws<UsageException>(() => Run("set", "0", "land=3"));
        Assert.Throws<UsageException>(() => Run("map", "0", "--wat", "1"));
        Assert.Throws<UsageException>(() => Run("path", "0", "0-1"));
        Assert.Equal(saved, File.ReadAllText(World));
    }
}
