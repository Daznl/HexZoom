using System.Globalization;
using System.Numerics;
using System.Text;

namespace HexZoom.Cli;

public static class Program
{
    private const string Help = """
        hexzoom - a hex planet you can zoom into. Every hex opens into 7 smaller ones.

        ADDRESSES
          9        hex number 9 on level 1 (0 is the middle, and numbers spiral outwards)
          9-364    inside hex 9, petal 3, then petal 6, then petal 4: a level 4 hex
          Petal 0 is the middle one.

        COMMANDS
          new   [--radius 30] [--levels 4] [--seed N] [--force]   make a planet
          info                                  its size, and every edit made to it
          look  <address>                       terrain, neighbours, parent and what's inside
          at    <east> <north> [--level 4]      look at whatever is that many level 1 hexes from the middle
          map   [--level 2] [--show land|id|region]       text map of the planet
          map   <address> [--radius 5] [--show land|id|region]   text map around a hex
          list  [--level 1]                     every hex: how far east and north, land, height, river sides, flow, shore, resource
          compare                               count the land and climate beside the real Earth's figures
          find  <land|biome|resource|name> [--near address] [--level N] [--limit 5]
          path  <from> <to> [--by walk|sail|fly]
          set   <address> key=value ...         keys: biome altitude highlow land name note ("key=" clears one)
          clear <address>                       remove every edit on that hex
          render --out map.png [--level N] [--size 1200] [--show land|height|warmth|rain|waves]    the whole planet, laid out flat
          render <address> --out map.png [--level N] [--radius N]               the ball, or N hexes around an address

        Opposite edges of the map are joined, so going far enough any way brings you back.
        The planet is --world FILE, or $HEXZOOM_WORLD, or world.json in this folder.
        Terrain edits apply to everything inside the hex, and the deepest edit wins.
        """;

    private const int MaxSearched = 1_000_000;

    private static readonly Dictionary<string, (string[] Options, int Min, int Max)> Commands = new()
    {
        ["new"] = (["radius", "levels", "seed", "force"], 0, 0),
        ["info"] = ([], 0, 0),
        ["look"] = ([], 1, 1),
        ["at"] = (["level"], 2, 2),
        ["map"] = (["radius", "level", "show"], 0, 1),
        ["list"] = (["level"], 0, 0),
        ["find"] = (["near", "level", "limit"], 1, 1),
        ["path"] = (["by"], 2, 2),
        ["set"] = ([], 2, 20),
        ["clear"] = ([], 1, 1),
        ["compare"] = (["earth"], 0, 0),
        ["render"] = (["out", "level", "radius", "size", "show"], 0, 1),
    };

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            Console.WriteLine(Run(args).TrimEnd());
            return 0;
        }
        catch (Exception e) when (e is UsageException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"hexzoom: {e.Message}");
            return 1;
        }
    }

    public static string Run(params string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h") return Help;
        if (!Commands.TryGetValue(args[0], out var rule)) throw new UsageException($"Unknown command '{args[0]}'. Try: hexzoom help");

        var given = new List<string>();
        var options = new Dictionary<string, string>();
        for (int i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) { given.Add(args[i]); continue; }
            string key = args[i][2..];
            if (key != "world" && !rule.Options.Contains(key)) throw new UsageException($"'{args[0]}' has no option --{key}.");
            if (key == "force") options[key] = "";
            else if (i + 1 < args.Length) options[key] = args[++i];
            else throw new UsageException($"--{key} needs a value.");
        }
        if (given.Count < rule.Min || given.Count > rule.Max) throw new UsageException($"Wrong number of arguments for '{args[0]}'. Try: hexzoom help");

        string file = options.GetValueOrDefault("world") ?? Environment.GetEnvironmentVariable("HEXZOOM_WORLD") ?? "world.json";
        if (args[0] == "new") return New(file, options);
        if (args[0] == "compare" && options.TryGetValue("earth", out string? earth)) return CountEarth(earth);

        HexWorld world = WorldFile.Load(file);
        return args[0] switch
        {
            "info" => Info(world),
            "look" => Look(world, Address(world, given[0])),
            "at" => Look(world, At(world, given[0], given[1], options)),
            "map" => given.Count == 1 ? MapAround(world, Address(world, given[0]), options) : MapPlanet(world, options),
            "compare" => Census.Of(world.Map).Compare(),
            "list" => List(world, options),
            "find" => Find(world, given[0], options),
            "path" => FindPath(world, Address(world, given[0]), Address(world, given[1]), options),
            "set" => Set(world, file, Address(world, given[0]), given.Skip(1)),
            "clear" => Clear(world, file, Address(world, given[0])),
            _ => Render(world, given.Count == 1 ? Address(world, given[0]) : null, options),
        };
    }

    private static string New(string file, Dictionary<string, string> options)
    {
        if (File.Exists(file) && !options.ContainsKey("force"))
            throw new UsageException($"{file} already exists. Add --force to replace it.");
        var world = new HexWorld
        {
            Radius = Number(options, "radius", HexWorld.NewRadius, 1, HexWorld.MaxRadius),
            Levels = Number(options, "levels", 4, 1, HexWorld.MaxLevels),
            Seed = Number(options, "seed", Random.Shared.Next(1_000_000), 0, int.MaxValue),
        };
        WorldFile.Save(world, file);
        return $"Created {Path.GetFullPath(file)}\n{Info(world)}";
    }

    private static string Info(HexWorld world)
    {
        var text = new StringBuilder($"Seed {world.Seed}, radius {world.Radius}, {world.Levels} levels\n");
        for (int level = 1; level <= world.Levels; level++) text.AppendLine($"  Level {level}: {world.Planet.CountAt(level):N0} hexes");
        WorldMap map = world.Map;
        int sim = WorldMap.SimLevel, count = map.Lands[sim].Length;
        string[] winds = ["east", "north-east", "north-west", "west", "south-west", "south-east"];
        int land = map.Waters[sim].Count(w => w is WaterKind.None or WaterKind.DryLake);
        text.AppendLine($"  Sea filled to cover {map.WaterShare}% of the rock: {land * 100 / count}% of level {sim} is land. The wind blows mostly {winds[map.Wind]}wards (on level 2's grid).");
        int[] heights = map.Heights[sim].Where((h, c) => map.Waters[sim][c] == WaterKind.None).OrderBy(h => h).ToArray();
        if (heights.Length > 0)
            text.AppendLine($"  Land heights: half below {heights[heights.Length / 2]:N0} m, a tenth above {heights[heights.Length * 9 / 10]:N0} m, highest {heights[^1]:N0} m. Deepest sea {map.Heights[sim].Min():N0} m.");
        int[] warm = map.Temperatures[sim].Where((t, c) => map.Waters[sim][c] == WaterKind.Ocean).OrderBy(t => t).ToArray();
        int[] landWarm = map.Temperatures[sim].Where((t, c) => map.Waters[sim][c] == WaterKind.None).OrderBy(t => t).ToArray();
        if (warm.Length > 0 && landWarm.Length > 0)
            text.AppendLine($"  Sea surface from {warm[0] / 10.0:0.0} C to {warm[^1] / 10.0:0.0} C. On land, a tenth is below {landWarm[landWarm.Length / 10] / 10.0:0.0} C, half below {landWarm[landWarm.Length / 2] / 10.0:0.0} C.");
        int rivers = Enumerable.Range(0, count).Count(c => map.Rivers[sim][c] != 0 && map.Waters[sim][c] != WaterKind.Ocean);
        text.AppendLine($"  {map.OpenLakes} lakes that overflow, {map.SaltLakes} salt lakes or dry basins ({map.Waters[sim].Count(w => w == WaterKind.Lake):N0} level {sim} hexes of lake), {rivers:N0} with a river");
        text.AppendLine($"  Land on level {sim}: {string.Join(", ", map.Lands[sim].GroupBy(l => l).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))}");
        text.AppendLine($"  Resources: {string.Join(", ", map.Resources[sim].Where(r => r != Resource.None).GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))}");
        PlanetCell MiddleOf(Zone zone) => world.Planet.Find(new HexAddress(zone.Middle))!.Value;
        text.AppendLine($"  Climate zones, each 7 level 1 hexes at the middle of a landmass: {string.Join(", ", map.Zones.Select(z => $"{z.Climate} {z.Middle}"))}");
        if (map.Zones.Count > 1)
            text.AppendLine($"    The closest two middles are {map.Zones.Min(a => map.Zones.Where(b => b != a).Min(b => world.Planet.Distance(MiddleOf(a), MiddleOf(b))))} level 1 hexes apart.");
        text.AppendLine($"  {map.Plates.Count} plates (drifting toward, in 30 degree steps anticlockwise from east, and speed):");
        foreach (Plate plate in map.Plates)
            text.AppendLine($"    Plate {plate.Id}: {plate.Size:N0} level {sim} hexes, {plate.Continental * 100 / Math.Max(1, plate.Size)}% continent, heading {plate.Heading * 30} at {plate.Speed}");
        foreach (var (address, edit) in world.Edits) text.AppendLine($"  {address}  {Describe(edit)}");
        return text.ToString();
    }

    /// <summary>
    /// Puts the real Earth, cut into hexes by dotnet/earth/earth.py, through the generator's land rules and counts it. Each line is a
    /// hex: 1 for sea or 0, height, temperature (tenths of a degree), rain, 6 neighbours' line numbers from 0, and 1 if it has a river. The lands
    /// go to FILE.lands, for the script to draw.
    /// </summary>
    private static string CountEarth(string file)
    {
        int[][] rows = File.ReadLines(file).Select(line => line.Split('\t').Select(int.Parse).ToArray()).ToArray();
        int[] neighbours = rows.SelectMany(r => r.Skip(4).Take(6)).ToArray();
        Land[] lands = WorldMap.LandsFrom(rows.Select(r => r[0] == 1).ToArray(), rows.Select(r => r[1]).ToArray(),
            rows.Select(r => r[2]).ToArray(), rows.Select(r => r[3]).ToArray(), neighbours);
        File.WriteAllLines(file + ".lands", lands.Select(l => ((int)l).ToString()));
        var census = new Census(lands, neighbours, rows.Select(r => r[2]).ToArray(), rows.Select(r => r[3]).ToArray(),
            rows.Select(r => r[1]).ToArray(), rows.Select(r => r[10] == 1).ToArray());
        return census.Compare() + "\nFor Census.Earth: " + string.Join(", ", census.Figures().Select(f => f.Value.ToString("0.0", CultureInfo.InvariantCulture)));
    }

    private static string Look(HexWorld world, HexAddress at)
    {
        Planet planet = world.Planet;
        PlanetCell cell = planet.Find(at)!.Value;
        Terrain terrain = world.TerrainAt(at);
        var text = new StringBuilder($"{at}{Name(world, at)}  level {at.Level}, {Where(planet.Position(cell))}\n");
        text.Append($"Terrain: {terrain.Land} ({terrain.Biome} biome");
        if (terrain.Altitude != null) text.Append($", {terrain.Altitude} altitude");
        if (terrain.HighLow != null) text.Append($", {terrain.HighLow} ground");
        text.AppendLine(")");
        Ground ground = world.GroundAt(at);
        text.AppendLine(Describe(ground, at.Level, cell, planet));
        if (world.EditAt(at) is { } edit) text.AppendLine($"Edit: {Describe(edit)}");

        for (HexAddress? up = at.Parent; up != null; up = up.Parent)
            text.AppendLine($"Inside: {up}{Name(world, up)}  {world.TerrainAt(up).Land}");

        text.AppendLine("Neighbours:");
        foreach (PlanetCell next in planet.Neighbors(cell).OrderBy(n => Heading(world, cell, n)))
        {
            HexAddress address = planet.AddressOf(next);
            string border = address.Parent is { } p && !p.Equals(at.Parent) ? $"  (in {p})" : "";
            text.AppendLine($"  {Compass(world, cell, next),-10}  {address}{Name(world, address)}  {world.TerrainAt(address).Land}{border}");
        }

        if (at.Level < world.Levels)
        {
            text.AppendLine("Contains:");
            for (int petal = 0; petal < 7; petal++)
            {
                PlanetCell child = planet.Child(cell, petal);
                HexAddress address = at.Child(petal);
                string side = petal == 0 ? "middle" : Compass(world, planet.Child(cell, 0), child);
                text.AppendLine($"  {side,-10}  {address}{Name(world, address)}  {world.TerrainAt(address).Land}");
            }
            int detail = Math.Min(world.Levels, Math.Max(4, at.Level + 1));
            var mix = planet.Descendants(at, detail - at.Level).GroupBy(d => world.TerrainAt(d.Address).Land).OrderByDescending(g => g.Count());
            text.AppendLine($"Up close (level {detail}): {string.Join(", ", mix.Select(g => $"{g.Key} {g.Count()}"))}");
        }
        return text.ToString();
    }

    private static string MapPlanet(HexWorld world, Dictionary<string, string> options)
    {
        if (options.ContainsKey("radius")) throw new UsageException("--radius needs an address.");
        int level = Number(options, "level", Math.Min(world.Planet.CountAt(2) > 5000 ? 1 : 2, world.Levels), 1, world.Levels);
        if (world.Planet.CountAt(level) > 5000) throw new UsageException($"Level {level} has {world.Planet.CountAt(level):N0} hexes, too many to read as text. Use a lower --level, or render.");
        return DrawText(world, level, null, world.Planet.AllAt(level).Select(h => (h.Cell.Hex, h.Cell)), options);
    }

    private static string MapAround(HexWorld world, HexAddress at, Dictionary<string, string> options)
    {
        if (options.ContainsKey("level")) throw new UsageException("--level is for the whole planet. A map around an address uses that address's level.");
        PlanetCell middle = world.Planet.Find(at)!.Value;
        int radius = Number(options, "radius", 5, 0, 30);
        return DrawText(world, at.Level, middle, middle.Hex.Within(radius).Select(h => (h, world.Planet.Wrap(at.Level, h))), options);
    }

    private static string DrawText(HexWorld world, int level, PlanetCell? middle, IEnumerable<(Hex Spot, PlanetCell Cell)> cells, Dictionary<string, string> options)
    {
        string show = options.GetValueOrDefault("show", "land");
        if (show is not ("land" or "id" or "region")) throw new UsageException("--show must be land, id or region.");

        // Each level's grid is turned from the last, but looks the same turned by 60 degrees.
        // So turn it until north is as near to up as it can be.
        double turn = (level - 1) * new Hex(2, 1).Position.Phase * 180 / Math.PI;
        int turns = (int)Math.Round(turn / 60);
        double tilt = turn - turns * 60; // how far anticlockwise north is from up

        var labels = new Dictionary<Hex, string>();
        var regions = new Dictionary<HexAddress, char>();
        var lands = new SortedSet<Land>();
        var places = new HashSet<HexAddress>();
        foreach (var (at, cell) in cells)
        {
            HexAddress address = world.Planet.AddressOf(cell);
            string label;
            if (show == "id") label = address.ToString();
            else if (show == "region") label = Letter(regions, address.Parent ?? address).ToString();
            else
            {
                Land land = world.TerrainAt(address).Land;
                lands.Add(land);
                label = TextMap.Glyphs[land].ToString();
            }
            bool named = world.EditAt(address)?.Name != null;
            if (named) places.Add(address);
            Hex spot = at;
            for (int i = 0; i < turns; i++) spot = new Hex(spot.Q + spot.R, -spot.Q); // 60 degrees clockwise
            labels[spot] = cell == middle ? $"[{label}]" : named ? $"({label})" : label;
        }

        var text = new StringBuilder($"Level {level}. North is {(Math.Abs(tilt) < 0.5 ? "up" : $"{Math.Abs(tilt):0} degrees {(tilt > 0 ? "left" : "right")} of up")}. [x] is the hex asked for, (x) is a named place.\n\n");
        text.AppendLine(TextMap.Draw(labels));
        if (show == "land") text.AppendLine(string.Join("  ", lands.Select(l => $"{TextMap.Glyphs[l]} {l}")));
        if (show == "region") text.AppendLine(string.Join("  ", regions.Take(Letters.Length).Select(r => $"{r.Value}={r.Key}")));
        foreach (HexAddress place in places) text.AppendLine($"{place}{Name(world, place)}");
        return text.ToString();
    }

    private static string List(HexWorld world, Dictionary<string, string> options)
    {
        int level = Number(options, "level", 1, 1, world.Levels);
        CheckSearchable(world, level);
        var text = new StringBuilder();
        Land[] lands = world.LandsOn(level);
        foreach (var (address, cell) in world.Planet.AllAt(level))
        {
            Complex spot = world.Planet.Position(cell);
            Ground ground = world.GroundAt(level, world.Planet.NumberOf(cell), lands[world.Planet.NumberOf(cell)]);
            int river = ground.RiverSides == 0 ? 0 : ground.RiverSides | ground.RiverSize << 6;
            text.AppendLine($"{address}\t{spot.Real:0.000}\t{spot.Imaginary:0.000}\t{lands[world.Planet.NumberOf(cell)]}\t{ground.Surface}\t{river}\t{(river == 0 ? 0 : world.Map.FlowAt(level, world.Planet.NumberOf(cell)))}\t{ground.Shore}\t{ground.Resource}{Name(world, address)}");
        }
        return text.ToString();
    }

    private static string Find(HexWorld world, string what, Dictionary<string, string> options)
    {
        HexAddress near = Address(world, options.GetValueOrDefault("near", "0"));
        int limit = Number(options, "limit", 5, 1, 1000);
        bool isLand = Word<Land>(what, out var land), isBiome = Word<Biome>(what, out var biome);
        bool isResource = Word<Resource>(what, out var resource) && resource != Resource.None;

        if (!isLand && !isBiome && !isResource)
        {
            var places = world.Edits.Where(e => e.Value.Name?.Contains(what, StringComparison.OrdinalIgnoreCase) == true).ToList();
            if (places.Count == 0) throw new UsageException($"'{what}' isn't a land type, a biome, a resource or a named place.");
            return string.Join('\n', places.Select(p => $"{p.Key}  {Describe(p.Value)}"));
        }

        int level = Number(options, "level", options.ContainsKey("near") ? near.Level : Math.Min(4, world.Levels), 1, world.Levels);
        CheckSearchable(world, level);
        HexAddress centre = near;
        while (centre.Level < level) centre = centre.Child(0);
        centre = centre.AncestorAt(level);
        PlanetCell from = world.Planet.Find(centre)!.Value;

        // "Water" and "Mountain" are both a land and a biome. The land is the more exact answer.
        Land[] lands = world.LandsOn(level);
        Land LandOf(PlanetCell cell) => lands[world.Planet.NumberOf(cell)];
        var found = world.Planet.AllAt(level)
            .Where(h => isLand ? LandOf(h.Cell) == land
                : isResource ? world.Map.GroundAt(level, world.Planet.NumberOf(h.Cell)).Resource == resource
                : world.BiomeAt(h.Address) == biome)
            .OrderBy(h => world.Planet.Distance(from, h.Cell)).ToList();
        if (found.Count == 0) return $"No {what} on level {level}.";
        return $"{found.Count:N0} on level {level}. Nearest to {centre}:\n" + string.Join('\n', found.Take(limit)
            .Select(h => $"  {h.Address}{Name(world, h.Address)}  {LandOf(h.Cell)}, {Away(world, from, h.Cell)}"));
    }

    private static string FindPath(HexWorld world, HexAddress from, HexAddress to, Dictionary<string, string> options)
    {
        if (from.Level != to.Level) throw new UsageException($"{from} is level {from.Level} but {to} is level {to.Level}. Both ends must be on the same level.");
        if (!Word<Travel>(options.GetValueOrDefault("by", "walk"), out var travel)) throw new UsageException("--by must be walk, sail or fly.");
        HexPath? path = Pathfinder.Find(world, from, to, travel);
        if (path == null) return $"There's no way to {travel.ToString().ToLowerInvariant()} from {from} to {to}.";

        var cells = path.Steps.Select(s => world.Planet.Find(s)!.Value).ToList();
        var text = new StringBuilder($"{path.Steps.Count - 1} steps, cost {path.Cost}. {to} is {Away(world, cells[0], cells[^1])} in a straight line.\n");
        var moves = cells.Zip(cells.Skip(1), (a, b) => Compass(world, a, b)).ToList();
        var runs = new List<string>();
        for (int i = 0, n; i < moves.Count; i += n)
        {
            n = moves.Skip(i).TakeWhile(m => m == moves[i]).Count();
            runs.Add(n == 1 ? $"{moves[i]}" : $"{moves[i]} x{n}");
        }
        if (runs.Count > 0) text.AppendLine($"Moves: {string.Join(", ", runs)}");
        foreach (HexAddress step in path.Steps) text.AppendLine($"  {step}{Name(world, step)}  {world.TerrainAt(step).Land}");
        return text.ToString();
    }

    private static string Set(HexWorld world, string file, HexAddress at, IEnumerable<string> changes)
    {
        HexEdit edit = world.EditAt(at) ?? new HexEdit();
        foreach (string change in changes)
        {
            string[] parts = change.Split('=', 2);
            if (parts.Length != 2) throw new UsageException($"'{change}' should look like key=value.");
            string? value = parts[1].Trim() is { Length: > 0 } v ? v : null;
            switch (parts[0].ToLowerInvariant())
            {
                case "name": edit.Name = value; break;
                case "note": edit.Note = value; break;
                case "biome": edit.Biome = Choice<Biome>(value); break;
                case "altitude": edit.Altitude = Choice<Altitude>(value); break;
                case "highlow": edit.HighLow = Choice<HighLow>(value); break;
                case "land": edit.Land = Choice<Land>(value); break;
                default: throw new UsageException($"'{parts[0]}' can't be set. Use biome, altitude, highlow, land, name or note.");
            }
        }
        if (edit.IsEmpty) world.Edits.Remove(at.ToString());
        else world.Edits[at.ToString()] = edit;
        WorldFile.Save(world, file);
        return Look(world, at);
    }

    private static string Clear(HexWorld world, string file, HexAddress at)
    {
        if (!world.Edits.Remove(at.ToString())) return $"{at} had no edits.";
        WorldFile.Save(world, file);
        return Look(world, at);
    }

    private static string Render(HexWorld world, HexAddress? at, Dictionary<string, string> options)
    {
        string path = options.GetValueOrDefault("out") ?? throw new UsageException("render needs --out FILE.png");
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new UsageException("--out must end in .png");
        if (at == null && options.ContainsKey("radius")) throw new UsageException("--radius needs an address.");
        int level = Number(options, "level", Math.Max(at?.Level ?? 1, Math.Min(4, world.Levels)), at?.Level ?? 1, world.Levels);
        int size = Number(options, "size", at == null ? 1200 : 900, 64, 4000);
        string show = options.GetValueOrDefault("show", "land");
        if (show is not ("land" or "height" or "warmth" or "rain" or "waves")) throw new UsageException("--show must be land, height, warmth, rain or waves.");
        if (at == null) File.WriteAllBytes(path, PngMap.Flat(world, level, size, show));
        else
        {
            double reach = Math.PI / 2 * world.Planet.BallRadius;
            if (options.ContainsKey("radius")) reach = Math.Min(reach, (Number(options, "radius", 1, 0, 200) + 0.6) / Math.Pow(7, (at.Level - 1) / 2.0));
            File.WriteAllBytes(path, PngMap.Ball(world, level, world.Planet.Position(world.Planet.Find(at)!.Value), reach, size, show));
        }
        return $"Drew level {level} to {Path.GetFullPath(path)}";
    }

    // ---- Helpers ----

    private static HexAddress Address(HexWorld world, string text)
    {
        if (!HexAddress.TryParse(text, out HexAddress? address)) throw new UsageException($"'{text}' isn't an address. They look like 9 or 9-364 (petals are 0 to 6).");
        if (!world.Contains(address!)) throw new UsageException($"there's no hex {address}. Level 1 hexes are 0 to {world.Planet.CountAt(1) - 1} and there are {world.Levels} levels.");
        return address!;
    }

    private static int Number(Dictionary<string, string> options, string key, int fallback, int min, int max)
    {
        if (!options.TryGetValue(key, out string? text)) return fallback;
        return int.TryParse(text, out int n) && n >= min && n <= max ? n : throw new UsageException($"--{key} must be a number from {min} to {max}.");
    }

    // Enum.TryParse also accepts numbers and comma lists, which would be confusing to allow here.
    private static bool Word<T>(string text, out T value) where T : struct, Enum =>
        Enum.TryParse(text, ignoreCase: true, out value) && text.All(char.IsLetter);

    private static T? Choice<T>(string? text) where T : struct, Enum =>
        text == null ? null
        : Word<T>(text, out var value) ? value
        : throw new UsageException($"'{text}' isn't one of: {string.Join(", ", Enum.GetNames<T>())}");

    private static string Describe(Ground ground, int level, PlanetCell cell, Planet planet)
    {
        var text = new StringBuilder();
        text.Append(ground.Water switch
        {
            WaterKind.Ocean => $"Sea, {-ground.Height:N0} m deep",
            WaterKind.Lake => $"Lake, {ground.Surface - ground.Height:N0} m deep, its surface {ground.Surface:N0} m above the sea",
            WaterKind.DryLake => $"Dry lake bed, {ground.Height:N0} m above the sea",
            _ => $"Height {ground.Height:N0} m",
        });
        text.Append($". Average {ground.Temperature / 10.0:0.0} C, {ground.Rain:N0} mm of rain{(ground.Temperature < 0 ? " and snow" : "")} a year.");
        if (ground.RiverSides != 0)
        {
            string[] sizes = ["A stream", "A river", "A big river", "A great river"];
            var sides = Enumerable.Range(0, 6).Where(d => (ground.RiverSides & 1 << d) != 0)
                .Select(d => Compass(planet, cell, new PlanetCell(level, cell.Hex.Neighbor((HexDirection)d))));
            text.Append($" {sizes[ground.RiverSize]} runs through it, out of its {string.Join(" and ", sides)} side{(ground.RiverSides is 1 or 2 or 4 or 8 or 16 or 32 ? "" : "s")}.");
        }
        if (ground.Shore != 0)
        {
            string waves = new[] { "Calm water", "Small waves", "Big waves", "Huge waves" }[ground.Waves];
            string sand = new[] { "", ", a sandy beach", ", sand piled up along the shore" }[ground.Sand];
            text.Append($" {waves}{(ground.Cliff ? ", a cliff" : "")}{sand}.");
        }
        if (ground.Resource != Resource.None) text.Append(level < WorldMap.SimLevel ? $" Best resource inside: {ground.Resource}." : level == WorldMap.SimLevel ? $" Resource somewhere inside: {ground.Resource}." : $" Resource: {ground.Resource}.");
        return text.ToString();
    }

    private static string Name(HexWorld world, HexAddress at) => world.EditAt(at)?.Name is { } name ? $" \"{name}\"" : "";

    private static string Describe(HexEdit edit) => string.Join(", ", new[]
    {
        edit.Name is { } n ? $"\"{n}\"" : null,
        edit.Biome is { } b ? $"biome {b}" : null,
        edit.Altitude is { } a ? $"altitude {a}" : null,
        edit.HighLow is { } h ? $"highlow {h}" : null,
        edit.Land is { } l ? $"land {l}" : null,
        edit.Note
    }.OfType<string>());

    private static void CheckSearchable(HexWorld world, int level)
    {
        if (world.Planet.CountAt(level) > MaxSearched) throw new UsageException($"Level {level} has {world.Planet.CountAt(level):N0} hexes, too many to go through. Try a lower --level.");
    }

    private static HexAddress At(HexWorld world, string east, string north, Dictionary<string, string> options)
    {
        if (!double.TryParse(east, out double x) || !double.TryParse(north, out double y) || !(Math.Abs(x) < 1000 && Math.Abs(y) < 1000))
            throw new UsageException("Give how far east and north, such as: at 2.5 -1");
        int level = Number(options, "level", Math.Min(4, world.Levels), 1, world.Levels);
        return world.Planet.AddressOf(world.Planet.At(level, new Complex(x, y)));
    }

    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    private static char Letter(Dictionary<HexAddress, char> regions, HexAddress region)
    {
        if (!regions.TryGetValue(region, out char letter)) regions[region] = letter = Letters[regions.Count % Letters.Length];
        return letter;
    }

    // ---- Where things are ----

    private static string Where(Complex spot) =>
        $"{Math.Abs(spot.Real):0.0} {(spot.Real < 0 ? "west" : "east")} {Math.Abs(spot.Imaginary):0.0} {(spot.Imaginary < 0 ? "south" : "north")}";

    /// <summary>Radians clockwise from north.</summary>
    private static double Heading(HexWorld world, PlanetCell from, PlanetCell to)
    {
        Complex way = world.Planet.Way(world.Planet.Position(from), world.Planet.Position(to));
        double heading = Math.PI / 2 - way.Phase;
        return heading < 0 ? heading + 2 * Math.PI : heading;
    }

    private static string Compass(HexWorld world, PlanetCell from, PlanetCell to) => Compass(world.Planet, from, to);

    private static string Compass(Planet planet, PlanetCell from, PlanetCell to)
    {
        string[] points = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        Complex way = planet.Way(planet.Position(from), planet.Position(to));
        double heading = Math.PI / 2 - way.Phase;
        if (heading < 0) heading += 2 * Math.PI;
        return points[(int)Math.Round(heading / (Math.PI / 4)) % 8];
    }

    private static string Away(HexWorld world, PlanetCell from, PlanetCell to)
    {
        int hexes = world.Planet.Distance(from, to);
        return hexes == 0 ? "right here" : $"{hexes} hex{(hexes == 1 ? "" : "es")} {Compass(world, from, to)}";
    }
}
