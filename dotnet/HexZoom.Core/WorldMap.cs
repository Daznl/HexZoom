using System;
using System.Collections.Generic;

namespace HexZoom
{
    /// <summary>One of the slabs of crust the planet's surface is broken into. They drift, and where they meet, land rises or sinks.</summary>
    public sealed class Plate
    {
        public int Id { get; }
        /// <summary>Which way it drifts: 0 to 11, in 30 degree steps anticlockwise from east, on the level 3 grid.</summary>
        public int Heading { get; }
        /// <summary>How fast it drifts, 1 to 5.</summary>
        public int Speed { get; }
        public int Size { get; internal set; }
        /// <summary>How many of its hexes are continent rather than ocean floor.</summary>
        public int Continental { get; internal set; }
        internal int Grow { get; }

        internal Plate(int id, int heading, int speed, int grow) { Id = id; Heading = heading; Speed = speed; Grow = grow; }
    }

    /// <summary>
    /// Makes a world the way a real one is made, on the level 3 hexes. First the rock: plates of crust drift, continents ride on
    /// them, and where plates meet, mountains, trenches, rifts and island arcs form, with ores and fuels where those rocks are.
    /// Then the planet is filled with water up to a sea level. Then the weather: wind carries water off the sea and drops it as
    /// rain or snow, most of all where air climbs mountains. Then the rivers: every hex drains downhill, the water adds up,
    /// and rivers cut valleys into the land. Hollows fill into lakes, and lakes in dry places never fill enough to overflow.
    /// Land types come last, from the height, the ruggedness, the warmth and the rain. Level 4 adds detail to level 3, and
    /// levels 1 and 2 sum it up. Every number is whole, so the Godot game gets exactly the same world.
    ///
    /// The Godot game has a line-for-line copy in world_map.gd. Both must use the dice in exactly the same order.
    /// </summary>
    public sealed class WorldMap
    {
        /// <summary>The level the world is worked out on.</summary>
        public const int SimLevel = 3;
        /// <summary>The deepest level worked out. Deeper ones take after their level 4 hex.</summary>
        public const int Deepest = 4;

        /// <summary>How much water a hex must collect from the rain upstream (millimetres a year, added up) to have a river.</summary>
        public const long RiverFlow = 12000;
        private static readonly long[] RiverSizes = { RiverFlow, RiverFlow * 6, RiverFlow * 40, RiverFlow * 250 };

        public int Seed { get; }
        public int Radius { get; }

        /// <summary>On level L, hex n's neighbour in direction d is Neighbours[L][6n + d].</summary>
        public int[][] Neighbours { get; }

        // Everything about each hex on levels 1 to 4, by number. Index 0 is unused.
        public Land[][] Lands { get; } = new Land[Deepest + 1][];
        public int[][] Heights { get; } = new int[Deepest + 1][];
        public int[][] Surfaces { get; } = new int[Deepest + 1][];
        public WaterKind[][] Waters { get; } = new WaterKind[Deepest + 1][];
        public int[][] Temperatures { get; } = new int[Deepest + 1][];
        public int[][] Rains { get; } = new int[Deepest + 1][];
        /// <summary>Bits 0-5: the sides a river runs through. Bits 6-7: how big it is.</summary>
        public byte[][] Rivers { get; } = new byte[Deepest + 1][];
        public Resource[][] Resources { get; } = new Resource[Deepest + 1][];

        /// <summary>For each level 3 hex, the level 3 hex its river runs into, or -1 if it has no river leaving it.</summary>
        public int[] Downstream => _down;

        public List<Plate> Plates { get; } = new List<Plate>();
        /// <summary>How much of the planet the sea was filled to cover, as a percentage.</summary>
        public int WaterShare { get; private set; }
        /// <summary>The direction the wind mostly blows towards, 0 to 5 on the level 2 grid.</summary>
        public int Wind { get; private set; }
        public int OpenLakes { get; private set; }
        public int SaltLakes { get; private set; }

        private readonly int _n; // level 3 hexes
        private readonly int[] _nb; // level 3 neighbours
        private readonly ulong _seedMix;
        private readonly Dice _dice;

        // The rock
        private readonly int[] _plate, _crust;
        private readonly bool[] _continental;
        private readonly int[] _fromSea; // steps from ocean floor, on a continent
        private readonly int[] _tectonic, _fromEdge; // what a plate edge did to each hex, and how far that edge is
        private readonly bool[] _hotspot;
        // The weather and the water
        private readonly int[] _warmth; // tenths of a degree at sea level
        private readonly int[] _rain;
        private readonly bool[] _ocean;
        private readonly long[] _flow;
        private readonly int[] _down; // where each hex's river goes, or -1
        private readonly int[] _downSide;
        private readonly int[] _group; // which lake basin, or -1

        private const int NoEdge = 0, Collision = 1, Andes = 2, Trench = 3, Arc = 4, Rift = 5, Ridge = 6, Passive = 7;
        private const int Reach = 8; // how far into a plate its edge is felt, in level 3 hexes
        // Land patches smaller than this many hexes (a level 2 hex) are tidied: volcanoes whose peak stands over IslandPeak
        // metres grow into islands, lower specks sink to a shallow bank Shoal metres down.
        private const int IslandSize = 7, IslandPeak = 500, Shoal = -60;

        // Height in metres at 0, 1, 2 ... hexes from a plate edge, for each kind of edge, when the plates meet head on.
        private static readonly int[][] Profiles =
        {
            Array.Empty<int>(),
            new[] { 4200, 4000, 3300, 2400, 1600, 900, 400, 150 },    // two continents crumple: a range with a plateau behind it
            new[] { 2000, 3800, 2900, 1600, 700, 250 },               // ocean floor dives under a continent: a coastal range
            new[] { -2800, -1000, -250 },                              // the diving side: a trench
            new[] { 1500, 3900, 1800, 400 },                           // ocean floor dives under ocean floor: an island arc
            new[] { -1000, -350, 350, 200 },                           // a continent pulled apart: a rift valley with raised sides
            new[] { 2200, 1300, 550, 150 },                            // ocean floor pulled apart: a mid-ocean ridge
            new[] { 1000, 450, 100 },                                  // ocean floor pulling away from a continent
        };

        // Unit vectors times 100: the 6 hex directions, and 12 headings 30 degrees apart.
        private static readonly int[] SideX = { 100, 50, -50, -100, -50, 50 }, SideY = { 0, 87, 87, 0, -87, -87 };
        private static readonly int[] HeadX = { 100, 87, 50, 0, -50, -87, -100, -87, -50, 0, 50, 87 };
        private static readonly int[] HeadY = { 0, 50, 87, 100, 87, 50, 0, -50, -87, -100, -87, -50 };

        // Salts, so each kind of noise is different.
        private const int FertileSalt = 1, HeightSalt = 4, RuggedSalt = 7, WarmthSalt = 10, WindSalt = 13, ResourceSalt = 16,
            DrySalt = 17, DetailSalt = 18, DepositSalt = 19, BeachSalt = 20;

        public WorldMap(int seed, Planet planet)
        {
            Seed = seed;
            Radius = planet.Radius;
            Neighbours = planet.NeighbourTables(Deepest);
            _n = (int)planet.CountAt(SimLevel);
            _nb = Neighbours[SimLevel];
            _seedMix = HexWorld.Mix(HexWorld.Mix((ulong)(uint)seed) ^ 0x6E0106);
            _dice = new Dice(HexWorld.Mix(_seedMix ^ 0xD1CE));
            _plate = new int[_n];
            _crust = new int[_n];
            _continental = new bool[_n];
            _fromSea = new int[_n];
            _tectonic = new int[_n];
            _fromEdge = new int[_n];
            _hotspot = new bool[_n];
            _warmth = new int[_n];
            _rain = new int[_n];
            _ocean = new bool[_n];
            _flow = new long[_n];
            _down = new int[_n];
            _downSide = new int[_n];
            _group = new int[_n];
            for (int level = 1; level <= Deepest; level++)
            {
                int size = checked((int)planet.CountAt(level));
                Lands[level] = new Land[size];
                Heights[level] = new int[size];
                Surfaces[level] = new int[size];
                Waters[level] = new WaterKind[size];
                Temperatures[level] = new int[size];
                Rains[level] = new int[size];
                Rivers[level] = new byte[size];
                Resources[level] = new Resource[size];
            }

            // The land: plates, continents and the rock's height, then the sea poured in and the islands tidied, and what
            // lies in the rock.
            GrowPlates();
            GrowContinents();
            int[] height = Raise();
            FillWithWater(height);
            TidyIslands(height);
            PlaceResources(height);
            // The water, working on that land: weather, rivers wearing it down, lakes, then land types from it all.
            MakeWeather(height);
            FindOcean(height);
            for (int pass = 0; pass < ErosionPasses; pass++) Erode(height);
            SettleWater(height);
            FinishLevel3(height);
            AddDetail();
            for (int level = SimLevel - 1; level >= 1; level--) SumUp(level);
        }

        /// <summary>A hex's land on any level. Deeper than level 4, it's its level 4 hex's.</summary>
        public Land LandAt(int level, long number) => Lands[Math.Min(level, Deepest)][Deep(level, number)];

        public Ground GroundAt(int level, long number)
        {
            int l = Math.Min(level, Deepest), n = Deep(level, number);
            return new Ground(Heights[l][n], Surfaces[l][n], Waters[l][n], Temperatures[l][n], Rains[l][n], Rivers[l][n], Resources[l][n]);
        }

        private static int Deep(int level, long number)
        {
            for (int l = level; l > Deepest; l--) number /= 7;
            return (int)number;
        }

        // ---- The rock ----

        /// <summary>Plates grow from scattered seeds, breadth first through one shared queue, each at its own pace.</summary>
        private void GrowPlates()
        {
            int plates = Math.Clamp(Isqrt(_n) / 16, 4, 24);
            Array.Fill(_plate, -1);
            var queue = new Queue<int>();
            for (int p = 0; p < plates; p++)
            {
                int cell;
                do cell = _dice.Below(_n); while (_plate[cell] >= 0);
                _plate[cell] = p;
                queue.Enqueue(cell);
                int grow = 25 + _dice.Below(60);
                int heading = _dice.Below(12);
                Plates.Add(new Plate(p, heading, 1 + _dice.Below(5), grow));
            }
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                Plate plate = Plates[_plate[cell]];
                bool open = false;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[cell * 6 + d];
                    if (_plate[next] >= 0) continue;
                    if (_dice.Below(100) < plate.Grow)
                    {
                        _plate[next] = plate.Id;
                        queue.Enqueue(next);
                    }
                    else open = true;
                }
                if (open) queue.Enqueue(cell);
            }
            for (int c = 0; c < _n; c++) Plates[_plate[c]].Size++;
        }

        /// <summary>
        /// Continents are thick, light crust, grown from spread-out middles along streaks of smooth noise (as the old 2D
        /// generator grew land). They take no notice of the plates, so some sit across a plate edge and get crumpled or torn.
        /// </summary>
        private void GrowContinents()
        {
            int[] fertile = Noise(FertileSalt, 1000, 600, 300);
            for (int c = 0; c < _n; c++) fertile[c] = Math.Clamp(50 + fertile[c] / 3, 5, 95);
            int continents = Math.Clamp(Plates.Count / 3 + _dice.Below(2), 2, 8);
            int target = _n * (40 + _dice.Below(8)) / 100;

            var middles = new List<int> { _dice.Below(_n) };
            var isMiddle = new bool[_n];
            isMiddle[middles[0]] = true;
            while (middles.Count < continents)
            {
                int[] apart = Distances(isMiddle, null, int.MaxValue);
                int furthest = Max(apart);
                var far = new List<int>();
                for (int c = 0; c < _n; c++) if (apart[c] * 4 >= furthest * 3) far.Add(c);
                int middle = far[_dice.Below(far.Count)];
                middles.Add(middle);
                isMiddle[middle] = true;
            }
            var weights = new int[continents];
            int total = 0;
            for (int i = 0; i < continents; i++) total += weights[i] = 1 + _dice.Below(4);

            Array.Fill(_crust, -1);
            var budgets = new int[continents];
            var sizes = new int[continents];
            var queue = new Queue<int>();
            for (int i = 0; i < continents; i++)
            {
                budgets[i] = Math.Max(1, target * weights[i] / total);
                _crust[middles[i]] = i;
                sizes[i] = 1;
                queue.Enqueue(middles[i]);
            }
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                int i = _crust[cell];
                if (sizes[i] >= budgets[i]) continue;
                bool open = false;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[cell * 6 + d];
                    if (_crust[next] >= 0) continue;
                    if (sizes[i] < budgets[i] && _dice.Below(100) < fertile[next])
                    {
                        _crust[next] = i;
                        sizes[i]++;
                        queue.Enqueue(next);
                    }
                    else open = true;
                }
                if (open && sizes[i] < budgets[i]) queue.Enqueue(cell);
            }
            for (int c = 0; c < _n; c++)
            {
                _continental[c] = _crust[c] >= 0;
                if (_continental[c]) Plates[_plate[c]].Continental++;
            }
        }

        /// <summary>
        /// Continents stand high and the ocean floor lies deep. Where two plates meet, how they move decides what happens:
        /// pushing together raises mountains or digs trenches, pulling apart opens rifts or ridges, sliding past does little.
        /// Hotspots under the crust punch up volcanoes, leaving a chain of older, lower ones behind as the plate drifts over.
        /// </summary>
        private int[] Raise()
        {
            var oceanFloor = new bool[_n];
            for (int c = 0; c < _n; c++) oceanFloor[c] = !_continental[c];
            int[] fromSea = Distances(oceanFloor, null, int.MaxValue);
            int[] fromLand = Distances(_continental, null, int.MaxValue);
            for (int c = 0; c < _n; c++) _fromSea[c] = fromSea[c] < 0 ? 99 : fromSea[c];
            int[] noise = Noise(HeightSalt, 1800, 1100, 500);
            int[] rugged = Noise(RuggedSalt, 0, 1400, 1600);

            // The plate edges: for each hex on one, the neighbour across it that the plates press against hardest.
            var press = new int[_n];
            var across = new int[_n];
            var source = new int[_n];
            Array.Fill(source, -1);
            Array.Fill(_fromEdge, -1);
            var queue = new Queue<int>();
            for (int c = 0; c < _n; c++)
            {
                Plate mine = Plates[_plate[c]];
                int best = 0, other = -1;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[c * 6 + d];
                    if (_plate[next] == _plate[c]) continue;
                    Plate theirs = Plates[_plate[next]];
                    int dx = HeadX[mine.Heading] * mine.Speed - HeadX[theirs.Heading] * theirs.Speed;
                    int dy = HeadY[mine.Heading] * mine.Speed - HeadY[theirs.Heading] * theirs.Speed;
                    int toward = (dx * SideX[d] + dy * SideY[d]) / 100;
                    if (other < 0 || Math.Abs(toward) > Math.Abs(best)) (best, other) = (toward, next);
                }
                if (other < 0) continue;
                press[c] = best;
                across[c] = other;
                source[c] = c;
                _fromEdge[c] = 0;
                queue.Enqueue(c);
            }
            // Each hex feels the nearest edge of its own plate.
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                if (_fromEdge[cell] + 1 >= Reach) continue;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[cell * 6 + d];
                    if (_fromEdge[next] >= 0 || _plate[next] != _plate[cell]) continue;
                    _fromEdge[next] = _fromEdge[cell] + 1;
                    source[next] = source[cell];
                    queue.Enqueue(next);
                }
            }

            var height = new int[_n];
            for (int c = 0; c < _n; c++)
            {
                int ground = _continental[c]
                    ? -150 + 100 * Math.Min(_fromSea[c], 5)
                    : fromLand[c] == 1 ? -2000 : fromLand[c] == 2 ? -3300 : -4200;
                int lift = 0;
                _tectonic[c] = NoEdge;
                int s = source[c];
                if (s >= 0)
                {
                    int kind = EdgeKind(press[s], _continental[s], _continental[across[s]], _plate[s] < _plate[across[s]]);
                    _tectonic[c] = kind;
                    int[] profile = Profiles[kind];
                    int k = _fromEdge[c];
                    if (k < profile.Length)
                    {
                        lift = profile[k] * Math.Min(Math.Abs(press[s]), 500) / 450;
                        if (lift > 0) lift = lift * Math.Clamp(1000 + rugged[c], 250, 1600) / 1000;
                    }
                }
                height[c] = ground + noise[c] + lift;
            }

            int hotspots = 1 + Plates.Count / 5;
            for (int i = 0; i < hotspots; i++)
            {
                int at = _dice.Below(_n);
                int rise = 3000 + _dice.Below(2500);
                Plate plate = Plates[_plate[at]];
                int behind = ((plate.Heading + 6) % 12 + 1) / 2 % 6; // the hex side nearest the way it came from
                for (int step = 0; step < 4; step++)
                {
                    int cone = rise * (4 - step) / 4;
                    height[at] += cone;
                    _hotspot[at] = true;
                    for (int d = 0; d < 6; d++) height[_nb[at * 6 + d]] += cone / 3;
                    at = _nb[_nb[at * 6 + behind] * 6 + behind];
                }
            }
            return height;
        }

        private static int EdgeKind(int press, bool mine, bool theirs, bool overrides)
        {
            if (Math.Abs(press) < 40) return NoEdge; // sliding past
            if (press > 0)
            {
                if (mine && theirs) return Collision;
                if (mine) return Andes;
                if (theirs) return Trench;
                return overrides ? Arc : Trench;
            }
            if (mine && theirs) return Rift;
            if (!mine && !theirs) return Ridge;
            return mine ? NoEdge : Passive;
        }

        /// <summary>Pours in water until it covers the chosen share of the planet. That level becomes height 0.</summary>
        private void FillWithWater(int[] height)
        {
            WaterShare = 62 + _dice.Below(9);
            var sorted = (int[])height.Clone();
            Array.Sort(sorted);
            int sea = sorted[(int)((long)_n * WaterShare / 100)];
            for (int c = 0; c < _n; c++) height[c] -= sea;
        }

        /// <summary>
        /// Plate edges and hotspots out at sea, and bumps off the coasts, leave specks of land too small to be islands. Each
        /// patch of land smaller than a level 2 hex (7 hexes) is either a volcano, whose peak stands over IslandPeak metres:
        /// it grows into a real island, its ground sloping from the peak to the sea over two rings round it (19 hexes); or
        /// it is low, and sinks to a shallow bank. Patches are found before any change, so the order doesn't matter.
        /// </summary>
        private void TidyIslands(int[] height)
        {
            var patch = new int[_n];
            Array.Fill(patch, -1);
            var peaks = new List<int>();
            var cells = new List<int>();
            for (int start = 0; start < _n; start++)
            {
                if (height[start] <= 0 || patch[start] >= 0) continue;
                cells.Clear();
                cells.Add(start);
                patch[start] = start;
                for (int i = 0; i < cells.Count && cells.Count < IslandSize; i++)
                    for (int d = 0; d < 6; d++)
                    {
                        int next = _nb[cells[i] * 6 + d];
                        if (height[next] > 0 && patch[next] < 0)
                        {
                            patch[next] = start;
                            cells.Add(next);
                        }
                    }
                if (cells.Count >= IslandSize)
                {
                    // Big enough: mark the rest of it so it isn't looked at again.
                    for (int i = 0; i < cells.Count; i++)
                        for (int d = 0; d < 6; d++)
                        {
                            int next = _nb[cells[i] * 6 + d];
                            if (height[next] > 0 && patch[next] < 0)
                            {
                                patch[next] = start;
                                cells.Add(next);
                            }
                        }
                    continue;
                }
                int peak = start;
                foreach (int c in cells) if (height[c] > height[peak] || (height[c] == height[peak] && c < peak)) peak = c;
                if (height[peak] > IslandPeak) peaks.Add(peak);
                else foreach (int c in cells) height[c] = Shoal;
            }
            foreach (int peak in peaks)
            {
                int top = height[peak];
                for (int d = 0; d < 6; d++)
                {
                    int ring = _nb[peak * 6 + d];
                    for (int e = 0; e < 6; e++)
                    {
                        int outer = _nb[ring * 6 + e];
                        height[outer] = Math.Max(height[outer], top / 3);
                    }
                }
                for (int d = 0; d < 6; d++)
                {
                    int ring = _nb[peak * 6 + d];
                    height[ring] = Math.Max(height[ring], top * 2 / 3);
                }
            }
        }

        /// <summary>
        /// Ores and fuels where those rocks form: copper, gold and silver in volcanoes, iron, tin, gems and marble where
        /// continents crumple, salt and copper in rifts, coal and oil in low basins and under shallow seas, and iron, gold and
        /// diamonds in the old hearts of continents.
        /// </summary>
        private void PlaceResources(int[] height)
        {
            var resources = Resources[SimLevel];
            ulong salt = Salt(ResourceSalt);
            for (int c = 0; c < _n; c++)
            {
                ulong hash = Hash(salt, c);
                int roll = Roll(hash, 1000), pick = Roll(HexWorld.Mix(hash), 100);
                int kind = _tectonic[c], k = _fromEdge[c];
                Resource found = Resource.None;
                if (_hotspot[c] || (kind == Andes && k <= 2) || (kind == Arc && k <= 1))
                {
                    if (roll < 60) found = pick < 40 ? Resource.Copper : pick < 65 ? Resource.Gold : Resource.Silver;
                }
                else if (kind == Collision && k <= 4)
                {
                    if (roll < 50) found = pick < 30 ? Resource.Iron : pick < 50 ? Resource.Tin : pick < 75 ? Resource.Gems : Resource.Marble;
                }
                else if (kind == Rift && k <= 2)
                {
                    if (roll < 60) found = pick < 55 ? Resource.Salt : pick < 85 ? Resource.Copper : Resource.Gems;
                }
                else if (_continental[c] && kind == NoEdge && height[c] < 400)
                {
                    if (roll < 40) found = height[c] <= 0 || pick >= 55 ? Resource.Oil : Resource.Coal;
                }
                else if (_continental[c] && kind == NoEdge && _fromSea[c] >= 4)
                {
                    if (roll < 30) found = pick < 50 ? Resource.Iron : pick < 75 ? Resource.Gold : Resource.Gems;
                }
                else if (height[c] > 0 && roll < 5) found = pick < 50 ? Resource.Iron : pick < 80 ? Resource.Copper : Resource.Marble;
                resources[c] = found;
            }
        }

        // ---- The weather ----

        /// <summary>Tenths of a degree at a height, from the warmth at sea level: 6.5 degrees colder for every kilometre up.</summary>
        private static int Temperature(int warmth, int height) => warmth - 65 * Math.Max(height, 0) / 1000;

        /// <summary>
        /// Warm and cold regions come from smooth noise (the map has no poles). The wind blows mostly one way, bending a little
        /// from place to place. Over the sea it picks up water, more where it's warm. Over land it drops some as rain or snow,
        /// much more where it has to climb, so mountains are wet on the windward side and dry behind. Worked out on level 2.
        /// </summary>
        private void MakeWeather(int[] height)
        {
            int[] warmth = Noise(WarmthSalt, 2200, 900, 0);
            for (int c = 0; c < _n; c++) _warmth[c] = 145 + warmth[c] * 2 / 11;

            int[] nb2 = Neighbours[2];
            int n2 = _n / 7;
            var high = new int[n2];
            var heat = new int[n2];
            var sea = new bool[n2];
            for (int x = 0; x < n2; x++)
            {
                int sum = 0, warm = 0, wet = 0;
                for (int p = 0; p < 7; p++)
                {
                    int c = x * 7 + p;
                    sum += height[c];
                    warm += Temperature(_warmth[c], height[c]);
                    if (height[c] <= 0) wet++;
                }
                high[x] = sum / 7;
                heat[x] = warm / 7;
                sea[x] = wet >= 4;
            }
            Wind = _dice.Below(6);
            int[] bend = Noise(WindSalt, 1000, 400);
            var wind = new int[n2];
            for (int x = 0; x < n2; x++) wind[x] = (Wind + (bend[x] < -60 ? 5 : bend[x] > 60 ? 1 : 0)) % 6;

            var water = new int[n2];
            var fallen = new int[n2];
            for (int pass = 0; pass < 48; pass++)
            {
                var next = new int[n2];
                for (int x = 0; x < n2; x++)
                {
                    int w = wind[x];
                    int up = nb2[x * 6 + (w + 3) % 6];
                    int inflow = (2 * water[up] + water[nb2[x * 6 + (w + 2) % 6]] + water[nb2[x * 6 + (w + 4) % 6]]) / 4;
                    if (sea[x])
                    {
                        next[x] = Math.Min(6000, inflow + 300 + 3 * Math.Max(heat[x], 0));
                        fallen[x] = 0;
                        continue;
                    }
                    int climb = Math.Max(0, high[x] - Math.Max(high[up], 0));
                    int share = Math.Min(900, 120 + climb * 1000 / 2500 + (heat[x] < 0 ? 80 : 0));
                    int rain = inflow * share / 1000;
                    next[x] = inflow - rain + rain * 350 / 1000; // plants and lakes give some back
                    fallen[x] = rain;
                }
                water = next;
            }

            // Down to level 3: smooth it a little, then more where the ground climbs into the wind.
            for (int c = 0; c < _n; c++) _rain[c] = fallen[c / 7] * 2;
            int[] smooth = Blur(_rain, _nb);
            for (int c = 0; c < _n; c++)
            {
                int up = _nb[c * 6 + (wind[c / 7] + 3) % 6];
                int climb = Math.Max(0, height[c] - Math.Max(height[up], 0));
                _rain[c] = height[c] > 0 ? smooth[c] * (1000 + Math.Min(climb, 2000) * 400 / 1000) / 1000 : 0;
            }
        }

        // ---- The water ----

        /// <summary>Hexes below sea level that join up into a big enough body are the ocean. Smaller ones are dry hollows.</summary>
        private void FindOcean(int[] height)
        {
            var group = new int[_n];
            Array.Fill(group, -1);
            var sizes = new List<int>();
            var queue = new Queue<int>();
            for (int start = 0; start < _n; start++)
            {
                if (height[start] > 0 || group[start] >= 0) continue;
                int id = sizes.Count, size = 0;
                group[start] = id;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int cell = queue.Dequeue();
                    size++;
                    for (int d = 0; d < 6; d++)
                    {
                        int next = _nb[cell * 6 + d];
                        if (height[next] > 0 || group[next] >= 0) continue;
                        group[next] = id;
                        queue.Enqueue(next);
                    }
                }
                sizes.Add(size);
            }
            int biggest = 0;
            for (int i = 1; i < sizes.Count; i++) if (sizes[i] > sizes[biggest]) biggest = i;
            for (int c = 0; c < _n; c++)
                _ocean[c] = group[c] >= 0 && (group[c] == biggest || sizes[group[c]] * 50 >= _n);
        }

        /// <summary>
        /// Which way everything drains. Starting from the sea, the lowest hex not yet reached is reached next, so water finds
        /// its way out of every hollow by its lowest rim. filled is how high water stands in each hex (the ground, or the
        /// rim of the hollow it's in), down is where it flows to, and order lists the hexes from the sea upstream.
        /// Hexes waiting at the same height come out last in, first out, so both versions agree.
        /// </summary>
        private void Drain(int[] height, int[] filled, int[] down, int[] order)
        {
            int top = 0;
            for (int c = 0; c < _n; c++) top = Math.Max(top, height[c]);
            var first = new int[top + 1];
            Array.Fill(first, -1);
            var next = new int[_n];
            var reached = new bool[_n];
            for (int c = 0; c < _n; c++)
            {
                if (!_ocean[c]) continue;
                reached[c] = true;
                filled[c] = 0;
                down[c] = -1;
                next[c] = first[0];
                first[0] = c;
            }
            int at = 0;
            for (int i = 0; i < _n; i++)
            {
                while (first[at] < 0) at++;
                int cell = first[at];
                first[at] = next[cell];
                order[i] = cell;
                for (int d = 0; d < 6; d++)
                {
                    int other = _nb[cell * 6 + d];
                    if (reached[other]) continue;
                    reached[other] = true;
                    int level = Math.Max(height[other], filled[cell]);
                    filled[other] = level;
                    down[other] = cell;
                    next[other] = first[level];
                    first[level] = other;
                }
            }
        }

        /// <summary>Adds up the rain that falls upstream of each hex.</summary>
        private void Gather(int[] down, int[] order, long[] flow)
        {
            for (int c = 0; c < _n; c++) flow[c] = _ocean[c] ? 0 : _rain[c];
            for (int i = _n - 1; i >= 0; i--)
            {
                int cell = order[i];
                if (down[cell] >= 0) flow[down[cell]] += flow[cell];
            }
        }

        private const int ErosionPasses = 6;
        private const int Erosion = 12; // how hard running water cuts

        /// <summary>
        /// Running water wears the ground down towards where it flows, harder the more water there is, and ice harder still.
        /// Going from the sea upstream, each hex is lowered towards its already-lowered downstream neighbour, so whole
        /// valleys deepen together and cut back into the mountains. Nothing is cut below the sea or below where it drains to.
        /// </summary>
        private void Erode(int[] height)
        {
            var filled = new int[_n];
            var down = new int[_n];
            var order = new int[_n];
            Drain(height, filled, down, order);
            Gather(down, order, _flow);
            for (int i = 0; i < _n; i++)
            {
                int cell = order[i], to = down[cell];
                if (to < 0 || _ocean[cell]) continue;
                int floor = _ocean[to] ? 0 : height[to];
                if (height[cell] <= floor) continue;
                long cut = Isqrt(_flow[cell]) * Erosion / 100;
                if (Temperature(_warmth[cell], height[cell]) < -40) cut *= 2; // glaciers
                int lowered = (int)((height[cell] * 1000L + cut * floor) / (1000 + cut));
                if (height[cell] > 0) lowered = Math.Max(lowered, 1);
                height[cell] = lowered;
            }
            // What the water carries settles in the hollows, so all but the deepest silt up into flat plains.
            for (int c = 0; c < _n; c++)
                if (!_ocean[c] && filled[c] > height[c]) height[c] += (filled[c] - height[c]) * Silting / 100;
        }

        private const int Silting = 50; // how much of a hollow fills with mud on each pass, as a percentage

        /// <summary>
        /// Where the water ends up. A hollow fills to its rim and spills over, unless the sun takes the water away faster than
        /// it arrives: then it's a salt lake only partly full, with dry salt flats round it, and no river leaves it. Shallow
        /// dips just fill with mud. Rivers run wherever enough water gathers.
        /// </summary>
        private void SettleWater(int[] height)
        {
            var filled = new int[_n];
            var down = new int[_n];
            var order = new int[_n];
            Drain(height, filled, down, order);
            var first = new long[_n];
            Gather(down, order, first);

            // Hollows: hexes the water stands above, joined up at the same level.
            Array.Fill(_group, -1);
            var cells = new List<List<int>>();
            var rims = new List<int>();
            var queue = new Queue<int>();
            for (int start = 0; start < _n; start++)
            {
                if (_ocean[start] || filled[start] <= height[start] || _group[start] >= 0) continue;
                int id = cells.Count;
                var members = new List<int>();
                _group[start] = id;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int cell = queue.Dequeue();
                    members.Add(cell);
                    for (int d = 0; d < 6; d++)
                    {
                        int next = _nb[cell * 6 + d];
                        if (_group[next] >= 0 || _ocean[next] || filled[next] <= height[next] || filled[next] != filled[start]) continue;
                        _group[next] = id;
                        queue.Enqueue(next);
                    }
                }
                cells.Add(members);
                rims.Add(filled[start]);
            }

            int lakes = cells.Count;
            var inflow = new long[lakes];
            var drying = new long[lakes];
            var surface = new int[lakes];
            var isOutlet = new bool[_n];
            for (int g = 0; g < lakes; g++)
            {
                int bottom = rims[g];
                foreach (int cell in cells[g]) bottom = Math.Min(bottom, height[cell]);
                if (rims[g] - bottom < 25)
                {
                    foreach (int cell in cells[g])
                    {
                        height[cell] = rims[g];
                        _group[cell] = -1;
                    }
                    surface[g] = int.MinValue;
                    continue;
                }
                foreach (int cell in cells[g])
                {
                    drying[g] += 600 + 6 * Math.Max(Temperature(_warmth[cell], rims[g]), 0);
                    if (_group[down[cell]] != g)
                    {
                        isOutlet[cell] = true;
                        inflow[g] += first[cell];
                    }
                }
                if (inflow[g] >= drying[g])
                {
                    surface[g] = rims[g];
                    OpenLakes++;
                }
                else
                {
                    surface[g] = bottom + (int)((rims[g] - bottom) * (inflow[g] * 1000 / drying[g]) / 1000);
                    if (surface[g] - bottom < 8) surface[g] = bottom; // too little to stand: a dry salt flat
                    SaltLakes++;
                }
            }

            // The rain again, this time losing what the lakes dry up.
            for (int c = 0; c < _n; c++) _flow[c] = _ocean[c] ? 0 : _rain[c];
            for (int i = _n - 1; i >= 0; i--)
            {
                int cell = order[i];
                if (isOutlet[cell] && _group[cell] >= 0)
                {
                    int g = _group[cell];
                    _flow[cell] = inflow[g] == 0 ? 0 : _flow[cell] * Math.Max(0, inflow[g] - drying[g]) / inflow[g];
                }
                if (down[cell] >= 0) _flow[down[cell]] += _flow[cell];
            }

            var waters = Waters[SimLevel];
            var surfaces = Surfaces[SimLevel];
            var resources = Resources[SimLevel];
            ulong drySalt = Salt(DrySalt);
            for (int c = 0; c < _n; c++)
            {
                int g = _group[c];
                if (_ocean[c]) (waters[c], surfaces[c]) = (WaterKind.Ocean, 0);
                else if (g >= 0 && height[c] < surface[g]) (waters[c], surfaces[c]) = (WaterKind.Lake, surface[g]);
                else if (g >= 0)
                {
                    (waters[c], surfaces[c]) = (WaterKind.DryLake, height[c]);
                    if (resources[c] == Resource.None && Roll(Hash(drySalt, c), 100) < 15) resources[c] = Resource.Salt;
                }
                else (waters[c], surfaces[c]) = (WaterKind.None, height[c]);
            }

            // Rivers: from every hex that gathers enough water, except inside a lake basin, where only an overflowing lake's
            // outlet runs on.
            for (int c = 0; c < _n; c++)
            {
                _down[c] = -1;
                int g = _group[c];
                if (_ocean[c] || down[c] < 0 || _flow[c] < RiverFlow) continue;
                if (g >= 0 && !(isOutlet[c] && surface[g] == rims[g])) continue;
                _down[c] = down[c];
                for (int d = 0; d < 6; d++) if (_nb[c * 6 + d] == down[c]) _downSide[c] = d;
            }
        }

        /// <summary>Marks a river running out of one hex through side d into the next, keeping the bigger size on each.</summary>
        private static void Link(byte[] rivers, int from, int d, int to, int size)
        {
            rivers[from] = (byte)(Math.Max(rivers[from] >> 6, size) << 6 | (rivers[from] & 63) | 1 << d);
            rivers[to] = (byte)(Math.Max(rivers[to] >> 6, size) << 6 | (rivers[to] & 63) | 1 << (d + 3) % 6);
        }

        private static int RiverSize(long flow)
        {
            int size = 0;
            while (size < 3 && flow >= RiverSizes[size + 1]) size++;
            return size;
        }

        // ---- Land ----

        /// <summary>
        /// What a hex looks like, from what the generator worked out. rugged is the biggest drop to a neighbour; scale says how
        /// big a drop counts as rugged on this level (per thousand of level 3's). summit means no neighbour is higher.
        /// </summary>
        private static Land Classify(int height, WaterKind water, int surface, int temperature, int rain, int rugged, long flow,
            bool coast, bool summit, int scale, ulong hash)
        {
            if (water == WaterKind.Ocean) return height > -150 ? Land.ShallowWater : height > -1800 ? Land.Water : Land.DeepWater;
            if (water == WaterKind.Lake) return surface - height < 60 ? Land.ShallowWater : Land.Water;
            if (water == WaterKind.DryLake) return Land.Sand; // salt flats
            int steep = rugged * 1000 / scale;
            if ((temperature < -60 && rain >= 150) || temperature < -120) return Land.IceCap;
            if (height >= 4400 || (height >= 3000 && summit)) return Land.Peak;
            if (height >= 2200 || (height >= 1300 && steep >= 900)) return Land.Mountain;
            if (temperature < -20) return Land.Tundra;
            if (height >= 1000) return steep >= 500 ? Land.Hill : Land.HighLand;
            if (steep >= 400 || (height >= 700 && steep >= 200)) return Land.Hill;

            int dryness = 350 + 4 * Math.Max(temperature, 0); // how much water the warmth could dry up
            int wet = rain * 100 / dryness;
            if (flow >= RiverSizes[2]) return wet >= 120 && height < 100 ? Land.Swamp : Land.LowLand; // flood plains
            if (wet < 25) return steep < 150 && !coast && flow < RiverFlow ? Land.Dunes : Land.Sand;
            bool beach = coast && temperature >= 120 && height < 80 && Roll(hash, 3) == 0;
            if (wet < 50) return beach ? Land.Sand : Land.Land;
            if (height < 120 && steep < 80 && wet >= 110) return Land.Swamp;
            if (temperature >= 200 && wet >= 120) return Land.Jungle;
            if (wet >= 90) return Land.Forest;
            if (beach) return Land.Sand;
            return height < 250 ? Land.LowLand : Land.Land;
        }

        /// <summary>
        /// The biggest drop from a hex to a neighbour, whether none is higher, and whether it's by the sea. Heights are of the
        /// surface, so the sea and lakes count as flat.
        /// </summary>
        private static (int Rugged, bool Summit, bool Coast) Around(int cell, int[] surface, WaterKind[] water, int[] nb)
        {
            int rugged = 0;
            bool summit = true, coast = false;
            for (int d = 0; d < 6; d++)
            {
                int next = nb[cell * 6 + d];
                int other = surface[next];
                rugged = Math.Max(rugged, Math.Abs(surface[cell] - other));
                if (other > surface[cell]) summit = false;
                if (water[next] == WaterKind.Ocean) coast = true;
            }
            return (rugged, summit, coast);
        }

        private void FinishLevel3(int[] height)
        {
            Array.Copy(height, Heights[SimLevel], _n);
            var rivers = Rivers[SimLevel];
            for (int c = 0; c < _n; c++)
            {
                Temperatures[SimLevel][c] = Temperature(_warmth[c], Surfaces[SimLevel][c]);
                Rains[SimLevel][c] = _rain[c];
                if (_down[c] >= 0) Link(rivers, c, _downSide[c], _down[c], RiverSize(_flow[c]));
            }
            ulong beach = Salt(BeachSalt + SimLevel);
            for (int c = 0; c < _n; c++)
            {
                var (rugged, summit, coast) = Around(c, Surfaces[SimLevel], Waters[SimLevel], _nb);
                Lands[SimLevel][c] = Classify(height[c], Waters[SimLevel][c], Surfaces[SimLevel][c], Temperatures[SimLevel][c],
                    _rain[c], rugged, _down[c] >= 0 ? _flow[c] : 0, coast, summit, 1000, Hash(beach, c));
            }
        }

        /// <summary>
        /// Level 4: each hex leans towards the level 3 neighbour it faces, with bumps as big as the ground round it is rough.
        /// Rivers run from the middle of one level 3 hex, through the small hex on its downstream side and the one facing it
        /// across the border, to the middle of the next. Those hexes are the valley floor. A deposit lies under one small hex.
        /// </summary>
        private void AddDetail()
        {
            const int L = Deepest;
            int[] h3 = Heights[SimLevel], s3 = Surfaces[SimLevel];
            WaterKind[] w3 = Waters[SimLevel];
            int[] nb4 = Neighbours[L];
            int[] height = Heights[L];
            int[] surface = Surfaces[L];
            WaterKind[] water = Waters[L];
            long[] flow = new long[_n * 7];
            byte[] rivers = Rivers[L];
            ulong detail = Salt(DetailSalt);
            var smooth = new int[_n * 7]; // before the bumps: what decides where the water is, so shores come out clean
            for (int a = 0; a < _n; a++)
            {
                var (rugged, _, _) = Around(a, s3, w3, _nb);
                for (int p = 0; p < 7; p++)
                {
                    int c = a * 7 + p;
                    smooth[c] = p == 0 ? h3[a] : (5 * h3[a] + 2 * h3[_nb[a * 6 + p - 1]]) / 7;
                    height[c] = smooth[c] + (Roll(Hash(detail, c), 2001) - 1000) * (rugged / 5 + 15) / 1000;
                }
            }
            // The valley floors, in a fixed order, so where two rivers' hexes meet both versions agree.
            for (int a = 0; a < _n; a++)
            {
                int b = _down[a];
                if (b < 0) continue;
                int side = _downSide[a], back = (side + 3) % 6;
                int mid = (h3[a] + h3[b]) / 2;
                height[a * 7] = smooth[a * 7] = h3[a];
                height[a * 7 + side + 1] = smooth[a * 7 + side + 1] = mid;
                height[b * 7 + back + 1] = smooth[b * 7 + back + 1] = mid;
                height[b * 7] = smooth[b * 7] = h3[b];
            }
            for (int a = 0; a < _n; a++)
                for (int p = 0; p < 7; p++)
                {
                    int c = a * 7 + p;
                    bool facesSea = p > 0 && w3[_nb[a * 6 + p - 1]] == WaterKind.Ocean;
                    switch (w3[a])
                    {
                        case WaterKind.Ocean:
                            water[c] = smooth[c] <= 0 ? WaterKind.Ocean : WaterKind.None;
                            break;
                        case WaterKind.Lake:
                            water[c] = smooth[c] < s3[a] ? WaterKind.Lake : WaterKind.None;
                            break;
                        case WaterKind.DryLake:
                            water[c] = WaterKind.DryLake;
                            break;
                        default:
                            water[c] = smooth[c] <= 0 && facesSea ? WaterKind.Ocean : WaterKind.None;
                            break;
                    }
                    if (water[c] == WaterKind.Ocean) height[c] = Math.Min(height[c], -1);
                    else if (water[c] == WaterKind.Lake) height[c] = Math.Min(height[c], s3[a] - 1);
                    else height[c] = Math.Max(height[c], 1);
                    surface[c] = water[c] == WaterKind.Ocean ? 0 : water[c] == WaterKind.Lake ? s3[a] : height[c];
                    Temperatures[L][c] = Temperature(_warmth[a], surface[c]);
                    Rains[L][c] = _rain[a];
                }

            // River sides on level 4.
            void Join(int from, int to, int size, long through)
            {
                for (int d = 0; d < 6; d++)
                {
                    if (nb4[from * 6 + d] != to) continue;
                    Link(rivers, from, d, to, size);
                    flow[from] = Math.Max(flow[from], through);
                    flow[to] = Math.Max(flow[to], through);
                    return;
                }
            }
            for (int a = 0; a < _n; a++)
            {
                int b = _down[a];
                if (b < 0) continue;
                int side = _downSide[a], size = RiverSize(_flow[a]);
                int outer = a * 7 + side + 1, inner = b * 7 + (side + 3) % 6 + 1;
                Join(a * 7, outer, size, _flow[a]);
                Join(outer, inner, size, _flow[a]);
                Join(inner, b * 7, size, _flow[a]);
            }

            ulong deposit = Salt(DepositSalt);
            for (int a = 0; a < _n; a++)
                if (Resources[SimLevel][a] != Resource.None) Resources[L][a * 7 + Roll(Hash(deposit, a), 7)] = Resources[SimLevel][a];

            ulong beach = Salt(BeachSalt + L);
            for (int c = 0; c < _n * 7; c++)
            {
                var (rugged, summit, coast) = Around(c, surface, water, nb4);
                Lands[L][c] = Classify(height[c], water[c], surface[c], Temperatures[L][c], Rains[L][c], rugged, flow[c], coast,
                    summit, 450, Hash(beach, c));
            }
        }

        /// <summary>
        /// Levels 1 and 2 sum up the level 3 hexes inside them: the commonest land (the earlier one on a tie), average heights
        /// and weather, the best resource, and only the bigger rivers that cross from one to the next.
        /// </summary>
        private void SumUp(int level)
        {
            int span = 1;
            for (int l = level; l < SimLevel; l++) span *= 7;
            int size = _n / span;
            int least = SimLevel - level; // the smallest river shown: big rivers on level 1, rivers on level 2
            var counts = new int[Enum.GetValues(typeof(Land)).Length];
            for (int x = 0; x < size; x++)
            {
                Array.Clear(counts, 0, counts.Length);
                long height = 0, wetHeight = 0, surface = 0, warmth = 0, rain = 0;
                int lake = 0, ocean = 0;
                Resource best = Resource.None;
                for (int c = x * span; c < (x + 1) * span; c++)
                {
                    counts[(int)Lands[SimLevel][c]]++;
                    height += Heights[SimLevel][c];
                    surface += Surfaces[SimLevel][c];
                    warmth += Temperatures[SimLevel][c];
                    rain += Rains[SimLevel][c];
                    if (Waters[SimLevel][c] == WaterKind.Lake) lake++;
                    if (Waters[SimLevel][c] == WaterKind.Ocean) ocean++;
                    if (Waters[SimLevel][c] is WaterKind.Lake or WaterKind.Ocean) wetHeight += Heights[SimLevel][c];
                    if (Resources[SimLevel][c] > best) best = Resources[SimLevel][c];
                }
                int most = 0;
                for (int i = 1; i < counts.Length; i++) if (counts[i] > counts[most]) most = i;
                Land land = (Land)most;
                bool wet = land <= Land.ShallowWater;
                Lands[level][x] = land;
                // A water hex's height is the average bottom of the water in it, a land hex's of everything in it.
                Heights[level][x] = wet && lake + ocean > 0 ? (int)(wetHeight / (lake + ocean)) : (int)(height / span);
                Waters[level][x] = !wet ? WaterKind.None : lake > ocean ? WaterKind.Lake : WaterKind.Ocean;
                Surfaces[level][x] = Waters[level][x] == WaterKind.Ocean ? 0 : Math.Max((int)(surface / span), 1);
                Temperatures[level][x] = (int)(warmth / span);
                Rains[level][x] = (int)(rain / span);
                Resources[level][x] = best;
            }
            int[] nb = Neighbours[level];
            byte[] rivers = Rivers[level];
            for (int a = 0; a < _n; a++)
            {
                int b = _down[a];
                if (b < 0 || RiverSize(_flow[a]) < least) continue;
                int from = a / span, to = b / span;
                if (from == to) continue;
                for (int d = 0; d < 6; d++)
                    if (nb[from * 6 + d] == to)
                    {
                        Link(rivers, from, d, to, RiverSize(_flow[a]));
                        break;
                    }
            }
        }

        // ---- Noise and other helpers ----

        private ulong Salt(int salt) => HexWorld.Mix(_seedMix ^ (ulong)salt);
        private static ulong Hash(ulong salt, int n) => HexWorld.Mix(salt ^ (ulong)n);
        private static int Roll(ulong hash, int below) => (int)((hash >> 1) % (ulong)below);

        /// <summary>
        /// Smooth random values on level amps.Length (2 or 3), roughly between -amp and amp for each amp added up. Each level
        /// adds its own random values to the one above's, then blurs them twice, so there are big swells and small bumps.
        /// </summary>
        private int[] Noise(int salt, params int[] amps)
        {
            int[] values = new int[0];
            for (int level = 1; level <= amps.Length; level++)
            {
                int[] nb = Neighbours[level];
                int size = nb.Length / 6;
                ulong key = Salt(salt + level - 1);
                var next = new int[size];
                for (int n = 0; n < size; n++)
                    next[n] = (level > 1 ? values[n / 7] : 0) + (Roll(Hash(key, n), 2001) - 1000) * amps[level - 1] / 1000;
                values = Blur(Blur(next, nb), nb);
            }
            return values;
        }

        private static int[] Blur(int[] values, int[] nb)
        {
            var blurred = new int[values.Length];
            for (int c = 0; c < values.Length; c++)
            {
                int total = values[c] * 2;
                for (int d = 0; d < 6; d++) total += values[nb[c * 6 + d]];
                blurred[c] = total / 8;
            }
            return blurred;
        }

        /// <summary>Steps from the nearest source, through hexes that can be entered (all, if enter is null). -1 if out of reach.</summary>
        private int[] Distances(bool[] sources, bool[]? enter, int limit)
        {
            var distance = new int[_n];
            Array.Fill(distance, -1);
            var queue = new Queue<int>();
            for (int c = 0; c < _n; c++)
                if (sources[c])
                {
                    distance[c] = 0;
                    queue.Enqueue(c);
                }
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                if (distance[cell] >= limit) continue;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[cell * 6 + d];
                    if (distance[next] >= 0 || (enter != null && !enter[next])) continue;
                    distance[next] = distance[cell] + 1;
                    queue.Enqueue(next);
                }
            }
            return distance;
        }

        private static int Max(int[] values)
        {
            int best = 0;
            foreach (int v in values) best = Math.Max(best, v);
            return best;
        }

        private static int Isqrt(int x) => (int)Isqrt((long)x);

        private static long Isqrt(long x)
        {
            long r = (long)Math.Sqrt(x);
            while (r * r > x) r--;
            while ((r + 1) * (r + 1) <= x) r++;
            return r;
        }

        private sealed class Dice
        {
            private ulong _state;
            public Dice(ulong state) { _state = state; }

            public int Below(int n)
            {
                ulong value = HexWorld.Mix(_state);
                unchecked { _state += 0x9E3779B97F4A7C15; }
                return (int)(value % (ulong)n);
            }
        }
    }
}
