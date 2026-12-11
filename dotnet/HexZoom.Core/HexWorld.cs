using System;
using System.Collections.Generic;
using System.Linq;

namespace HexZoom
{
    /// <summary>A hand-made change to one hex. Terrain changes also apply to everything inside it.</summary>
    public sealed class HexEdit
    {
        public string? Name { get; set; }
        public string? Note { get; set; }
        public Biome? Biome { get; set; }
        public Altitude? Altitude { get; set; }
        public HighLow? HighLow { get; set; }
        public Land? Land { get; set; }

        public bool IsEmpty => Name == null && Note == null && Biome == null && Altitude == null && HighLow == null && Land == null;
    }

    /// <summary>
    /// A world is just a seed and a list of edits. Every hex is worked out from its address when asked for,
    /// so nothing has to be generated or cached up front.
    /// </summary>
    public sealed class HexWorld
    {
        public const int MaxLevels = 8;
        public const int MaxRadius = 40;
        public const int NewRadius = 30; // for new worlds. Files without a radius are from when it was always 5.

        public int Seed { get; set; }

        /// <summary>How many rings of level 1 hexes there are round hex 0. 5 makes 91 and 30 makes 2,791.</summary>
        public int Radius { get; set; } = 5;
        public int Levels { get; set; } = 4;
        public Dictionary<string, HexEdit> Edits { get; set; } = new Dictionary<string, HexEdit>();

        private Planet? _planet;
        public Planet Planet => _planet?.Radius == Radius ? _planet : _planet = new Planet(Radius);

        public bool Contains(HexAddress address) => address.Level <= Levels && Planet.Find(address) != null;

        public Terrain TerrainAt(PlanetCell cell) => TerrainAt(Planet.AddressOf(cell));

        public HexEdit? EditAt(HexAddress address) => Edits.TryGetValue(address.ToString(), out HexEdit? edit) ? edit : null;

        /// <summary>A hex's biome. Quicker than <see cref="TerrainAt(HexAddress)"/>, which also smooths the land.</summary>
        public Biome BiomeAt(HexAddress address) => RawTerrainAt(address, out _).Biome;

        /// <summary>The level whose land is smoothed (see <see cref="Vote"/>). Deeper levels inherit it.</summary>
        public const int SmoothLevel = 4;

        /// <summary>
        /// The land comes from the generated world (see <see cref="WorldMap"/>), and edits override it: the deepest edit wins.
        /// Inside a biome, altitude or high/low edit, land is rolled from those the old way instead, and smoothed.
        /// </summary>
        public Terrain TerrainAt(HexAddress address)
        {
            Terrain terrain = RawTerrainAt(address, out bool fixedLand);
            if (address.Level < SmoothLevel || fixedLand || Planet.Find(address.AncestorAt(SmoothLevel)) is not { } cell)
                return terrain;
            return new Terrain(terrain.Biome, terrain.Altitude, terrain.HighLow, SmoothedLand(cell));
        }

        /// <summary>
        /// The height, water, weather, river and resource the generator worked out for a hex. Edits only change the height and
        /// water, where they show another land: see TerrainRules.Reshape.
        /// </summary>
        public Ground GroundAt(HexAddress address) =>
            GroundAt(address.Level, Planet.NumberOf(Planet.Find(address)!.Value), TerrainAt(address).Land);

        /// <summary>The same, when the land it shows is already known.</summary>
        public Ground GroundAt(int level, long number, Land shown) =>
            TerrainRules.Reshape(Map.GroundAt(level, number), Map.LandAt(level, number), shown);

        /// <summary>
        /// A level 4 hex's land after both smoothing passes. The second pass looks at the first pass's answers for the
        /// hex and its neighbours, and those look at the rolled lands around them, so 19 hexes are rolled.
        /// </summary>
        private Land SmoothedLand(PlanetCell cell)
        {
            var rolled = new Dictionary<PlanetCell, (Land Land, bool Fixed)>();
            (Land Land, bool Fixed) Rolled(PlanetCell at)
            {
                if (!rolled.TryGetValue(at, out var known))
                    rolled[at] = known = (RawTerrainAt(Planet.AddressOf(at), out bool isFixed).Land, isFixed);
                return known;
            }
            Land First(PlanetCell at) => Rolled(at) is var (land, isFixed) && isFixed
                ? land : Vote(land, Planet.Neighbors(at).Select(n => Rolled(n).Land));
            return Vote(First(cell), Planet.Neighbors(cell).Select(First));
        }

        /// <summary>
        /// Every hex's land on a level, by number (see <see cref="Planet.NumberOf"/>). The same answers as
        /// <see cref="TerrainAt(HexAddress)"/>, but much quicker for a whole level, because each hex is rolled once.
        /// </summary>
        public Land[] LandsOn(int level)
        {
            int size = checked((int)Planet.CountAt(level));
            var lands = new Land[size];
            var isFixed = new bool[size];
            var cells = new PlanetCell[size];
            foreach (var (address, cell) in Planet.AllAt(level))
            {
                int n = (int)Planet.NumberOf(cell);
                lands[n] = RawTerrainAt(address, out isFixed[n]).Land;
                cells[n] = cell;
            }
            if (level < SmoothLevel) return lands;

            Land[] four = level == SmoothLevel ? lands : LandsOn(SmoothLevel);
            if (level == SmoothLevel)
            {
                var around = new int[size * 6];
                for (int n = 0; n < size; n++)
                {
                    int d = 0;
                    foreach (PlanetCell next in Planet.Neighbors(cells[n])) around[n * 6 + d++] = (int)Planet.NumberOf(next);
                }
                var fixedFour = isFixed;
                Land[] Pass(Land[] from)
                {
                    var to = new Land[size];
                    for (int n = 0; n < size; n++)
                        to[n] = fixedFour[n] ? from[n] : Vote(from[n], Enumerable.Range(n * 6, 6).Select(i => from[around[i]]));
                    return to;
                }
                return Pass(Pass(lands));
            }
            // Deeper levels take their level 4 hex's smoothed land, unless something deeper fixed their own.
            int below = (int)Math.Pow(7, level - SmoothLevel);
            for (int n = 0; n < size; n++)
                if (!isFixed[n]) lands[n] = four[n / below];
            return lands;
        }

        private static readonly int LandCount = Enum.GetValues(typeof(Land)).Length;

        /// <summary>
        /// One smoothing step for a hex. If at most one of its 6 neighbours has the same land, and at least 3 of them
        /// share another, it takes that one: the commonest, or the earlier land on a tie. Otherwise it keeps its own.
        /// </summary>
        public static Land Vote(Land own, IEnumerable<Land> around)
        {
            var counts = new int[LandCount];
            foreach (Land land in around) counts[(int)land]++;
            if (counts[(int)own] > 1) return own;
            int best = 0;
            for (int i = 1; i < LandCount; i++)
                if (counts[i] > counts[best]) best = i;
            return counts[best] >= 3 ? (Land)best : own;
        }

        /// <summary>
        /// Everything but the smoothing. fixedLand says the land isn't smoothed: it's generated or painted. Only land rolled
        /// inside a biome, altitude or high/low edit is.
        /// </summary>
        private Terrain RawTerrainAt(HexAddress address, out bool fixedLand)
        {
            WorldMap map = Map;
            Biome biome = default;
            Altitude? altitude = null;
            HighLow? highLow = null;
            Land? rolled = null, painted = null;
            bool edited = false; // a biome, altitude or high/low edit applies, so the land is rolled from those

            for (int level = 1; level <= address.Level; level++)
            {
                HexAddress at = address.AncestorAt(level);
                ulong random = Random(at);
                if (level == 3) highLow ??= (HighLow)((random >> 20) % 2);
                bool here = false;
                HexEdit? edit = EditAt(at);
                if (edit != null)
                {
                    if (edit.Biome != null || edit.Altitude != null || edit.HighLow != null)
                    {
                        if (!edited)
                        {
                            long number = Planet.NumberOf(Planet.Find(at)!.Value);
                            Land made = map.LandAt(level, number);
                            biome = TerrainRules.BiomeOf(made);
                            altitude = TerrainRules.AltitudeOf(made, map.GroundAt(level, number).Height);
                        }
                        biome = edit.Biome ?? biome;
                        altitude = edit.Altitude ?? altitude;
                        highLow = edit.HighLow ?? highLow;
                        painted = null;
                        edited = here = true;
                    }
                    painted = edit.Land ?? painted;
                }
                if (edited && (level == SmoothLevel || (here && level > SmoothLevel)))
                    rolled = TerrainRules.Roll(biome, altitude!.Value, highLow ?? HighLow.Low, random);
            }
            fixedLand = painted != null || !edited;
            if (edited) return new Terrain(biome, altitude, highLow, painted ?? rolled ?? TerrainRules.Overview(biome, altitude));

            long n = Planet.NumberOf(Planet.Find(address)!.Value);
            Land land = map.LandAt(address.Level, n);
            return new Terrain(TerrainRules.BiomeOf(land), TerrainRules.AltitudeOf(land, map.GroundAt(address.Level, n).Height), null,
                painted ?? land);
        }

        private WorldMap? _map;

        /// <summary>The generated world: rock, water, weather and land. Made when first needed.</summary>
        public WorldMap Map => _map != null && _map.Seed == Seed && _map.Radius == Radius ? _map : _map = new WorldMap(Seed, Planet);

        private ulong Random(HexAddress address)
        {
            ulong state = Mix((ulong)(uint)Seed);
            state = Mix(state ^ (ulong)address.Root);
            foreach (char petal in address.Petals) state = Mix(state ^ petal);
            return state;
        }

        // SplitMix64: the same answer on every machine, unlike string.GetHashCode or System.Random.
        internal static ulong Mix(ulong x)
        {
            unchecked
            {
                x += 0x9E3779B97F4A7C15;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EB;
                return x ^ (x >> 31);
            }
        }
    }
}
