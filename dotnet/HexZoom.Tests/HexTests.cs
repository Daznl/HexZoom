using System.Numerics;
using HexZoom.Cli;

namespace HexZoom.Tests;

public class GeometryTests
{
    [Fact]
    public void Every_hex_belongs_to_exactly_one_flower()
    {
        foreach (Hex hex in default(Hex).Within(60))
        {
            Assert.Equal(hex, hex.Parent.Child(hex.Petal));
            for (int petal = 0; petal < 7; petal++) Assert.Equal(hex, hex.Child(petal).Parent);
        }
    }

    [Fact]
    public void All_four_levels_have_no_overlaps()
    {
        var world = new HexWorld { Radius = 5 };
        for (int level = 1; level <= 4; level++)
            Assert.Equal(world.CountAt(level), world.AllAt(level).Select(a => a.Hex).Distinct().LongCount());
    }

    [Fact]
    public void Positions_match_the_Unity_project()
    {
        // ApplyHexTransform and GetHexPosition in CreateHexagonMap.cs, written out independently of Hex.
        static Complex Unit(int side) => Complex.FromPolarCoordinates(1, side * Math.PI / 3);
        Complex zoom = Complex.FromPolarCoordinates(5.29 / 2, 19.11 * Math.PI / 180);
        Complex Unity(HexAddress a)
        {
            if (a.Level > 1)
            {
                int petal = a.Petals[^1] - '0';
                return Unity(a.Parent!) * zoom + (petal == 0 ? 0 : Unit(petal - 1));
            }
            if (a.Root == 0) return 0;
            int ring = 1;
            while (3 * ring * (ring + 1) < a.Root) ring++;
            int position = a.Root - 1 - 3 * ring * (ring - 1), side = position / ring, i = position % ring;
            return (ring - i) * Unit(side) + i * Unit(side + 1);
        }

        for (int level = 1; level <= 4; level++)
            foreach (HexAddress a in new HexWorld { Radius = 3 }.AllAt(level))
                Assert.True(Complex.Abs(Unity(a) - a.Hex.Position) < 0.1, $"{a} is out of place");
    }

    [Fact]
    public void Hex_at_a_position_is_the_hex_there() =>
        Assert.All(default(Hex).Within(20), h => Assert.Equal(h, Hex.At(h.Position + new Complex(0.3, -0.2))));

    [Fact]
    public void Addresses_survive_a_round_trip()
    {
        foreach (HexAddress a in new HexWorld { Radius = 2 }.AllAt(4))
        {
            Assert.True(HexAddress.TryParse(a.ToString(), out var parsed));
            Assert.Equal(a, parsed);
            Assert.Equal(a, HexAddress.Of(a.Hex, a.Level));
        }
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

    [Fact]
    public void Same_seed_same_world_and_different_seed_different_world()
    {
        static List<Land> Lands(int seed)
        {
            var world = new HexWorld { Seed = seed, Radius = 2 };
            return world.AllAt(4).Select(a => world.TerrainAt(a).Land).ToList();
        }
        Assert.Equal(Lands(1), Lands(1));
        Assert.NotEqual(Lands(1), Lands(2));
    }

    [Fact]
    public void Land_follows_the_Unity_weights()
    {
        var world = new HexWorld { Radius = 5 };
        for (int root = 0; root < world.CountAt(1); root++)
            world.Edits[root.ToString()] = new HexEdit { Biome = Biome.Mountain, Altitude = Altitude.High, HighLow = HighLow.High };
        var all = world.AllAt(4).Select(a => world.TerrainAt(a).Land).ToList();
        Assert.InRange(all.Count(l => l == Land.Peak) / (double)all.Count, 0.09, 0.11);
        Assert.InRange(all.Count(l => l == Land.Mountain) / (double)all.Count, 0.28, 0.32);
    }

    [Fact]
    public void Biomes_and_altitudes_are_rolled_about_equally_often()
    {
        var world = new HexWorld { Radius = 20, Seed = 5 };
        var all = world.AllAt(2).Select(world.TerrainAt).ToList();
        Assert.All(Enum.GetValues<Biome>(), b => Assert.InRange(all.Count(t => t.Biome == b) / (double)all.Count, 0.21, 0.29));
        Assert.All(Enum.GetValues<Altitude>(), h => Assert.InRange(all.Count(t => t.Altitude == h) / (double)all.Count, 0.31, 0.36));
    }

    [Fact]
    public void Edits_reach_everything_inside_and_the_deepest_wins()
    {
        var world = new HexWorld { Levels = 6 };
        world.Edits["3"] = new HexEdit { Biome = Biome.Water };
        world.Edits["3-2"] = new HexEdit { Land = Land.Peak };
        world.Edits["3-21"] = new HexEdit { Biome = Biome.Desert };
        Assert.All(At("3-1").Descendants(2), a => Assert.True(world.TerrainAt(a).Land <= Land.ShallowWater));
        Assert.All(At("3-20").Descendants(2), a => Assert.Equal(Land.Peak, world.TerrainAt(a).Land));
        Assert.All(At("3-21").Descendants(2), a => Assert.True(world.TerrainAt(a).Land is Land.Sand or Land.Dunes));
        Assert.Equal(world.TerrainAt(At("5-123")).Land, world.TerrainAt(At("5-12345")).Land);
    }

    [Fact]
    public void Paths_are_connected_and_stay_dry()
    {
        var world = new HexWorld { Radius = 2 };
        for (int root = 0; root < 19; root++) world.Edits[root.ToString()] = new HexEdit { Land = Land.Land };
        world.Edits["0"] = new HexEdit { Land = Land.DeepWater };
        HexPath path = Pathfinder.Find(world, At("1-00"), At("4-00"), Travel.Walk)!;
        Assert.All(path.Steps.Zip(path.Steps.Skip(1)), p => Assert.Equal(1, p.First.Hex.DistanceTo(p.Second.Hex)));
        Assert.DoesNotContain(path.Steps, s => s.Root == 0);
        Assert.Equal(path.Steps.Count - 1, path.Cost);
        Assert.Equal(At("1-00").Hex.DistanceTo(At("4-00").Hex), Pathfinder.Find(world, At("1-00"), At("4-00"), Travel.Fly)!.Cost);
    }

    [Fact]
    public void An_island_cannot_be_walked_off()
    {
        var world = new HexWorld { Radius = 2 };
        for (int root = 0; root < 19; root++)
            world.Edits[root.ToString()] = new HexEdit { Land = root is >= 1 and <= 6 ? Land.DeepWater : Land.Land };
        Assert.Null(Pathfinder.Find(world, At("0-00"), At("12-00"), Travel.Walk));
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
        string before = Run("look", "8-364");
        Run("set", "8-364", "land=Peak", "name=Watchtower", "note=Seen from afar");
        Assert.Contains("\"Watchtower\"", Run("look", "8-364"));
        Assert.Contains("Terrain: Peak", Run("look", "8-364"));
        Assert.Contains("8-364", Run("find", "watch"));
        Run("set", "8-364", "name=", "note=");
        Assert.DoesNotContain("Watchtower", Run("info"));
        Run("clear", "8-364");
        Assert.Equal(before, Run("look", "8-364"));
    }

    [Fact]
    public void Every_command_works_on_a_fresh_world()
    {
        Run("new", "--seed", "7", "--radius", "2");
        Run("info");
        foreach (string a in new[] { "0", "0-1", "18-66", "18-666" }) Run("look", a);
        Run("map");
        Run("map", "--depth", "2", "--show", "region");
        Run("map", "3-11", "--radius", "4", "--show", "id");
        Run("find", "Water");
        Run("path", "0-000", "0-000");
        Run("path", "0-000", "18-666", "--by", "fly");
        string png = Path.Combine(_folder, "a.png");
        Run("render", "--out", png, "--size", "64");
        Assert.Equal(0x89, File.ReadAllBytes(png)[0]);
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
        Assert.Throws<UsageException>(() => Run("set", "0", "land=Lava"));
        Assert.Throws<UsageException>(() => Run("set", "0", "land=3"));
        Assert.Throws<UsageException>(() => Run("map", "0", "--wat", "1"));
        Assert.Throws<UsageException>(() => Run("path", "0", "0-1"));
        Assert.Equal(saved, File.ReadAllText(World));
    }
}
