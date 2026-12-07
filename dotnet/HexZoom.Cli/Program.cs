using System.Numerics;
using System.Text;

namespace HexZoom.Cli;

public static class Program
{
    private const string Help = """
        hexzoom - a hex planet you can zoom into. Every hex opens into 7 smaller ones.

        ADDRESSES
          9        hex number 9 on level 1 (0 is the north pole)
          9-364    inside hex 9, petal 3, then petal 6, then petal 4: a level 4 hex
          Petal 0 is the middle. 12 hexes per level have five sides and no petal for the missing one.

        COMMANDS
          new   [--size 2] [--levels 4] [--seed N] [--force]   make a planet
          info                                  its size, and every edit made to it
          look  <address>                       terrain, neighbours, parent and what's inside
          at    <latitude> <longitude> [--level 4]   look at whatever is there (south and west are negative)
          map   [--level 2] [--show land|region]          text map of the planet
          map   <address> [--radius 5] [--show land|id|region]   text map around a hex
          list  [--level 1]                     every hex with its latitude, longitude and land
          find  <land|biome|name> [--near address] [--level N] [--limit 5]
          path  <from> <to> [--by walk|sail|fly]
          set   <address> key=value ...         keys: biome altitude highlow land name note ("key=" clears one)
          clear <address>                       remove every edit on that hex
          render --out map.png [--level N] [--size 1400]             the whole planet, unrolled
          render <address> --out map.png [--level N] [--radius N]    the globe, or N hexes around an address

        The planet is --world FILE, or $HEXZOOM_WORLD, or world.json in this folder.
        Terrain edits apply to everything inside the hex, and the deepest edit wins.
        """;

    private const int MaxSearched = 200_000;

    private static readonly Dictionary<string, (string[] Options, int Min, int Max)> Commands = new()
    {
        ["new"] = (["size", "levels", "seed", "force"], 0, 0),
        ["info"] = ([], 0, 0),
        ["look"] = ([], 1, 1),
        ["at"] = (["level"], 2, 2),
        ["map"] = (["radius", "level", "show"], 0, 1),
        ["list"] = (["level"], 0, 0),
        ["find"] = (["near", "level", "limit"], 1, 1),
        ["path"] = (["by"], 2, 2),
        ["set"] = ([], 2, 20),
        ["clear"] = ([], 1, 1),
        ["render"] = (["out", "level", "radius", "size"], 0, 1),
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

        HexWorld world = WorldFile.Load(file);
        return args[0] switch
        {
            "info" => Info(world),
            "look" => Look(world, Address(world, given[0])),
            "at" => Look(world, At(world, given[0], given[1], options)),
            "map" => given.Count == 1 ? MapAround(world, Address(world, given[0]), options) : MapPlanet(world, options),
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
            Size = Number(options, "size", 2, 1, HexWorld.MaxSize),
            Levels = Number(options, "levels", 4, 1, HexWorld.MaxLevels),
            Seed = Number(options, "seed", Random.Shared.Next(1_000_000), 0, int.MaxValue),
        };
        WorldFile.Save(world, file);
        return $"Created {Path.GetFullPath(file)}\n{Info(world)}";
    }

    private static string Info(HexWorld world)
    {
        var text = new StringBuilder($"Seed {world.Seed}, size {world.Size}, {world.Levels} levels\n");
        for (int level = 1; level <= world.Levels; level++) text.AppendLine($"  Level {level}: {world.Globe.CountAt(level):N0} hexes");
        foreach (var (address, edit) in world.Edits) text.AppendLine($"  {address}  {Describe(edit)}");
        return text.ToString();
    }

    private static string Look(HexWorld world, HexAddress at)
    {
        Globe globe = world.Globe;
        GlobeCell cell = globe.Find(at)!.Value;
        Terrain terrain = world.TerrainAt(at);
        var text = new StringBuilder($"{at}{Name(world, at)}  level {at.Level}, {LatLong(globe.Position(cell))}\n");
        text.Append($"Terrain: {terrain.Land} ({terrain.Biome} biome");
        if (terrain.Altitude != null) text.Append($", {terrain.Altitude} altitude");
        if (terrain.HighLow != null) text.Append($", {terrain.HighLow} ground");
        text.AppendLine(")");
        if (globe.IsPentagon(cell)) text.AppendLine("This is one of the 12 five-sided hexes.");
        if (world.EditAt(at) is { } edit) text.AppendLine($"Edit: {Describe(edit)}");

        for (HexAddress? up = at.Parent; up != null; up = up.Parent)
            text.AppendLine($"Inside: {up}{Name(world, up)}  {world.TerrainAt(up).Land}");

        text.AppendLine("Neighbours:");
        foreach (GlobeCell next in globe.Neighbors(cell).OrderBy(n => Heading(globe.Position(cell), globe.Position(n))))
        {
            HexAddress address = globe.AddressOf(next);
            string border = address.Parent is { } p && !p.Equals(at.Parent) ? $"  (in {p})" : "";
            text.AppendLine($"  {Compass(globe.Position(cell), globe.Position(next)),-10}  {address}{Name(world, address)}  {world.TerrainAt(address).Land}{border}");
        }

        if (at.Level < world.Levels)
        {
            text.AppendLine("Contains:");
            foreach (var (petal, child) in globe.Children(cell))
            {
                HexAddress address = at.Child(petal);
                string side = petal == 0 ? "middle" : Compass(globe.Position(cell), globe.Position(child));
                text.AppendLine($"  {side,-10}  {address}{Name(world, address)}  {world.TerrainAt(address).Land}");
            }
            int detail = Math.Min(world.Levels, Math.Max(4, at.Level + 1));
            var mix = globe.Descendants(at, cell, detail - at.Level).GroupBy(d => world.TerrainAt(d.Address).Land).OrderByDescending(g => g.Count());
            text.AppendLine($"Up close (level {detail}): {string.Join(", ", mix.Select(g => $"{g.Key} {g.Count()}"))}");
        }
        return text.ToString();
    }

    private static string MapPlanet(HexWorld world, Dictionary<string, string> options)
    {
        if (options.ContainsKey("radius")) throw new UsageException("--radius needs an address.");
        int level = Number(options, "level", Math.Min(2, world.Levels), 1, world.Levels);
        string show = options.GetValueOrDefault("show", "land");
        if (show is not ("land" or "region")) throw new UsageException("--show must be land or region for the whole planet.");

        const int columns = 108, rows = 27;
        var regions = new Dictionary<HexAddress, char>();
        var lands = new SortedSet<Land>();
        var text = new StringBuilder($"The planet, level {level}. North is up, longitude runs from -180 to 180. Shapes stretch sideways near the poles.\n\n");
        for (int row = 0; row < rows; row++)
        {
            double latitude = 90 - (row + 0.5) * 180 / rows;
            text.Append($"{latitude,4:0} ");
            for (int column = 0; column < columns; column++)
            {
                Vector3 spot = Globe.Direction(Radians(latitude), Radians((column + 0.5) * 360 / columns - 180));
                HexAddress address = world.Globe.AddressOf(world.Globe.At(level, spot));
                if (show == "region") text.Append(Letter(regions, address.AncestorAt(1)));
                else
                {
                    Land land = world.TerrainAt(address).Land;
                    lands.Add(land);
                    text.Append(TextMap.Glyphs[land]);
                }
            }
            text.AppendLine();
        }
        text.AppendLine().AppendLine(show == "land" ? Key(lands) : Key(regions));
        return text.ToString();
    }

    private static string MapAround(HexWorld world, HexAddress at, Dictionary<string, string> options)
    {
        if (options.ContainsKey("level")) throw new UsageException("--level is for the whole planet. A map around an address uses that address's level.");
        string show = options.GetValueOrDefault("show", "land");
        if (show is not ("land" or "id" or "region")) throw new UsageException("--show must be land, id or region.");
        int radius = Number(options, "radius", 5, 0, 30);

        // The grid looks the same turned by 60 degrees, so turn it until north is as near to up as it can be.
        GlobeCell middle = world.Globe.Find(at)!.Value;
        double north = world.Globe.NorthOnGrid(middle) * 180 / Math.PI;
        int turns = (((int)Math.Round((90 - north) / 60) % 6) + 6) % 6;
        double tilt = Math.IEEERemainder(90 - north - turns * 60, 360);

        var labels = new Dictionary<Hex, string>();
        var regions = new Dictionary<HexAddress, char>();
        var lands = new SortedSet<Land>();
        var places = new HashSet<HexAddress>();
        var seen = new HashSet<GlobeCell>();
        foreach (var (offset, cell) in world.Globe.Around(middle, radius))
        {
            HexAddress address = world.Globe.AddressOf(cell);
            seen.Add(cell);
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
            Hex spot = offset;
            for (int i = 0; i < turns; i++) spot = new Hex(-spot.R, spot.Q + spot.R);
            labels[spot] = cell == middle ? $"[{label}]" : named ? $"({label})" : label;
        }

        var text = new StringBuilder($"Level {at.Level}. North is {Math.Abs(tilt):0} degrees {(tilt >= 0 ? "right" : "left")} of up. [x] is the hex asked for, (x) is a named place.\n");
        if (seen.Count < labels.Count) text.AppendLine("There's a five-sided hex nearby, so some hexes beyond it are drawn twice.");
        text.AppendLine().AppendLine(TextMap.Draw(labels));
        if (show == "land") text.AppendLine(Key(lands));
        if (show == "region") text.AppendLine(Key(regions));
        foreach (HexAddress place in places) text.AppendLine($"{place}{Name(world, place)}");
        return text.ToString();
    }

    private static string List(HexWorld world, Dictionary<string, string> options)
    {
        int level = Number(options, "level", 1, 1, world.Levels);
        CheckSearchable(world, level);
        var text = new StringBuilder();
        foreach (var (address, cell) in world.Globe.AllAt(level))
        {
            var (latitude, longitude) = Angles(world.Globe.Position(cell));
            text.AppendLine($"{address}\t{latitude:0.00}\t{longitude:0.00}\t{world.TerrainAt(address).Land}{Name(world, address)}");
        }
        return text.ToString();
    }

    private static string Find(HexWorld world, string what, Dictionary<string, string> options)
    {
        HexAddress near = Address(world, options.GetValueOrDefault("near", "0"));
        int limit = Number(options, "limit", 5, 1, 1000);
        bool isLand = Word<Land>(what, out var land), isBiome = Word<Biome>(what, out var biome);

        if (!isLand && !isBiome)
        {
            var places = world.Edits.Where(e => e.Value.Name?.Contains(what, StringComparison.OrdinalIgnoreCase) == true).ToList();
            if (places.Count == 0) throw new UsageException($"'{what}' isn't a land type, a biome or a named place.");
            return string.Join('\n', places.Select(p => $"{p.Key}  {Describe(p.Value)}"));
        }

        int level = Number(options, "level", options.ContainsKey("near") ? near.Level : Math.Min(4, world.Levels), 1, world.Levels);
        CheckSearchable(world, level);
        HexAddress centre = near;
        while (centre.Level < level) centre = centre.Child(0);
        centre = centre.AncestorAt(level);
        Vector3 from = world.Globe.Position(world.Globe.Find(centre)!.Value);

        // "Water" and "Mountain" are both a land and a biome. The land is the more exact answer.
        var found = world.Globe.AllAt(level)
            .Where(h => world.TerrainAt(h.Address) is var t && (isLand ? t.Land == land : t.Biome == biome))
            .Select(h => (h.Address, Spot: world.Globe.Position(h.Cell)))
            .OrderBy(h => Pathfinder.Angle(from, h.Spot)).ToList();
        if (found.Count == 0) return $"No {what} on level {level}.";
        return $"{found.Count:N0} on level {level}. Nearest to {centre}:\n" + string.Join('\n', found.Take(limit)
            .Select(h => $"  {h.Address}{Name(world, h.Address)}  {world.TerrainAt(h.Address).Land}, {Away(world, level, from, h.Spot)}"));
    }

    private static string FindPath(HexWorld world, HexAddress from, HexAddress to, Dictionary<string, string> options)
    {
        if (from.Level != to.Level) throw new UsageException($"{from} is level {from.Level} but {to} is level {to.Level}. Both ends must be on the same level.");
        if (!Word<Travel>(options.GetValueOrDefault("by", "walk"), out var travel)) throw new UsageException("--by must be walk, sail or fly.");
        HexPath? path = Pathfinder.Find(world, from, to, travel);
        if (path == null) return $"There's no way to {travel.ToString().ToLowerInvariant()} from {from} to {to}.";

        var spots = path.Steps.Select(s => world.Globe.Position(world.Globe.Find(s)!.Value)).ToList();
        var text = new StringBuilder($"{path.Steps.Count - 1} steps, cost {path.Cost}. {to} is {Away(world, to.Level, spots[0], spots[^1])} in a straight line.\n");
        var moves = spots.Zip(spots.Skip(1), Compass).ToList();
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
        int size = Number(options, "size", at == null ? 1400 : 900, 64, 4000);
        if (at == null) File.WriteAllBytes(path, PngMap.Unrolled(world, level, size));
        else
        {
            double angle = Math.PI / 2;
            if (options.ContainsKey("radius"))
                angle = Math.Min(angle, (Number(options, "radius", 1, 0, 200) + 0.6) * world.Globe.WidestStep(at.Level));
            File.WriteAllBytes(path, PngMap.FromSpace(world, level, world.Globe.Position(world.Globe.Find(at)!.Value), angle, size));
        }
        return $"Drew level {level} to {Path.GetFullPath(path)}";
    }

    // ---- Helpers ----

    private static HexAddress Address(HexWorld world, string text)
    {
        if (!HexAddress.TryParse(text, out HexAddress? address)) throw new UsageException($"'{text}' isn't an address. They look like 9 or 9-364 (petals are 0 to 6).");
        if (!world.Contains(address!)) throw new UsageException($"there's no hex {address}. Level 1 hexes are 0 to {world.Globe.CountAt(1) - 1}, there are {world.Levels} levels, and five-sided hexes have no petal for the missing side.");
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
        if (world.Globe.CountAt(level) > MaxSearched) throw new UsageException($"Level {level} has {world.Globe.CountAt(level):N0} hexes, too many to go through. Try a lower --level.");
    }

    private static HexAddress At(HexWorld world, string latitude, string longitude, Dictionary<string, string> options)
    {
        if (!double.TryParse(latitude, out double north) || !double.TryParse(longitude, out double east) || Math.Abs(north) > 90 || Math.Abs(east) > 360)
            throw new UsageException("Latitude must be -90 to 90 and longitude -180 to 180.");
        int level = Number(options, "level", Math.Min(4, world.Levels), 1, world.Levels);
        return world.Globe.AddressOf(world.Globe.At(level, Globe.Direction(Radians(north), Radians(east))));
    }

    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    private static char Letter(Dictionary<HexAddress, char> regions, HexAddress region)
    {
        if (!regions.TryGetValue(region, out char letter)) regions[region] = letter = Letters[regions.Count % Letters.Length];
        return letter;
    }

    private static string Key(IEnumerable<Land> lands) => string.Join("  ", lands.Select(l => $"{TextMap.Glyphs[l]} {l}"));
    private static string Key(Dictionary<HexAddress, char> regions) => string.Join("  ", regions.Take(Letters.Length).Select(r => $"{r.Value}={r.Key}"));

    // ---- Where things are ----

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    private static (double Latitude, double Longitude) Angles(Vector3 spot) =>
        (Math.Asin(Math.Clamp(spot.Y, -1, 1)) * 180 / Math.PI, Math.Atan2(spot.X, spot.Z) * 180 / Math.PI);

    private static string LatLong(Vector3 spot)
    {
        var (latitude, longitude) = Angles(spot);
        return $"{Math.Abs(latitude):0}{(latitude < 0 ? "S" : "N")} {Math.Abs(longitude):0}{(longitude < 0 ? "W" : "E")}";
    }

    /// <summary>Radians clockwise from north.</summary>
    private static double Heading(Vector3 from, Vector3 to)
    {
        Vector3 east = Vector3.Cross(Vector3.UnitY, from);
        double heading = Math.Atan2(Vector3.Dot(to, east), Vector3.Dot(to, Vector3.Cross(from, east)));
        return heading < 0 ? heading + 2 * Math.PI : heading;
    }

    private static string Compass(Vector3 from, Vector3 to)
    {
        if (Math.Abs(from.Y) > 0.99999) return from.Y > 0 ? "south" : "north"; // every way off a pole
        string[] points = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        return points[(int)Math.Round(Heading(from, to) / (Math.PI / 4)) % 8];
    }

    private static string Away(HexWorld world, int level, Vector3 from, Vector3 to)
    {
        // Hexes are a little smaller towards the pentagons, so this can only be a good guess.
        double hexes = Pathfinder.Angle(from, to) / (world.Globe.WidestStep(level) * 0.85);
        return hexes < 0.5 ? "right here" : $"about {hexes:0} hexes {Compass(from, to)}";
    }
}
