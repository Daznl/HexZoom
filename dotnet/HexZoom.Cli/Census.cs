using System.Globalization;
using System.Text;

namespace HexZoom.Cli;

/// <summary>
/// Counts what a planet's land is like, so a made-up world can be held up against the real Earth. Everything is counted on
/// level 3 hexes. The Earth's own figures come from dotnet/earth/earth.py, which cuts the real Earth's height, warmth and rain into
/// as many hexes as a radius 30 world has and puts them through the same land rules and this same count.
/// </summary>
public sealed class Census
{
    private const int Near = 3; // how many hexes away still counts as next to

    /// <summary>The real Earth's figures, in the order of Figures(). Print them again with: hexzoom compare --earth FILE</summary>
    private static readonly double[] Earth =
    {
        30.0, 4.0, -14.7, -0.9, 14.9, 26.6, 69.0, 224.0, 508.0, 1066.0, 1768.0, 12.2, 4.0, 6.2, 7.6, 0.0, 0.0, 1.2, 10.0, 2.0, 7.6,
        16.5, 6.3, 4.5, 14.0, 23.5, 5.3, 4.8, 8.6, 135.0, 111.0, 0.6, 14.2, 15.1, 11.6, 16.5, 364.0, 1402.0, 32.8, 11.4,
        3.4, 30.0, 11.5,
        // Not from earth.py, whose hexes are too big to see a beach: Luijendijk 2018 (satellite pictures) and Young & Carilli 2019.
        31.0, 52.0
    };

    private readonly Land[] _lands;
    private readonly int[] _nb; // hex n's neighbour in direction d at 6n + d
    public int LandCount { get; }

    private readonly int[] _warmths, _rains; // of the land, sorted
    private readonly int[] _heights; // of the surface: the sea counts as 0
    private readonly bool[] _rivers; // whether one is shown in each hex
    private readonly (double Beaches, double Cliffs)? _coast; // how much of the coast has them, as percentages

    /// <summary>
    /// Counts a made-up world. The Earth's figures know nothing of beaches, so here a hex the waves have covered with sand counts as the
    /// low land it would be without it, not as desert.
    /// </summary>
    public static Census Of(WorldMap map)
    {
        const int L = WorldMap.SimLevel;
        Land[] lands = map.Lands[L].Select((land, c) => land == Land.Sand && (map.Shores[L][c] & 3) == 2
            && !WorldMap.IsDesert(map.Temperatures[L][c], map.Rains[L][c]) ? Land.LowLand : land).ToArray();
        return new Census(lands, map.Neighbours[L], map.Temperatures[L], map.Rains[L], map.Surfaces[L],
            map.Rivers[L].Select(r => r != 0).ToArray(), Coast(map));
    }

    /// <summary>How much of the line between land and sea has a beach, leaving out ice, and how much has a cliff. They can have both.</summary>
    private static (double Beaches, double Cliffs) Coast(WorldMap map)
    {
        const int L = WorldMap.Deepest;
        int all = 0, ice = 0, beaches = 0, cliffs = 0;
        for (int c = 0; c < map.Lands[L].Length; c++)
        {
            if (map.Waters[L][c] is WaterKind.Ocean or WaterKind.Lake) continue;
            for (int d = 0; d < 6; d++)
            {
                int sea = map.Neighbours[L][c * 6 + d];
                if (map.Waters[L][sea] != WaterKind.Ocean) continue;
                all++;
                if ((map.Shores[L][c] & 16) != 0) cliffs++;
                if (map.Lands[L][c] == Land.IceCap) ice++;
                else if ((map.Shores[L][sea] & 3) != 0) beaches++;
            }
        }
        return (100.0 * beaches / Math.Max(1, all - ice), 100.0 * cliffs / Math.Max(1, all));
    }

    public Census(Land[] lands, int[] neighbours, int[] temperatures, int[] rains, int[] heights, bool[] rivers,
        (double Beaches, double Cliffs)? coast = null)
    {
        _coast = coast;
        _lands = lands;
        _heights = heights.Select(h => Math.Max(h, 0)).ToArray();
        _rivers = rivers;
        _warmths = temperatures.Where((_, c) => IsLand(lands[c])).OrderBy(t => t).ToArray();
        _rains = rains.Where((_, c) => IsLand(lands[c])).OrderBy(r => r).ToArray();
        _nb = neighbours;
        LandCount = lands.Count(IsLand);
    }

    private static bool IsLand(Land land) => land > Land.ShallowWater;
    private static bool IsDesert(Land land) => land is Land.Sand or Land.Dunes;

    private double Share(Func<Land, bool> which) => 100.0 * _lands.Count(which) / Math.Max(1, LandCount);

    /// <summary>How much of the land between two heights has a river, leaving out ice.</summary>
    private double Rivers(int from, int to)
    {
        int[] land = Enumerable.Range(0, _lands.Length)
            .Where(c => IsLand(_lands[c]) && _lands[c] != Land.IceCap && _heights[c] >= from && _heights[c] < to).ToArray();
        return 100.0 * land.Count(c => _rivers[c]) / Math.Max(1, land.Length);
    }

    /// <summary>The ground that isn't ice, and from its highest to its lowest spot in each hex and the 6 round it, in metres.</summary>
    private (int[] Ground, int[] Relief) Relief()
    {
        int[] ground = Enumerable.Range(0, _lands.Length).Where(c => IsLand(_lands[c]) && _lands[c] != Land.IceCap).ToArray();
        var relief = new int[_lands.Length];
        foreach (int c in ground)
        {
            int low = _heights[c], high = low;
            for (int d = 0; d < 6; d++)
            {
                int other = _heights[_nb[c * 6 + d]];
                low = Math.Min(low, other);
                high = Math.Max(high, other);
            }
            relief[c] = high - low;
        }
        return (ground, relief);
    }

    private static double At(int[] sorted, int percent) => sorted.Length == 0 ? 0 : sorted[sorted.Length * percent / 100];

    /// <summary>The sizes of the joined-up patches of some kind of land, biggest first.</summary>
    private List<int> Patches(Func<Land, bool> which) => Patches(c => which(_lands[c]));

    private List<int> Patches(Func<int, bool> which)
    {
        var seen = new bool[_lands.Length];
        var sizes = new List<int>();
        var queue = new Queue<int>();
        for (int start = 0; start < _lands.Length; start++)
        {
            if (seen[start] || !which(start)) continue;
            seen[start] = true;
            queue.Enqueue(start);
            int size = 0;
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                size++;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[cell * 6 + d];
                    if (seen[next] || !which(next)) continue;
                    seen[next] = true;
                    queue.Enqueue(next);
                }
            }
            sizes.Add(size);
        }
        sizes.Sort((a, b) => b - a);
        return sizes;
    }

    /// <summary>The sizes of the patches of lighter sea with nothing but deep sea round them: no land touches them.</summary>
    private List<int> Banks()
    {
        // Spread out from the land through the lighter water; what's never reached is out at sea.
        bool[] joined = _lands.Select(IsLand).ToArray();
        var queue = new Queue<int>(Enumerable.Range(0, _lands.Length).Where(c => joined[c]));
        while (queue.Count > 0)
        {
            int cell = queue.Dequeue();
            for (int d = 0; d < 6; d++)
            {
                int next = _nb[cell * 6 + d];
                if (joined[next] || _lands[next] == Land.DeepWater) continue;
                joined[next] = true;
                queue.Enqueue(next);
            }
        }
        return Patches(c => !joined[c] && _lands[c] != Land.DeepWater);
    }

    /// <summary>How much of one kind of land has another kind close by, as a percentage.</summary>
    private double Beside(Func<Land, bool> which, Func<Land, bool> other)
    {
        bool[] near = _lands.Select(other).ToArray();
        for (int step = 0; step < Near; step++)
        {
            var wider = (bool[])near.Clone();
            for (int i = 0; i < _nb.Length; i++) if (near[_nb[i]]) wider[i / 6] = true;
            near = wider;
        }
        int all = 0, beside = 0;
        for (int c = 0; c < _lands.Length; c++)
        {
            if (!which(_lands[c])) continue;
            all++;
            if (near[c]) beside++;
        }
        return 100.0 * beside / Math.Max(1, all);
    }

    public List<(string Name, double Value)> Figures()
    {
        List<int> deserts = Patches(IsDesert), masses = Patches(IsLand), ice = Patches(l => l == Land.IceCap);
        double land = Math.Max(1, LandCount), water = Math.Max(1, _lands.Length - LandCount);
        List<int> banks = Banks();
        var (ground, relief) = Relief();
        int[] tall = ground.Select(c => _heights[c]).OrderBy(h => h).ToArray();
        double Ground(Func<int, bool> which) => 100.0 * ground.Count(which) / Math.Max(1, ground.Length);
        var figures = new List<(string, double)>
        {
            ("Land, % of the planet", 100.0 * LandCount / _lands.Length),
            ("Landmasses bigger than 1% of the planet", masses.Count(s => s * 100 >= _lands.Length)),
            ("Warmth: a tenth of the land is below, C", At(_warmths, 10) / 10),
            ("  a quarter below", At(_warmths, 25) / 10),
            ("  half below", At(_warmths, 50) / 10),
            ("  a tenth above", At(_warmths, 90) / 10),
            ("Rain: a tenth of the land has under, mm", At(_rains, 10)),
            ("  a quarter under", At(_rains, 25)),
            ("  half under", At(_rains, 50)),
            ("  a quarter over", At(_rains, 75)),
            ("  a tenth over", At(_rains, 90)),
            ("Desert, % of the land", Share(IsDesert)),
            ("  deserts bigger than 0.5% of the land", deserts.Count(s => s * 200 >= land)),
            ("  the biggest, % of the land", deserts.Count > 0 ? 100 * deserts[0] / land : 0),
            ("  desert in specks (under 0.1% of the land), %", 100.0 * deserts.Where(s => s * 1000 < land).Sum() / Math.Max(1, deserts.Sum())),
            ("  desert beside ice, %", Beside(IsDesert, l => l == Land.IceCap)),
            ("  desert beside tundra, %", Beside(IsDesert, l => l == Land.Tundra)),
            ("  desert beside forest or jungle, %", Beside(IsDesert, l => l is Land.Forest or Land.Jungle)),
            ("Ice, % of the land", Share(l => l == Land.IceCap)),
            ("  ice sheets bigger than 0.5% of the land", ice.Count(s => s * 200 >= land)),
            ("Tundra, % of the land", Share(l => l == Land.Tundra)),
            ("Forest, % of the land", Share(l => l == Land.Forest)),
            ("Jungle, % of the land", Share(l => l == Land.Jungle)),
            ("Swamp, % of the land", Share(l => l == Land.Swamp)),
            ("Grassland (Land, LowLand), % of the land", Share(l => l is Land.Land or Land.LowLand)),
            ("Hill and HighLand, % of the land", Share(l => l is Land.Hill or Land.HighLand)),
            ("Mountain and Peak, % of the land", Share(l => l is Land.Mountain or Land.Peak)),
            ("Shallow sea and lakes, % of the water", 100.0 * _lands.Count(l => l == Land.ShallowWater) / water),
            ("Middling sea, % of the water", 100.0 * _lands.Count(l => l == Land.Water) / water),
            ("Lighter patches with deep sea all round", banks.Count),
            ("  of those, dots of 1 to 5 hexes", banks.Count(s => s <= 5)),
            ("  all of them, % of the water", 100.0 * banks.Sum() / water),
            ("With a river, % of the land that isn't ice", Rivers(int.MinValue, int.MaxValue)),
            ("  under 500 m", Rivers(int.MinValue, 500)),
            ("  500 to 1500 m", Rivers(500, 1500)),
            ("  over 1500 m", Rivers(1500, int.MaxValue)),
            ("Height: half the land that isn't ice is below, m", At(tall, 50)),
            ("  a tenth of it is over", At(tall, 90)),
            ("Plains: under 500 m, under 150 m of relief, %", Ground(c => _heights[c] < 500 && relief[c] < 150)),
            ("Plateaus: over 500 m, under 300 m of relief, %", Ground(c => _heights[c] >= 500 && relief[c] < 300)),
            ("  over 1000 m", Ground(c => _heights[c] >= 1000 && relief[c] < 300)),
            ("Hilly: 300 to 900 m of relief, %", Ground(c => relief[c] >= 300 && relief[c] < 900)),
            ("Mountainous: over 900 m of relief, %", Ground(c => relief[c] >= 900)),
        };
        if (_coast is { } coast)
        {
            figures.Add(("Beaches, % of the coast that isn't ice", coast.Beaches));
            figures.Add(("Cliffs, % of the coast", coast.Cliffs));
        }
        return figures;
    }

    /// <summary>The figures beside the Earth's.</summary>
    public string Compare()
    {
        var text = new StringBuilder($"{"",-50}{"here",8}{"Earth",8}\n");
        var figures = Figures();
        for (int i = 0; i < figures.Count; i++)
            text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{figures[i].Name,-50}{figures[i].Value,8:0.0}{(i < Earth.Length ? Earth[i] : 0),8:0.0}"));
        return text.ToString();
    }
}
