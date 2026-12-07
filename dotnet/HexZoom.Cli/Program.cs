using System.Numerics;
using System.Text;

namespace HexZoom.Cli;

public static class Program
{
    private const string Help = """
        hexzoom - a hex world you can zoom into. Every hex opens into 7 smaller ones.

        ADDRESSES
          8        hex number 8 on level 1 (0 is the middle; numbers spiral outwards from the east)
          8-364    inside hex 8, petal 3, then petal 6, then petal 4: a level 4 hex
          Petals:  0 centre, 1 E, 2 NE, 3 NW, 4 W, 5 SW, 6 SE

        COMMANDS
          new   [--radius 3] [--levels 4] [--seed N] [--force]   make a world
          info                                  size of the world, and every edit made to it
          look  <address>                       terrain, neighbours, parent and what's inside
          map   [address] [--radius 5]          text map around a hex
          map   [address] --depth 2             text map of everything inside a hex, 2 levels down
                    [--show land|id|region]     (no address means the whole world)
          find  <land|biome|name> [--near address] [--level N] [--limit 5]
          path  <from> <to> [--by walk|sail|fly]
          set   <address> key=value ...         keys: biome altitude highlow land name note ("key=" clears one)
          clear <address>                       remove every edit on that hex
          render [address] --out map.png [--level N] [--radius N] [--size 900]

        The world is --world FILE, or $HEXZOOM_WORLD, or world.json in this folder.
        Terrain edits apply to everything inside the hex, and the deepest edit wins.
        """;

    private const int MaxSearched = 200_000;

    private static readonly Dictionary<string, (string[] Options, int Min, int Max)> Commands = new()
    {
        ["new"] = (["radius", "levels", "seed", "force"], 0, 0),
        ["info"] = ([], 0, 0),
        ["look"] = ([], 1, 1),
        ["map"] = (["radius", "depth", "show"], 0, 1),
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
            "map" => Map(world, given.Count == 1 ? Address(world, given[0]) : null, options),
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
            Radius = Number(options, "radius", 3, 0, HexWorld.MaxRadius),
            Levels = Number(options, "levels", 4, 1, HexWorld.MaxLevels),
            Seed = Number(options, "seed", Random.Shared.Next(1_000_000), 0, int.MaxValue),
        };
        WorldFile.Save(world, file);
        return $"Created {Path.GetFullPath(file)}\n{Info(world)}";
    }

    private static string Info(HexWorld world)
    {
        var text = new StringBuilder($"Seed {world.Seed}, radius {world.Radius}, {world.Levels} levels\n");
        for (int level = 1; level <= world.Levels; level++) text.AppendLine($"  Level {level}: {world.CountAt(level):N0} hexes");
        foreach (var (address, edit) in world.Edits) text.AppendLine($"  {address}  {Describe(edit)}");
        return text.ToString();
    }

    private static string Look(HexWorld world, HexAddress at)
    {
        Terrain terrain = world.TerrainAt(at);
        var text = new StringBuilder($"{at}{Name(world, at)}  level {at.Level}\n");
        text.Append($"Terrain: {terrain.Land} ({terrain.Biome} biome");
        if (terrain.Altitude != null) text.Append($", {terrain.Altitude} altitude");
        if (terrain.HighLow != null) text.Append($", {terrain.HighLow} ground");
        text.AppendLine(")");
        if (world.EditAt(at) is { } edit) text.AppendLine($"Edit: {Describe(edit)}");

        for (HexAddress? up = at.Parent; up != null; up = up.Parent)
            text.AppendLine($"Inside: {up}{Name(world, up)}  {world.TerrainAt(up).Land}");

        text.AppendLine(at.Level == 1 ? "Neighbours:" : $"Neighbours (E on this level points {Degrees(at.Level)} degrees clockwise of true east):");
        foreach (HexDirection direction in Enum.GetValues<HexDirection>())
        {
            HexAddress next = at.Neighbor(direction);
            string border = next.Parent is { } p && !p.Equals(at.Parent) ? $"  (in {p})" : "";
            text.AppendLine(world.Contains(next)
                ? $"  {direction,-2}  {next}{Name(world, next)}  {world.TerrainAt(next).Land}{border}"
                : $"  {direction,-2}  edge of the world");
        }

        if (at.Level < world.Levels)
        {
            text.AppendLine("Contains:");
            for (int petal = 0; petal < 7; petal++)
            {
                HexAddress child = at.Child(petal);
                string side = petal == 0 ? "mid" : ((HexDirection)(petal - 1)).ToString();
                text.AppendLine($"  {side,-3} {child}{Name(world, child)}  {world.TerrainAt(child).Land}");
            }
            int detail = Math.Min(world.Levels, Math.Max(4, at.Level + 1));
            var mix = at.Descendants(detail - at.Level).GroupBy(a => world.TerrainAt(a).Land).OrderByDescending(g => g.Count());
            text.AppendLine($"Up close (level {detail}): {string.Join(", ", mix.Select(g => $"{g.Key} {g.Count()}"))}");
        }
        return text.ToString();
    }

    private static string Map(HexWorld world, HexAddress? at, Dictionary<string, string> options)
    {
        if (options.ContainsKey("radius") && (options.ContainsKey("depth") || at == null))
            throw new UsageException("--radius needs an address, and can't be combined with --depth.");
        string show = options.GetValueOrDefault("show", "land");
        if (show is not ("land" or "id" or "region")) throw new UsageException("--show must be land, id or region.");

        List<HexAddress> cells;
        if (at == null || options.ContainsKey("depth"))
        {
            int depth = Number(options, "depth", 0, 0, world.Levels - (at?.Level ?? 1));
            double count = (at == null ? world.CountAt(1) : 1) * Math.Pow(7, depth);
            if (count > 5000) throw new UsageException($"That's {count:N0} hexes, too many to read as text. Use a smaller --depth, or render.");
            cells = at == null ? world.AllAt(1 + depth).ToList() : at.Descendants(depth).ToList();
        }
        else
        {
            int radius = Number(options, "radius", 5, 0, 30);
            cells = at.Hex.Within(radius).Select(h => HexAddress.Of(h, at.Level)).Where(world.Contains).ToList();
        }

        int level = cells[0].Level;
        const string letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var labels = new Dictionary<Hex, string>();
        var regions = new Dictionary<HexAddress, char>();
        foreach (HexAddress cell in cells)
        {
            string label;
            if (show == "id") label = cell.ToString();
            else if (show == "region")
            {
                HexAddress region = cell.Parent ?? cell;
                if (!regions.TryGetValue(region, out char letter)) regions[region] = letter = letters[regions.Count % letters.Length];
                label = letter.ToString();
            }
            else label = TextMap.Glyphs[world.TerrainAt(cell).Land].ToString();
            if (cell.Equals(at)) label = $"[{label}]";
            else if (world.EditAt(cell)?.Name != null) label = $"({label})";
            labels[cell.Hex] = label;
        }

        var text = new StringBuilder($"Level {level}");
        if (level > 1) text.Append($" (right on this map is {Degrees(level)} degrees clockwise of true east)");
        text.AppendLine(". [x] is the hex asked for, (x) is a named place.").AppendLine().AppendLine(TextMap.Draw(labels));
        if (show == "land")
            text.AppendLine(string.Join("  ", cells.Select(c => world.TerrainAt(c).Land).Distinct().Order().Select(l => $"{TextMap.Glyphs[l]} {l}")));
        if (show == "region")
            text.AppendLine(string.Join("  ", regions.Take(letters.Length).Select(r => $"{r.Value}={r.Key}")));
        foreach (HexAddress cell in cells.Where(c => world.EditAt(c)?.Name != null))
            text.AppendLine($"{cell}{Name(world, cell)}");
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
        if (world.CountAt(level) > MaxSearched) throw new UsageException($"Level {level} has {world.CountAt(level):N0} hexes, too many to search. Try a lower --level.");
        HexAddress centre = near;
        while (centre.Level < level) centre = centre.Child(0);
        centre = centre.AncestorAt(level);

        // "Water" and "Mountain" are both a land and a biome. The land is the more exact answer.
        var found = world.AllAt(level)
            .Where(a => world.TerrainAt(a) is var t && (isLand ? t.Land == land : t.Biome == biome))
            .OrderBy(a => a.Hex.DistanceTo(centre.Hex)).ToList();
        if (found.Count == 0) return $"No {what} on level {level}.";
        return $"{found.Count:N0} on level {level}. Nearest to {centre}:\n" + string.Join('\n', found.Take(limit)
            .Select(a => $"  {a}{Name(world, a)}  {world.TerrainAt(a).Land}, {a.Hex.DistanceTo(centre.Hex)} away{Bearing(centre, a)}"));
    }

    private static string FindPath(HexWorld world, HexAddress from, HexAddress to, Dictionary<string, string> options)
    {
        if (from.Level != to.Level) throw new UsageException($"{from} is level {from.Level} but {to} is level {to.Level}. Both ends must be on the same level.");
        if (!Word<Travel>(options.GetValueOrDefault("by", "walk"), out var travel)) throw new UsageException("--by must be walk, sail or fly.");
        HexPath? path = Pathfinder.Find(world, from, to, travel);
        if (path == null) return $"There's no way to {travel.ToString().ToLowerInvariant()} from {from} to {to}.";

        var text = new StringBuilder($"{path.Steps.Count - 1} steps, cost {path.Cost}. {to} is {from.Hex.DistanceTo(to.Hex)} away in a straight line{Bearing(from, to)}.\n");
        var moves = path.Steps.Zip(path.Steps.Skip(1), (a, b) =>
            Enum.GetValues<HexDirection>().First(d => a.Hex.Neighbor(d) == b.Hex)).ToList();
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
        int top = at?.Level ?? 1;
        int level = Number(options, "level", at?.Level ?? Math.Min(4, world.Levels), top, world.Levels);
        int size = Number(options, "size", 900, 64, 4000);
        int radius = at == null ? world.Radius : Number(options, "radius", 1, 0, 200);
        double across = (2 * radius + 1.6) * Math.Pow(Math.Sqrt(7), level - top);

        HexAddress centre = at ?? new HexAddress(0);
        while (centre.Level < level) centre = centre.Child(0);
        File.WriteAllBytes(path, PngMap.Render(world, level, centre.Hex.Position, across, size));
        return $"Drew level {level} to {Path.GetFullPath(path)}";
    }

    // ---- Helpers ----

    private static HexAddress Address(HexWorld world, string text)
    {
        if (!HexAddress.TryParse(text, out HexAddress? address)) throw new UsageException($"'{text}' isn't an address. They look like 8 or 8-364 (petals are 0 to 6).");
        if (!world.Contains(address!)) throw new UsageException($"{address} is outside this world (level 1 hexes 0 to {world.CountAt(1) - 1}, {world.Levels} levels).");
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

    private static string Degrees(int level) => (Hex.Turn(level) * 180 / Math.PI).ToString("0");

    private static string Bearing(HexAddress from, HexAddress to)
    {
        if (from.Equals(to)) return "";
        Complex line = to.Hex.TruePosition(to.Level) - from.Hex.TruePosition(from.Level);
        string[] points = ["east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east"];
        return $", true {points[(int)Math.Round(line.Phase / (Math.PI / 4) + 8) % 8]}";
    }
}
