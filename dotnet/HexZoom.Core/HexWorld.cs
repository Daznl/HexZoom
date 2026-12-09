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
        public const int MaxRadius = 40;
        public const int NewRadius = 20; // for new worlds. Files without a radius are from when it was always 5.

        public int Seed { get; set; }

        /// <summary>How many rings of level 1 hexes there are round hex 0. 5 makes 91 and 20 makes 1,261.</summary>
        public int Radius { get; set; } = 5;
        public int Levels { get; set; } = 4;
        public Dictionary<string, HexEdit> Edits { get; set; } = new Dictionary<string, HexEdit>();

        private Planet? _planet;
        public Planet Planet => _planet?.Radius == Radius ? _planet : _planet = new Planet(Radius);

        public bool Contains(HexAddress address) => address.Level <= Levels && Planet.Find(address) != null;

        public Terrain TerrainAt(PlanetCell cell) => TerrainAt(Planet.AddressOf(cell));

        public HexEdit? EditAt(HexAddress address) => Edits.TryGetValue(address.ToString(), out HexEdit? edit) ? edit : null;

        /// <summary>
        /// Level 1 and 2 come from the map: biome and altitude. Level 3 rolls high or low ground, and level 4 the land
        /// type. Near the edge of a level 2 hex, levels 3 and 4 sometimes take after the neighbour across that edge,
        /// so borders and coasts get ragged as you zoom in, and level 4 puts beaches and shallows along the shore.
        /// Deeper levels inherit. Edits override all of that, and the deepest edit wins.
        /// </summary>
        public Terrain TerrainAt(HexAddress address)
        {
            WorldMap map = Map;
            Biome biome = default;
            Altitude? altitude = null;
            HighLow? highLow = null;
            Land? rolled = null, painted = null;
            bool edited = false; // the biome, altitude or high/low was edited, so the map is left alone
            bool borrowed = false;
            int region = 0; // the level 2 hex it's in

            for (int level = 1; level <= address.Level; level++)
            {
                HexAddress at = address.AncestorAt(level);
                ulong random = Random(at);
                int facing = -1;
                if (level == 1)
                {
                    biome = map.SummaryBiomes[at.Root];
                    altitude = map.SummaryAltitudes[at.Root];
                }
                else if (level == 2)
                {
                    region = at.Root * 7 + (at.Petals[0] - '0');
                    if (!edited) (biome, altitude) = (map.Biomes[region], map.Altitudes[region]);
                }
                else if (level == 3)
                {
                    facing = WorldMap.FacingAt3[at.Petals[1] - '0'];
                    if (!edited && facing >= 0 && Percent(random, 32) < 30)
                    {
                        int across = map.Neighbours[region * 6 + facing];
                        (biome, altitude, borrowed) = (map.Biomes[across], map.Altitudes[across], true);
                    }
                    highLow ??= (HighLow)((random >> 20) % 2);
                }
                else if (level == 4)
                {
                    facing = WorldMap.FacingAt4[(at.Petals[1] - '0') * 7 + (at.Petals[2] - '0')];
                    if (!edited && !borrowed && facing >= 0 && Percent(random, 32) < 25)
                    {
                        int across = map.Neighbours[region * 6 + facing];
                        (biome, altitude) = (map.Biomes[across], map.Altitudes[across]);
                    }
                }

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
                        edited = true;
                        changed = changed || level > 4;
                    }
                    painted = edit.Land ?? painted;
                }
                if (changed)
                {
                    rolled = TerrainRules.Roll(biome, altitude!.Value, highLow!.Value, random);
                    if (level == 4 && !edited && facing >= 0) rolled = Shore(rolled.Value, biome, map, map.Neighbours[region * 6 + facing], random);
                }
            }
            return new Terrain(biome, altitude, highLow, painted ?? rolled ?? TerrainRules.Overview(biome, altitude));
        }

        /// <summary>Beaches on land that faces the sea, and shallows on water that faces land.</summary>
        private static Land Shore(Land land, Biome biome, WorldMap map, int across, ulong random)
        {
            bool water = land <= Land.ShallowWater, acrossIsWater = map.Biomes[across] == Biome.Water;
            if (water && !acrossIsWater) return Land.ShallowWater;
            if (!water && acrossIsWater && !map.Lakes[across] && biome is Biome.Plains or Biome.Forest or Biome.Desert && Percent(random, 40) < 70)
                return Land.Sand;
            return land;
        }

        private static int Percent(ulong random, int shift) => (int)((random >> shift) % 100);

        private WorldMap? _map;

        /// <summary>The generated continents, seas and mountains. Made when first needed.</summary>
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
