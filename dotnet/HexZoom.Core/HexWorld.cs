using System;
using System.Collections.Generic;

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
        public const int MaxRadius = 20;

        public int Seed { get; set; }

        /// <summary>How many rings of level 1 hexes there are round hex 0. 3 makes 37 and 5 makes 91.</summary>
        public int Radius { get; set; } = 5;
        public int Levels { get; set; } = 4;
        public Dictionary<string, HexEdit> Edits { get; set; } = new Dictionary<string, HexEdit>();

        private Planet? _planet;
        public Planet Planet => _planet?.Radius == Radius ? _planet : _planet = new Planet(Radius);

        public bool Contains(HexAddress address) => address.Level <= Levels && Planet.Find(address) != null;

        public Terrain TerrainAt(PlanetCell cell) => TerrainAt(Planet.AddressOf(cell));

        public HexEdit? EditAt(HexAddress address) => Edits.TryGetValue(address.ToString(), out HexEdit? edit) ? edit : null;

        /// <summary>
        /// Level 1 rolls a biome, level 2 an altitude, level 3 high or low and level 4 the land type.
        /// Deeper levels inherit. Edits override the roll, and the deepest edit wins.
        /// </summary>
        public Terrain TerrainAt(HexAddress address)
        {
            Biome biome = default;
            Altitude? altitude = null;
            HighLow? highLow = null;
            Land? rolled = null, painted = null;

            for (int level = 1; level <= address.Level; level++)
            {
                HexAddress at = address.AncestorAt(level);
                ulong random = Random(at);
                if (level == 1) biome = (Biome)(random % 4);
                if (level == 2) altitude ??= (Altitude)(random % 3);
                if (level == 3) highLow ??= (HighLow)(random % 2);

                bool changed = level == 4;
                HexEdit? edit = EditAt(at);
                if (edit != null)
                {
                    if (edit.Biome != null || edit.Altitude != null || edit.HighLow != null)
                    {
                        biome = edit.Biome ?? biome;
                        altitude = edit.Altitude ?? altitude;
                        highLow = edit.HighLow ?? highLow;
                        painted = null;
                        changed = changed || level > 4;
                    }
                    painted = edit.Land ?? painted;
                }
                if (changed) rolled = TerrainRules.Roll(biome, altitude!.Value, highLow!.Value, random);
            }
            return new Terrain(biome, altitude, highLow, painted ?? rolled ?? TerrainRules.Overview(biome, altitude));
        }

        private ulong Random(HexAddress address)
        {
            ulong state = Mix((ulong)(uint)Seed);
            state = Mix(state ^ (ulong)address.Root);
            foreach (char petal in address.Petals) state = Mix(state ^ petal);
            return state;
        }

        // SplitMix64: the same answer on every machine, unlike string.GetHashCode or System.Random.
        private static ulong Mix(ulong x)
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
