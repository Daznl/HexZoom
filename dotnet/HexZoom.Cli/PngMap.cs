using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace HexZoom.Cli;

/// <summary>Draws part of a level, turned like the Unity camera so every level shows the world the same way up.</summary>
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

    public static byte[] Render(HexWorld world, int level, Complex centre, double hexesAcross, int size)
    {
        double scale = size / hexesAcross;
        Complex turn = Complex.FromPolarCoordinates(1 / scale, Hex.Turn(level));
        var seen = new Dictionary<Hex, (byte R, byte G, byte B)?>();
        var named = new List<Complex>();
        foreach (var (key, edit) in world.Edits)
        {
            if (edit.Name == null || !HexAddress.TryParse(key, out HexAddress? place) || place!.Level > level) continue;
            while (place.Level < level) place = place.Child(0);
            named.Add(place.Hex.Position);
        }

        (byte R, byte G, byte B)? ColourAt(Hex hex)
        {
            if (seen.TryGetValue(hex, out var known)) return known;
            HexAddress address = HexAddress.Of(hex, level);
            return seen[hex] = world.Contains(address) ? Colour(world.TerrainAt(address).Land) : null;
        }

        var pixels = new byte[size * size * 3];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Complex point = centre + new Complex(x - size / 2.0 + 0.5, size / 2.0 - y - 0.5) * turn;
                Hex hex = Hex.At(point);
                var colour = Outside;
                if (ColourAt(hex) is { } land) colour = Darken(land, EdgeStrength(hex, point - hex.Position, level, scale));
                foreach (Complex place in named)
                {
                    double distance = Complex.Abs(point - place) * scale;
                    if (distance < 8) colour = distance < 5.5 ? ((byte)220, (byte)40, (byte)50) : ((byte)255, (byte)255, (byte)255);
                }
                int i = (y * size + x) * 3;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = colour;
            }
        return Encode(pixels, size);
    }

    /// <summary>How dark the line here is: nothing inside a hex, faint between hexes, heavy between level 1 regions.</summary>
    private static double EdgeStrength(Hex hex, Complex offset, int level, double scale)
    {
        int direction = (int)Math.Round(offset.Phase / (Math.PI / 3) + 6) % 6;
        double toEdge = (0.5 - (offset * Complex.FromPolarCoordinates(1, -direction * Math.PI / 3)).Real) * scale;
        if (toEdge > 2) return 0;

        Hex a = hex, b = hex.Neighbor((HexDirection)direction);
        int levelsOut = 0; // how far out before the two sides are the same hex
        while (a != b && levelsOut < level) { a = a.Parent; b = b.Parent; levelsOut++; }
        if (a != b || levelsOut == level) return 0.9;
        if (levelsOut == 1) return scale >= 8 && toEdge < 0.6 ? 0.22 : 0;
        if (levelsOut == 2) return scale >= 5 && toEdge < 0.8 ? 0.4 : 0;
        return toEdge < 1.1 ? 0.6 : 0;
    }

    private static (byte R, byte G, byte B) Darken((byte R, byte G, byte B) c, double strength) =>
        ((byte)(c.R * (1 - strength)), (byte)(c.G * (1 - strength)), (byte)(c.B * (1 - strength)));

    private static byte[] Encode(byte[] rgb, int size)
    {
        using var body = new MemoryStream();
        using (var zip = new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < size; y++)
            {
                zip.WriteByte(0); // no row filter
                zip.Write(rgb, y * size * 3, size * 3);
            }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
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
