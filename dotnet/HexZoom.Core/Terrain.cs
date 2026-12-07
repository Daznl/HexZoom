using System;
using System.Collections.Generic;
using System.Linq;

namespace HexZoom
{
    public enum Biome { Mountain, Plains, Desert, Water }
    public enum Altitude { Low, Middle, High }
    public enum HighLow { Low, High }

    public enum Land
    {
        DeepWater, Water, ShallowWater, Sand, Dunes, LowLand, Land, Hill, HighLand, Mountain, Peak, IceCap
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
    }

    /// <summary>The terrain tables from the Unity project (LandTypeConfigs assets and SampleScene sprite mappings).</summary>
    public static class TerrainRules
    {
        /// <summary>How a hex above level 4 looks, before individual land types are rolled.</summary>
        public static Land Overview(Biome biome, Altitude? altitude) => (biome, altitude) switch
        {
            (Biome.Plains, Altitude.Low) => Land.LowLand,
            (Biome.Plains, Altitude.High) => Land.Hill,
            (Biome.Plains, _) => Land.Land,
            (Biome.Mountain, Altitude.Low) => Land.Mountain,
            (Biome.Mountain, Altitude.High) => Land.IceCap,
            (Biome.Mountain, _) => Land.Peak,
            (Biome.Desert, Altitude.Middle) => Land.Dunes,
            (Biome.Desert, Altitude.High) => Land.HighLand,
            (Biome.Desert, _) => Land.Sand,
            (Biome.Water, Altitude.Low) => Land.DeepWater,
            (Biome.Water, Altitude.High) => Land.ShallowWater,
            _ => Land.Water
        };

        private static readonly Dictionary<(Biome, Altitude, HighLow), (Land Land, int Weight)[]> Weights =
            new Dictionary<(Biome, Altitude, HighLow), (Land, int)[]>
            {
                [(Biome.Desert, Altitude.Low, HighLow.Low)] = new[] { (Land.Sand, 90) },
                [(Biome.Desert, Altitude.Low, HighLow.High)] = new[] { (Land.Dunes, 40), (Land.Sand, 60) },
                [(Biome.Desert, Altitude.Middle, HighLow.Low)] = new[] { (Land.Sand, 100) },
                [(Biome.Desert, Altitude.Middle, HighLow.High)] = new[] { (Land.Sand, 80) },
                [(Biome.Desert, Altitude.High, HighLow.Low)] = new[] { (Land.Dunes, 60), (Land.Sand, 40) },
                [(Biome.Desert, Altitude.High, HighLow.High)] = new[] { (Land.Dunes, 70), (Land.Sand, 30) },
                [(Biome.Mountain, Altitude.Low, HighLow.Low)] = new[] { (Land.HighLand, 40) },
                [(Biome.Mountain, Altitude.Low, HighLow.High)] = new[] { (Land.HighLand, 80) },
                [(Biome.Mountain, Altitude.Middle, HighLow.Low)] = new[] { (Land.Mountain, 5), (Land.HighLand, 95) },
                [(Biome.Mountain, Altitude.Middle, HighLow.High)] = new[] { (Land.Mountain, 10), (Land.HighLand, 90) },
                [(Biome.Mountain, Altitude.High, HighLow.Low)] = new[] { (Land.Mountain, 30), (Land.HighLand, 70) },
                [(Biome.Mountain, Altitude.High, HighLow.High)] = new[] { (Land.Peak, 10), (Land.Mountain, 30), (Land.HighLand, 60) },
                [(Biome.Plains, Altitude.Low, HighLow.Low)] = new[] { (Land.Land, 60), (Land.LowLand, 40) },
                [(Biome.Plains, Altitude.Low, HighLow.High)] = new[] { (Land.Land, 80), (Land.LowLand, 20) },
                [(Biome.Plains, Altitude.Middle, HighLow.Low)] = new[] { (Land.Hill, 20), (Land.Land, 80) },
                [(Biome.Plains, Altitude.Middle, HighLow.High)] = new[] { (Land.Land, 60), (Land.Hill, 40) },
                [(Biome.Plains, Altitude.High, HighLow.Low)] = new[] { (Land.Hill, 60), (Land.Land, 40) },
                [(Biome.Plains, Altitude.High, HighLow.High)] = new[] { (Land.Hill, 80), (Land.Land, 20) },
                [(Biome.Water, Altitude.Low, HighLow.Low)] = new[] { (Land.DeepWater, 80), (Land.Water, 20) },
                [(Biome.Water, Altitude.Low, HighLow.High)] = new[] { (Land.Water, 80), (Land.DeepWater, 20) },
                [(Biome.Water, Altitude.Middle, HighLow.Low)] = new[] { (Land.ShallowWater, 20), (Land.Water, 80) },
                [(Biome.Water, Altitude.Middle, HighLow.High)] = new[] { (Land.ShallowWater, 40), (Land.Water, 60) },
                [(Biome.Water, Altitude.High, HighLow.Low)] = new[] { (Land.ShallowWater, 60), (Land.Water, 40) },
                [(Biome.Water, Altitude.High, HighLow.High)] = new[] { (Land.ShallowWater, 80), (Land.Water, 20) },
            };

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
