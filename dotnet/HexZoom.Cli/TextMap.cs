using System.Text;

namespace HexZoom.Cli;

public static class TextMap
{
    public static readonly IReadOnlyDictionary<Land, char> Glyphs = new Dictionary<Land, char>
    {
        [Land.DeepWater] = '=', [Land.Water] = '~', [Land.ShallowWater] = '-', [Land.Sand] = '.', [Land.Dunes] = ':',
        [Land.LowLand] = ',', [Land.Land] = '"', [Land.Hill] = 'n', [Land.HighLand] = 'h', [Land.Mountain] = 'M',
        [Land.Peak] = 'A', [Land.IceCap] = '*', [Land.Forest] = 'f', [Land.Swamp] = 's',
        [Land.Jungle] = 'j', [Land.Tundra] = 't'
    };

    /// <summary>Lays hexes out as staggered rows, north at the top of that level's own grid.</summary>
    public static string Draw(IReadOnlyDictionary<Hex, string> cells)
    {
        int width = cells.Values.Max(c => c.Length);
        if (width % 2 == 0) width++;
        int half = (width + 1) / 2;
        int left = cells.Keys.Min(h => 2 * h.Q + h.R);

        var text = new StringBuilder();
        foreach (var row in cells.GroupBy(c => c.Key.R).OrderByDescending(g => g.Key))
        {
            var line = new StringBuilder();
            foreach (var (hex, label) in row.OrderBy(c => c.Key.Q))
            {
                int column = (2 * hex.Q + hex.R - left) * half;
                line.Append(' ', column - line.Length);
                int padding = (width - label.Length) / 2;
                line.Append(' ', padding).Append(label).Append(' ', width - label.Length - padding);
            }
            text.AppendLine(line.ToString().TrimEnd());
        }
        return text.ToString();
    }
}
