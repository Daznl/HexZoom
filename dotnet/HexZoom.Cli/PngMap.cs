using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace HexZoom.Cli;

/// <summary>Draws the planet as a picture, north up.</summary>
public static class PngMap
{
    private static readonly (byte R, byte G, byte B) Outside = (24, 26, 32);

    // The average colour of each picture in godot/art.
    private static (byte R, byte G, byte B) Colour(Land land) => land switch
    {
        Land.DeepWater => (0x18, 0x30, 0x4f),
        Land.Water => (0x3b, 0x75, 0xa3),
        Land.ShallowWater => (0x49, 0xad, 0xa6),
        Land.Sand => (0xef, 0xd3, 0x92),
        Land.Dunes => (0xfa, 0xb6, 0x5f),
        Land.LowLand => (0x88, 0xa9, 0x60),
        Land.Land => (0x6a, 0x97, 0x3e),
        Land.Hill => (0x55, 0x80, 0x30), // darker than its picture, to tell it from Land
        Land.HighLand => (0xa5, 0x8c, 0x61),
        Land.Mountain => (0x6a, 0x56, 0x47),
        Land.Peak => (0x6d, 0x77, 0x83),
        Land.IceCap => (0xd3, 0xf3, 0xfb),
        Land.Forest => (0x40, 0x69, 0x37),
        Land.Swamp => (0x55, 0x57, 0x2d),
        Land.Jungle => (0x2a, 0x6b, 0x2a),
        _ => (0x9a, 0xa5, 0x8c) // Tundra
    };

    private static readonly (int Height, (byte R, byte G, byte B) Colour)[] Tints =
    {
        (0, (70, 130, 60)), (300, (130, 165, 85)), (900, (190, 180, 110)), (1800, (165, 120, 75)), (3000, (125, 95, 80)),
        (4200, (200, 200, 200)), (5500, (250, 250, 250)),
    };

    /// <summary>For the height map: green lowland through brown hills to white peaks; the sea darker the deeper.</summary>
    private static (byte R, byte G, byte B) Tint(Ground ground, Land land)
    {
        if (ground.Water == WaterKind.Lake) return (70, 150, 200);
        if (ground.Water == WaterKind.Ocean || land <= Land.ShallowWater)
        {
            double deep = Math.Clamp(-ground.Height / 5000.0, 0, 1);
            return ((byte)(60 - 45 * deep), (byte)(130 - 95 * deep), (byte)(190 - 110 * deep));
        }
        if (ground.Water == WaterKind.DryLake) return (225, 215, 190);
        int h = ground.Height;
        for (int i = 1; i < Tints.Length; i++)
        {
            if (h > Tints[i].Height) continue;
            double t = Math.Clamp((h - Tints[i - 1].Height) / (double)(Tints[i].Height - Tints[i - 1].Height), 0, 1);
            var (a, b) = (Tints[i - 1].Colour, Tints[i].Colour);
            return ((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }
        return Tints[^1].Colour;
    }

    private static (byte R, byte G, byte B) Blend((byte R, byte G, byte B) a, (byte R, byte G, byte B) b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return ((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    /// <summary>For the warmth map: blue below -10 C, white at 10 C, red above 30 C; the sea dimmer.</summary>
    private static (byte R, byte G, byte B) Warmth(int tenths, bool sea)
    {
        double t = (tenths + 100) / 400.0;
        var c = t < 0.5 ? Blend((40, 70, 200), (245, 245, 245), t * 2) : Blend((245, 245, 245), (210, 40, 30), t * 2 - 1);
        return sea ? Blend(c, (20, 22, 30), 0.55) : c;
    }

    /// <summary>For the rain map: brown where dry, green, then blue where very wet; the sea dark.</summary>
    private static (byte R, byte G, byte B) Rain(int rain, bool sea)
    {
        if (sea) return (20, 22, 30);
        double t = Math.Sqrt(Math.Max(rain, 0) / 1600.0);
        return t < 0.5 ? Blend((200, 160, 100), (70, 160, 60), t * 2) : Blend((70, 160, 60), (40, 80, 200), t * 2 - 1);
    }

    /// <summary>
    /// For the wave map: the sea from dark where it's calm to pale where the waves are strongest, and the land's shores yellow for
    /// beaches (paler for lots of sand) and red-brown for cliffs.
    /// </summary>
    private static (byte R, byte G, byte B) Coast(WorldMap map, int level, int n, Ground ground)
    {
        if (ground.Water == WaterKind.Ocean)
        {
            for (int l = level; l > WorldMap.SimLevel; l--) n /= 7;
            return Blend((14, 30, 70), (170, 225, 250), level < WorldMap.SimLevel ? 0 : map.Waves[n] / 1000.0);
        }
        bool shore = level <= WorldMap.Deepest && level >= WorldMap.SimLevel && Enumerable.Range(0, 6)
            .Any(d => map.Waters[level][map.Neighbours[level][n * 6 + d]] == WaterKind.Ocean);
        if (!shore) return Blend((70, 78, 66), (120, 116, 108), ground.Height / 2500.0);
        return (ground.Sand, ground.Cliff) switch { (2, _) => (255, 240, 170), (1, _) => (235, 190, 80), (_, true) => (165, 75, 50), _ => (90, 130, 70) };
    }

    /// <summary>The whole planet laid out flat. Opposite edges are really joined.</summary>
    public static byte[] Flat(HexWorld world, int level, int size, string show)
    {
        double scale = (2 * world.Radius + 1.6) / size;
        return Draw(world, level, size, size, show, 1 / scale, (x, y) =>
        {
            var spot = new Complex((x - size / 2.0) * scale, (size / 2.0 - y) * scale);
            Hex hex = Hex.At(spot * Complex.Pow(new Hex(2, 1).Position, level - 1));
            return world.Planet.Wrap(level, hex).Hex == hex ? spot : null;
        });
    }

    /// <summary>The planet on a ball, showing this far from a spot.</summary>
    public static byte[] Ball(HexWorld world, int level, Complex centre, double reach, int size, string show)
    {
        double ball = world.Planet.BallRadius, half = ball * Math.Sin(reach / ball) * 1.04;
        return Draw(world, level, size, size, show, size / 2.0 / half, (x, y) =>
        {
            var seen = new Complex((x / size * 2 - 1) * half, (1 - y / size * 2) * half);
            double across = seen.Magnitude / ball;
            return across >= 1 ? null : across < 1e-6 ? centre : centre + seen * (Math.Asin(across) / across);
        });
    }

    private sealed record Look((byte R, byte G, byte B) Colour, PlanetCell[] Chain, int River);

    /// <summary>scale is how many pixels a level 1 hex is across, near the middle.</summary>
    private static byte[] Draw(HexWorld world, int level, int width, int height, string show, double scale,
        Func<double, double, Complex?> spotAt)
    {
        WorldMap map = world.Map;
        int[] nb = level <= WorldMap.Deepest ? map.Neighbours[level] : Array.Empty<int>();
        int[]? surfaces = level <= WorldMap.Deepest ? map.Surfaces[level] : null;
        var looks = new Dictionary<PlanetCell, Look>();
        Land[]? lands = null; // the whole level at once, once a picture needs more than a few hexes
        Look LookOf(PlanetCell cell)
        {
            if (looks.TryGetValue(cell, out Look? known)) return known;
            var chain = new PlanetCell[level]; // the hex and everything it's inside, level 1 first
            chain[level - 1] = cell;
            for (int i = level - 2; i >= 0; i--) chain[i] = world.Planet.Parent(chain[i + 1]);
            if (lands == null && looks.Count > 2000 && world.Planet.CountAt(level) <= 1_000_000) lands = world.LandsOn(level);
            long number = world.Planet.NumberOf(cell);
            Land land = lands != null ? lands[number] : world.TerrainAt(cell).Land;
            var colour = Colour(land);
            int river = 0;
            if (surfaces != null)
            {
                Ground ground = map.GroundAt(level, number);
                river = ground.RiverSides == 0 || land <= Land.ShallowWater ? 0 : map.Rivers[level][number];
                if (show == "warmth" || show == "rain")
                {
                    bool sea = ground.Water == WaterKind.Ocean || land <= Land.ShallowWater;
                    colour = show == "warmth" ? Warmth(ground.Temperature, sea) : Rain(ground.Rain, sea);
                }
                else if (show == "waves") colour = Coast(map, level, (int)number, ground);
                else if (show == "height")
                {
                    // Lit from the upper left of the level's own grid: darker where the ground rises that way.
                    int n = (int)number;
                    int rise = surfaces[nb[n * 6 + 2]] + surfaces[nb[n * 6 + 3]] - surfaces[nb[n * 6]] - surfaces[nb[n * 6 + 5]];
                    double light = ground.Water is WaterKind.Ocean or WaterKind.Lake ? 1
                        : Math.Clamp(1 - rise / 2500.0 * Math.Pow(7, (level - 3) / 2.0), 0.55, 1.3);
                    var tint = Tint(ground, land);
                    colour = ((byte)Math.Min(255, tint.R * light), (byte)Math.Min(255, tint.G * light), (byte)Math.Min(255, tint.B * light));
                }
            }
            return looks[cell] = new Look(colour, chain, river);
        }

        var spots = new Complex?[width * height];
        var grid = new Look?[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if ((spots[y * width + x] = spotAt(x + 0.5, y + 0.5)) is { } spot)
                    grid[y * width + x] = LookOf(world.Planet.At(level, spot));

        var pixels = new byte[width * height * 3];
        void Put(int x, int y, (byte R, byte G, byte B) c)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            int i = (y * width + x) * 3;
            (pixels[i], pixels[i + 1], pixels[i + 2]) = c;
        }

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Look? here = grid[y * width + x];
                double dark = 0;
                foreach (int other in new[] { x + 1 < width ? y * width + x + 1 : -1, y + 1 < height ? (y + 1) * width + x : -1 })
                    if (here != null && other >= 0 && grid[other] is { } there && there != here)
                        dark = Math.Max(dark, EdgeStrength(here, there));
                var colour = here == null ? Outside : Darken(here.Colour, dark);
                if (here != null && here.River != 0 && spots[y * width + x] is { } spot && RiverAt(spot, level, here.River, scale))
                    colour = (40, 90, 210);
                Put(x, y, colour);
            }

        foreach (var (key, edit) in world.Edits)
        {
            if (edit.Name == null || !HexAddress.TryParse(key, out HexAddress? address) || world.Planet.Find(address!) is not { } cell) continue;
            Complex place = world.Planet.Position(cell);
            int best = -1;
            double nearest = 1 / Math.Pow(7, (level - 1) / 2.0);
            for (int i = 0; i < spots.Length; i++)
                if (spots[i] is { } spot && world.Planet.Way(spot, place).Magnitude is var away && away < nearest) { nearest = away; best = i; }
            if (best < 0) continue;
            for (int y = -8; y <= 8; y++)
                for (int x = -8; x <= 8; x++)
                    if (x * x + y * y <= 64) Put(best % width + x, best / width + y, x * x + y * y <= 30 ? ((byte)220, (byte)40, (byte)50) : ((byte)255, (byte)255, (byte)255));
        }
        return Encode(pixels, width, height);
    }

    /// <summary>
    /// Whether a spot is on a river: rivers run from the middle of a hex to the middle of each side in its river's bits,
    /// wider for bigger rivers, and never thinner than a pixel.
    /// </summary>
    private static bool RiverAt(Complex spot, int level, int river, double pixels)
    {
        Complex p = spot * Complex.Pow(new Hex(2, 1).Position, level - 1);
        Complex off = p - Hex.At(p).Position;
        double hexPixels = pixels / Math.Pow(7, (level - 1) / 2.0);
        double width = Math.Max(new[] { 0.025, 0.05, 0.08, 0.12 }[river >> 6], (river < 64 ? 0.4 : 0.6) / hexPixels);
        for (int d = 0; d < 6; d++)
        {
            if ((river & 1 << d) == 0) continue;
            Complex end = new Hex(0, 0).Neighbor((HexDirection)d).Position * 0.5;
            double t = Math.Clamp((off.Real * end.Real + off.Imaginary * end.Imaginary) / 0.25, 0, 1);
            if ((off - end * t).Magnitude < width) return true;
        }
        return false;
    }

    /// <summary>The bigger the hexes that meet here, the darker the line between them.</summary>
    private static double EdgeStrength(Look a, Look b)
    {
        int shared = 0;
        while (shared < a.Chain.Length && a.Chain[shared] == b.Chain[shared]) shared++;
        return shared == 0 ? 0.9 : shared == a.Chain.Length - 1 ? 0.2 : 0.45;
    }

    private static (byte R, byte G, byte B) Darken((byte R, byte G, byte B) c, double strength) =>
        ((byte)(c.R * (1 - strength)), (byte)(c.G * (1 - strength)), (byte)(c.B * (1 - strength)));

    private static byte[] Encode(byte[] rgb, int width, int height)
    {
        using var body = new MemoryStream();
        using (var zip = new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < height; y++)
            {
                zip.WriteByte(0); // no row filter
                zip.Write(rgb, y * width * 3, width * 3);
            }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bits per channel
        header[9] = 2; // RGB

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", body.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        byte[] content = [.. Encoding.ASCII.GetBytes(type), .. data];
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(content);
        uint crc = 0xFFFFFFFF;
        foreach (byte b in content)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        png.Write(number);
    }
}
