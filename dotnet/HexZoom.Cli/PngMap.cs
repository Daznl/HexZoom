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
        _ => (0x55, 0x57, 0x2d)
    };

    /// <summary>The whole planet laid out flat. Opposite edges are really joined.</summary>
    public static byte[] Flat(HexWorld world, int level, int size)
    {
        double scale = (2 * world.Radius + 1.6) / size;
        return Draw(world, level, size, size, (x, y) =>
        {
            var spot = new Complex((x - size / 2.0) * scale, (size / 2.0 - y) * scale);
            Hex hex = Hex.At(spot * Complex.Pow(new Hex(2, 1).Position, level - 1));
            return world.Planet.Wrap(level, hex).Hex == hex ? spot : null;
        });
    }

    /// <summary>The planet on a ball, showing this far from a spot.</summary>
    public static byte[] Ball(HexWorld world, int level, Complex centre, double reach, int size)
    {
        double ball = world.Planet.BallRadius, half = ball * Math.Sin(reach / ball) * 1.04;
        return Draw(world, level, size, size, (x, y) =>
        {
            var seen = new Complex((x / size * 2 - 1) * half, (1 - y / size * 2) * half);
            double across = seen.Magnitude / ball;
            return across >= 1 ? null : across < 1e-6 ? centre : centre + seen * (Math.Asin(across) / across);
        });
    }

    private sealed record Look((byte R, byte G, byte B) Colour, PlanetCell[] Chain);

    private static byte[] Draw(HexWorld world, int level, int width, int height, Func<double, double, Complex?> spotAt)
    {
        var looks = new Dictionary<PlanetCell, Look>();
        Land[]? lands = null; // the whole level at once, once a picture needs more than a few hexes
        Look LookOf(PlanetCell cell)
        {
            if (looks.TryGetValue(cell, out Look? known)) return known;
            var chain = new PlanetCell[level]; // the hex and everything it's inside, level 1 first
            chain[level - 1] = cell;
            for (int i = level - 2; i >= 0; i--) chain[i] = world.Planet.Parent(chain[i + 1]);
            if (lands == null && looks.Count > 2000 && world.Planet.CountAt(level) <= 1_000_000) lands = world.LandsOn(level);
            Land land = lands != null ? lands[world.Planet.NumberOf(cell)] : world.TerrainAt(cell).Land;
            return looks[cell] = new Look(Colour(land), chain);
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
                Put(x, y, here == null ? Outside : Darken(here.Colour, dark));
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
