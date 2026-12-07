using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace HexZoom.Cli;

/// <summary>Draws the planet as a picture, north up.</summary>
public static class PngMap
{
    private static readonly (byte R, byte G, byte B) Outside = (24, 26, 32);

    // Average colours of the Unity sprites, nudged apart where two sprites are nearly identical.
    private static (byte R, byte G, byte B) Colour(Land land) => land switch
    {
        Land.DeepWater => (0x19, 0x55, 0x69),
        Land.Water => (0x34, 0x7a, 0x7f),
        Land.ShallowWater => (0x53, 0x83, 0x82),
        Land.Sand => (0xd7, 0xaf, 0x7e),
        Land.Dunes => (0xc2, 0x92, 0x5c),
        Land.LowLand => (0x93, 0xa6, 0x4c),
        Land.Land => (0x83, 0x92, 0x34),
        Land.Hill => (0x6a, 0x74, 0x28),
        Land.HighLand => (0xa0, 0x84, 0x5c),
        Land.Mountain => (0x6f, 0x52, 0x36),
        Land.Peak => (0x54, 0x3d, 0x2a),
        _ => (0xe6, 0xec, 0xf0)
    };

    /// <summary>The whole planet laid out flat, twice as wide as it is tall.</summary>
    public static byte[] Unrolled(HexWorld world, int level, int width) => Draw(world, level, width, width / 2, (x, y) =>
        Globe.Direction(Math.PI * (0.5 - y / (width / 2.0)), 2 * Math.PI * (x / width - 0.5)));

    /// <summary>The globe seen from above a point. The angle is how much of it fits: 90 degrees is the whole disc.</summary>
    public static byte[] FromSpace(HexWorld world, int level, Vector3 centre, double angle, int size)
    {
        Vector3 east = Vector3.Cross(Vector3.UnitY, centre);
        east = east.Length() < 0.001f ? Vector3.UnitX : Vector3.Normalize(east);
        Vector3 north = Vector3.Cross(centre, east);
        double reach = Math.Sin(angle) * 1.04;
        return Draw(world, level, size, size, (x, y) =>
        {
            float right = (float)((x / size * 2 - 1) * reach), up = (float)((1 - y / size * 2) * reach);
            float depth = 1 - right * right - up * up;
            return depth < 0 ? null : east * right + north * up + centre * MathF.Sqrt(depth);
        });
    }

    private sealed record Look((byte R, byte G, byte B) Colour, GlobeCell[] Chain);

    private static byte[] Draw(HexWorld world, int level, int width, int height, Func<double, double, Vector3?> spotAt)
    {
        var looks = new Dictionary<GlobeCell, Look>();
        Look LookOf(GlobeCell cell)
        {
            if (looks.TryGetValue(cell, out Look? known)) return known;
            var chain = new GlobeCell[level]; // the hex and everything it's inside, level 1 first
            chain[level - 1] = cell;
            for (int i = level - 2; i >= 0; i--) chain[i] = world.Globe.Parent(chain[i + 1]);
            return looks[cell] = new Look(Colour(world.TerrainAt(cell).Land), chain);
        }

        var spots = new Vector3?[width * height];
        var grid = new Look?[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if ((spots[y * width + x] = spotAt(x + 0.5, y + 0.5)) is { } spot)
                    grid[y * width + x] = LookOf(world.Globe.At(level, spot));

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
            if (edit.Name == null || !HexAddress.TryParse(key, out HexAddress? address) || world.Globe.Find(address!) is not { } cell) continue;
            Vector3 place = world.Globe.Position(cell);
            int best = -1;
            double nearest = world.Globe.WidestStep(level);
            for (int i = 0; i < spots.Length; i++)
                if (spots[i] is { } spot && Pathfinder.Angle(spot, place) is var away && away < nearest) { nearest = away; best = i; }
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
