using System;
using System.Collections.Generic;
using System.Linq;

namespace HexZoom
{
    // New values go on the end: worlds and the Godot game store these by name or number.
    public enum Biome { Mountain, Plains, Desert, Water, Forest, Swamp }
    public enum Altitude { Low, Middle, High }
    public enum HighLow { Low, High }

    public enum Land
    {
        DeepWater, Water, ShallowWater, Sand, Dunes, LowLand, Land, Hill, HighLand, Mountain, Peak, IceCap, Forest, Swamp,
        Jungle, Tundra
    }

    /// <summary>What lies under a hex, from the rocks it's made of (see WorldMap). Better ones come later in the list.</summary>
    public enum Resource { None, Marble, Salt, Coal, Iron, Tin, Copper, Oil, Silver, Gold, Gems }

    /// <summary>What water covers a hex. A dry lake is the floor of a basin the rain can't fill: land, often salty.</summary>
    public enum WaterKind { None, Ocean, Lake, DryLake }

    /// <summary>Everything the generator worked out about one hex, besides its land.</summary>
    public readonly struct Ground
    {
        /// <summary>Metres above sea level of the ground, or of the bottom of the sea or lake.</summary>
        public int Height { get; }
        /// <summary>Metres above sea level of the water's surface: 0 for the sea, a lake's own level, or the ground.</summary>
        public int Surface { get; }
        public WaterKind Water { get; }
        /// <summary>Average over the year, in tenths of a degree Celsius.</summary>
        public int Temperature { get; }
        /// <summary>Rain and snow in a year, in millimetres.</summary>
        public int Rain { get; }
        /// <summary>Which of the 6 sides a river runs through (bit d for direction d), 0 if none.</summary>
        public int RiverSides { get; }
        /// <summary>0 a stream, 1 a river, 2 a big river, 3 a great river. Only means something if RiverSides isn't 0.</summary>
        public int RiverSize { get; }
        public Resource Resource { get; }
        /// <summary>What the waves do here: see WorldMap.Shores.</summary>
        public int Shore { get; }
        /// <summary>How much sand lies on the shore: 0 none, 1 a beach, 2 plenty.</summary>
        public int Sand => Shore & 3;
        /// <summary>How strong the waves are on the sea or the shore, 0 to 3.</summary>
        public int Waves => Shore >> 2 & 3;
        public bool Cliff => (Shore & 16) != 0;

        public Ground(int height, int surface, WaterKind water, int temperature, int rain, int river, Resource resource, int shore)
        {
            Height = height;
            Surface = surface;
            Water = water;
            Temperature = temperature;
            Rain = rain;
            RiverSides = river & 63;
            RiverSize = river >> 6;
            Resource = resource;
            Shore = shore;
        }
    }

    public readonly struct Terrain
    {
        public Biome Biome { get; }
        public Altitude? Altitude { get; }
        public HighLow? HighLow { get; }
        public Land Land { get; }

        public Terrain(Biome biome, Altitude? altitude, HighLow? highLow, Land land)
        {
            Biome = biome;
            Altitude = altitude;
            HighLow = highLow;
            Land = land;
        }

        public bool IsWater => Land <= Land.ShallowWater;
    }

    /// <summary>
    /// What each biome looks like. For water, Low is the deep ocean and High the shallows by the shore.
    /// The Godot game has a copy of these tables in hex_world.gd.
    /// </summary>
    public static class TerrainRules
    {
        /// <summary>How a hex above level 4 looks, before individual land types are rolled.</summary>
        public static Land Overview(Biome biome, Altitude? altitude) => (biome, altitude) switch
        {
            (Biome.Mountain, Altitude.Low) => Land.HighLand,
            (Biome.Mountain, Altitude.High) => Land.Peak,
            (Biome.Mountain, _) => Land.Mountain,
            (Biome.Plains, Altitude.Low) => Land.LowLand,
            (Biome.Plains, Altitude.High) => Land.Hill,
            (Biome.Plains, _) => Land.Land,
            (Biome.Desert, Altitude.Middle) => Land.Dunes,
            (Biome.Desert, Altitude.High) => Land.HighLand,
            (Biome.Desert, _) => Land.Sand,
            (Biome.Water, Altitude.Low) => Land.DeepWater,
            (Biome.Water, Altitude.High) => Land.ShallowWater,
            (Biome.Water, _) => Land.Water,
            (Biome.Forest, Altitude.High) => Land.Hill,
            (Biome.Forest, _) => Land.Forest,
            (Biome.Swamp, Altitude.High) => Land.LowLand,
            _ => Land.Swamp
        };

        private static readonly Dictionary<(Biome, Altitude, HighLow), (Land Land, int Weight)[]> Weights =
            new Dictionary<(Biome, Altitude, HighLow), (Land, int)[]>
            {
                [(Biome.Mountain, Altitude.Low, HighLow.Low)] = new[] { (Land.HighLand, 80), (Land.Hill, 20) },
                [(Biome.Mountain, Altitude.Low, HighLow.High)] = new[] { (Land.HighLand, 70), (Land.Mountain, 30) },
                [(Biome.Mountain, Altitude.Middle, HighLow.Low)] = new[] { (Land.Mountain, 70), (Land.HighLand, 30) },
                [(Biome.Mountain, Altitude.Middle, HighLow.High)] = new[] { (Land.Mountain, 80), (Land.Peak, 20) },
                [(Biome.Mountain, Altitude.High, HighLow.Low)] = new[] { (Land.Peak, 70), (Land.Mountain, 30) },
                [(Biome.Mountain, Altitude.High, HighLow.High)] = new[] { (Land.Peak, 50), (Land.IceCap, 50) },
                [(Biome.Plains, Altitude.Low, HighLow.Low)] = new[] { (Land.LowLand, 70), (Land.Land, 30) },
                [(Biome.Plains, Altitude.Low, HighLow.High)] = new[] { (Land.Land, 60), (Land.LowLand, 40) },
                [(Biome.Plains, Altitude.Middle, HighLow.Low)] = new[] { (Land.Land, 80), (Land.LowLand, 10), (Land.Forest, 10) },
                [(Biome.Plains, Altitude.Middle, HighLow.High)] = new[] { (Land.Land, 75), (Land.Hill, 15), (Land.Forest, 10) },
                [(Biome.Plains, Altitude.High, HighLow.Low)] = new[] { (Land.Hill, 60), (Land.Land, 40) },
                [(Biome.Plains, Altitude.High, HighLow.High)] = new[] { (Land.Hill, 80), (Land.Land, 15), (Land.HighLand, 5) },
                [(Biome.Desert, Altitude.Low, HighLow.Low)] = new[] { (Land.Sand, 90), (Land.LowLand, 10) },
                [(Biome.Desert, Altitude.Low, HighLow.High)] = new[] { (Land.Sand, 70), (Land.Dunes, 30) },
                [(Biome.Desert, Altitude.Middle, HighLow.Low)] = new[] { (Land.Dunes, 50), (Land.Sand, 50) },
                [(Biome.Desert, Altitude.Middle, HighLow.High)] = new[] { (Land.Dunes, 80), (Land.Sand, 20) },
                [(Biome.Desert, Altitude.High, HighLow.Low)] = new[] { (Land.HighLand, 60), (Land.Dunes, 40) },
                [(Biome.Desert, Altitude.High, HighLow.High)] = new[] { (Land.HighLand, 80), (Land.Mountain, 20) },
                [(Biome.Water, Altitude.Low, HighLow.Low)] = new[] { (Land.DeepWater, 95), (Land.Water, 5) },
                [(Biome.Water, Altitude.Low, HighLow.High)] = new[] { (Land.DeepWater, 80), (Land.Water, 20) },
                [(Biome.Water, Altitude.Middle, HighLow.Low)] = new[] { (Land.Water, 90), (Land.DeepWater, 10) },
                [(Biome.Water, Altitude.Middle, HighLow.High)] = new[] { (Land.Water, 80), (Land.ShallowWater, 20) },
                [(Biome.Water, Altitude.High, HighLow.Low)] = new[] { (Land.ShallowWater, 85), (Land.Water, 15) },
                [(Biome.Water, Altitude.High, HighLow.High)] = new[] { (Land.ShallowWater, 95), (Land.Water, 5) },
                [(Biome.Forest, Altitude.Low, HighLow.Low)] = new[] { (Land.Forest, 70), (Land.LowLand, 20), (Land.Swamp, 10) },
                [(Biome.Forest, Altitude.Low, HighLow.High)] = new[] { (Land.Forest, 80), (Land.Land, 20) },
                [(Biome.Forest, Altitude.Middle, HighLow.Low)] = new[] { (Land.Forest, 85), (Land.Land, 15) },
                [(Biome.Forest, Altitude.Middle, HighLow.High)] = new[] { (Land.Forest, 90), (Land.Hill, 10) },
                [(Biome.Forest, Altitude.High, HighLow.Low)] = new[] { (Land.Forest, 60), (Land.Hill, 40) },
                [(Biome.Forest, Altitude.High, HighLow.High)] = new[] { (Land.Hill, 60), (Land.Forest, 40) },
                [(Biome.Swamp, Altitude.Low, HighLow.Low)] = new[] { (Land.Swamp, 70), (Land.ShallowWater, 15), (Land.LowLand, 15) },
                [(Biome.Swamp, Altitude.Low, HighLow.High)] = new[] { (Land.Swamp, 80), (Land.LowLand, 20) },
                [(Biome.Swamp, Altitude.Middle, HighLow.Low)] = new[] { (Land.Swamp, 60), (Land.LowLand, 40) },
                [(Biome.Swamp, Altitude.Middle, HighLow.High)] = new[] { (Land.Swamp, 50), (Land.Forest, 30), (Land.LowLand, 20) },
                [(Biome.Swamp, Altitude.High, HighLow.Low)] = new[] { (Land.LowLand, 60), (Land.Swamp, 40) },
                [(Biome.Swamp, Altitude.High, HighLow.High)] = new[] { (Land.LowLand, 50), (Land.Forest, 30), (Land.Land, 20) },
            };

        /// <summary>The biome a generated land belongs to, for edits that start from it.</summary>
        public static Biome BiomeOf(Land land) => land switch
        {
            Land.DeepWater or Land.Water or Land.ShallowWater => Biome.Water,
            Land.Sand or Land.Dunes => Biome.Desert,
            Land.Hill or Land.HighLand or Land.Mountain or Land.Peak or Land.IceCap => Biome.Mountain,
            Land.Forest or Land.Jungle => Biome.Forest,
            Land.Swamp => Biome.Swamp,
            _ => Biome.Plains,
        };

        /// <summary>A generated land's altitude: for water how deep (Low is deep), for land how high the ground is.</summary>
        public static Altitude AltitudeOf(Land land, int height) => land switch
        {
            Land.DeepWater => Altitude.Low,
            Land.Water => Altitude.Middle,
            Land.ShallowWater => Altitude.High,
            _ => height < 300 ? Altitude.Low : height < 1500 ? Altitude.Middle : Altitude.High,
        };

        // How high each land stands when it's put somewhere the generator made something else: the lowest and highest, in metres.
        // For water, how deep it is.
        private static readonly (int Low, int High)[] Stands =
        {
            (300, 300), (80, 80), (10, 10), (10, 1000), (40, 1000), (20, 500), (60, 1200), (500, 1800), (1000, 2500), (2200, 4400),
            (4500, 9000), (50, 9000), (60, 1800), (10, 300), (60, 1200), (50, 2000)
        };

        /// <summary>
        /// The ground where an edit shows another land than the generator made. Land is raised or lowered just enough to suit
        /// it, so a peak painted in the sea stands out of it. Water put on land lies at the height the land was.
        /// </summary>
        public static Ground Reshape(Ground ground, Land made, Land shown)
        {
            if (made == shown || (made <= Land.ShallowWater && shown <= Land.ShallowWater)) return ground;
            var (low, high) = Stands[(int)shown];
            bool wet = shown <= Land.ShallowWater;
            int surface = wet ? ground.Surface : Math.Clamp(ground.Surface, low, high);
            return new Ground(wet ? surface - low : surface, surface, wet ? WaterKind.Lake : WaterKind.None, ground.Temperature,
                ground.Rain, (byte)(ground.RiverSides | ground.RiverSize << 6), ground.Resource, ground.Shore);
        }

        public static IReadOnlyList<(Land Land, int Weight)> Options(Biome biome, Altitude altitude, HighLow highLow) =>
            Weights[(biome, altitude, highLow)];

        public static Land Roll(Biome biome, Altitude altitude, HighLow highLow, ulong random)
        {
            var options = Weights[(biome, altitude, highLow)];
            int roll = (int)(random % (ulong)options.Sum(o => o.Weight));
            foreach (var option in options)
            {
                roll -= option.Weight;
                if (roll < 0) return option.Land;
            }
            throw new InvalidOperationException("Weights did not cover the roll.");
        }
    }
}
