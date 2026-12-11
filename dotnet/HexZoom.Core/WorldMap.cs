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

    /// <summary>What the air over a zone does, which makes the climate of the landmass round it.</summary>
    public enum Climate
    {
        /// <summary>Bitterly cold air sits over it, like Antarctica's or Siberia's.</summary>
        Cold,
        /// <summary>Cool air with ordinary weather, like Europe's.</summary>
        Mild,
        /// <summary>Hot air sinks and spreads out, so no clouds form and no sea air gets in, like over the Sahara.</summary>
        Dry,
        /// <summary>Hot air rises and draws in wet air from all round, like over the Amazon.</summary>
        Wet
    }

    /// <summary>
    /// A climate zone: a level 1 hex and the 6 round it, at the middle of a landmass. Its climate is strongest there and
    /// fades into its neighbours' across the coasts and seas between.
    /// </summary>
    public sealed class Zone
    {
        public Climate Climate { get; internal set; }
        /// <summary>The level 1 hex in the middle.</summary>
        public int Middle { get; }

        internal Zone(int middle) { Middle = middle; }
    }

    /// <summary>
    /// Makes a world the way a real one is made, on the level 3 hexes. First the rock: plates of crust drift, continents ride on
    /// them, and where plates meet, mountains, trenches, rifts and island arcs form, with ores and fuels where those rocks are.
    /// Then the planet is filled with water up to a sea level. Then the weather: wind carries water off the sea and drops it as
    /// rain or snow, most of all where air climbs mountains. Then the rivers: every hex drains downhill, the water adds up,
    /// and rivers cut valleys into the land. Waves cut cliffs and bays into the coasts and spread the sand along them. Hollows fill into lakes, and lakes in dry places never fill enough to overflow.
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
        private static readonly long[] RiverSizes = { 0, RiverFlow, RiverFlow * 6, RiverFlow * 40 }; // a stream is less than a river
        private const int SteepSlope = 500; // where the ground drops more metres than this to the next hex, less water is enough
        private const long SteepFlow = 2500; // but never less than this
        private const long SourceFlow = 600; // a river is followed up to where it has this much left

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
        /// <summary>How much water that river carries, for drawing it as wide as it should be: see FlowCode. 0 if there's none.</summary>
        public byte[][] Flows { get; } = new byte[Deepest + 1][];
        public Resource[][] Resources { get; } = new Resource[Deepest + 1][];
        /// <summary>
        /// What the waves do, for the sea and, on levels 3 and 4, the land beside it. Bits 0-1: how much sand lies on the shore (1 some,
        /// a beach, 2 plenty). Bits 2-3: how strong the waves are. Bit 4: a cliff. Elsewhere it's 0.
        /// </summary>
        public byte[][] Shores { get; } = new byte[Deepest + 1][];
        /// <summary>For each level 3 sea hex, how strong the waves are, from 0 to 1000. 0 on land.</summary>
        public int[] Waves => _waves;

        /// <summary>For each level 3 hex, the level 3 hex its river runs into, or -1 if it has no river leaving it.</summary>
        public int[] Downstream => _down;

        public List<Plate> Plates { get; } = new List<Plate>();
        /// <summary>How much of the planet the sea was filled to cover, as a percentage.</summary>
        public int WaterShare { get; private set; }
        /// <summary>The direction the wind mostly blows towards, 0 to 5 on the level 2 grid.</summary>
        public int Wind { get; private set; }
        /// <summary>The climate zones, one at the middle of each landmass big enough to have one.</summary>
        public List<Zone> Zones { get; } = new List<Zone>();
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
        private readonly bool[] _sinking; // a rift valley's floor, which sinks as fast as mud fills it
        private readonly int[] _squeeze; // how hard two plates crumple the crust here, per thousand, or 0
        private readonly bool[] _volcanic; // under a volcano: hard rock the waves wear slowly
        // The weather and the water
        private readonly int[] _warmth; // tenths of a degree at sea level
        private readonly int[] _rain;
        private readonly bool[] _ocean;
        private readonly long[] _flow;
        private readonly int[] _down; // where each hex's river goes, or -1
        private readonly int[] _downSide;
        private readonly int[] _group; // which lake basin, or -1
        // The coasts
        private int[] _winds = new int[0]; // which way the wind blows over each level 2 hex
        private int[] _swell = new int[0]; // how strong the waves travelling each way are: direction d at 6n + d
        private readonly int[] _waves;
        private readonly int[] _sand; // how much lies on the shore, in each sea hex beside land
        private readonly int[] _worn; // how many metres of rock the waves have cut from the foot of each land hex

        private const int NoEdge = 0, Collision = 1, Andes = 2, Trench = 3, Arc = 4, Rift = 5, Ridge = 6, Passive = 7;
        private const int Reach = 8; // how far into a plate its edge is felt, in level 3 hexes
        private const int SpreadReach = 12; // how far in the crust that a collision thickens can spread
        // A hotspot leaves a chain of this many volcanoes, each 3 hexes behind the last.
        private const int ChainLength = 5;
        // An island arc's volcanoes stand along the stretches of its crest where molten rock wells up (where smooth noise is over
        // ArcQuiet), more and taller towards the middle of a stretch. The rest of the arc stays deep under the sea.
        private const int ArcQuiet = 250, ArcFull = 250;
        private const int ArcVents = 350; // the chance, per thousand, of a volcano on each hex of the crest where the most rock wells up

        // Height in metres at 0, 1, 2 ... hexes from a plate edge, for each kind of edge, when the plates meet head on.
        private static readonly int[][] Profiles =
        {
            Array.Empty<int>(),
            new[] { 4200, 4000, 3300, 2400, 1600, 900, 400, 150 },    // two continents crumple: a range with a plateau behind it
            new[] { 2000, 3800, 2900, 1600, 700, 250 },               // ocean floor dives under a continent: a coastal range
            new[] { -2800, -1000, -250 },                              // the diving side: a trench
            new[] { 500, 1000, 1000, 700, 350 },                       // ocean floor dives under ocean floor: an island arc's ridge
            Array.Empty<int>(),                                        // a continent pulled apart: see RiftLift
            new[] { 1300, 1200, 1050, 850, 650, 450, 250, 100 },       // ocean floor pulled apart: hot new floor, sinking as it cools
            new[] { 1000, 450, 100 },                                  // ocean floor pulling away from a continent
        };

        // A continent pulled apart bulges up, this many metres at 0, 1, 2 ... hexes from the rift, as hot rock wells up under it.
        // The rift valley drops about RiftDrop along the top of the bulge, and is RiftWidth thousandths of a hex from middle to side.
        private static readonly int[] RiftSwell = { 900, 900, 800, 650, 450, 250, 100, 0 };
        private const int RiftDrop = 900, RiftWidth = 1500;
        private const int RiftWander = 3000; // how far the valley strays from the plate edge, in thousandths of a hex

        // Unit vectors times 100: the 6 hex directions, and 12 headings 30 degrees apart.
        private static readonly int[] SideX = { 100, 50, -50, -100, -50, 50 }, SideY = { 0, 87, 87, 0, -87, -87 };
        private static readonly int[] StepX = { 2, 1, -1, -2, -1, 1 }, StepY = { 0, 1, 1, 0, -1, -1 }; // in half hexes and rows
        private static readonly int[] HeadX = { 100, 87, 50, 0, -50, -87, -100, -87, -50, 0, 50, 87 };
        private static readonly int[] HeadY = { 0, 50, 87, 100, 87, 50, 0, -50, -87, -100, -87, -50 };

        // Salts, so each kind of noise is different.
        private const int FertileSalt = 1, HeightSalt = 4, RuggedSalt = 7, WarmthSalt = 10, WindSalt = 13, ResourceSalt = 16,
            DrySalt = 17, DetailSalt = 18, DepositSalt = 19, VolcanoSalt = 21, ArcSalt = 22, ZoneSalt = 23, RiftSalt = 26,
            MagmaSalt = 29, WornSalt = 32, SpreadSalt = 34, SwellSalt = 37, TableSalt = 39, HardSalt = 40;

        // The climate zones. Distances are squared, in level 2 hexes: 7 of them is one level 1 hex.
        private static readonly int[] ZoneWarmth = { -250, 140, 350, 320 }; // sea level warmth each Climate pulls towards, in tenths of a degree
        private const int ZoneCore = 16; // the 7 level 1 hexes of a zone, where it's at full strength
        private const int ZoneReach = 330; // where a zone's air stops pushing the winds about: 7 level 1 hexes out
        private const int ZoneBlurs = 8; // how widely land counts towards a zone's middle: mostly within 3 or 4 level 1 hexes
        private const int ZonesApart = 350; // middles closer than this share one zone
        private const int OpenWarmth = 160, OpenDistance = 2500; // far from every zone it's mild, as if one were always this far off
        private const int RainScale = 160; // millimetres a year for every 100 of water fallen
        private const int Push = 170; // how hard a zone's air blows out or in, when the prevailing wind is 100
        private const int SinkingRain = 200; // how much of the usual rain falls where air sinks, per thousand
        private const int Fronts = 90; // water that storm fronts bring each round where it's mild, whichever way the wind blows
        private const int RisingRain = 200; // how much more of the air's water falls where it rises, per thousand
        private const int Breathed = 750, RisingBreathed = 100; // how much of the rain plants and lakes give back to the air, per thousand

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
            _volcanic = new bool[_n];
            _squeeze = new int[_n];
            _sinking = new bool[_n];
            _warmth = new int[_n];
            _rain = new int[_n];
            _ocean = new bool[_n];
            _flow = new long[_n];
            _down = new int[_n];
            _downSide = new int[_n];
            _group = new int[_n];
            _waves = new int[_n];
            _sand = new int[_n];
            _worn = new int[_n];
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
                Flows[level] = new byte[size];
                Resources[level] = new Resource[size];
                Shores[level] = new byte[size];
            }

            // The land: plates, continents, the rock's height and its volcanoes, then the sea poured in, the plains and
            // plateaus, and what lies in the rock.
            GrowPlates();
            GrowContinents();
            int[] height = Raise();
            FillWithWater(height);
            LevelLand(height);
            PlaceResources(height);
            // The water, working on that land: weather, rivers wearing it down, waves cutting cliffs and spreading the sand,
            // lakes, then land types from it all.
            MakeWeather(height);
            FindOcean(height);
            for (int pass = 0; pass < ErosionPasses; pass++) Erode(height, pass == ErosionPasses - 1);
            WearCoasts(height);
            SettleWater(height);
            FinishLevel3(height);
            AddDetail();
            for (int level = SimLevel - 1; level >= 1; level--) SumUp(level);
        }

        /// <summary>A hex's land on any level. Deeper than level 4, it's its level 4 hex's.</summary>
        public Land LandAt(int level, long number) => Lands[Math.Min(level, Deepest)][Deep(level, number)];

        /// <summary>How much water a hex's river carries: see Flows.</summary>
        public int FlowAt(int level, long number) => Flows[Math.Min(level, Deepest)][Deep(level, number)];

        public Ground GroundAt(int level, long number)
        {
            int l = Math.Min(level, Deepest), n = Deep(level, number);
            return new Ground(Heights[l][n], Surfaces[l][n], Waters[l][n], Temperatures[l][n], Rains[l][n], Rivers[l][n], Resources[l][n], Shores[l][n]);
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
            int[] stray = Noise(RiftSalt, 0, 9000, 3000);
            int[] magma = Noise(MagmaSalt, 1000, 2000, 0);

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
                if (_fromEdge[cell] + 1 >= SpreadReach) continue;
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
                int kind = s < 0 ? NoEdge : EdgeKind(press[s], _continental[s], _continental[across[s]], _plate[s] < _plate[across[s]]);
                if (kind == Collision || kind == Andes) _squeeze[c] = Math.Min(Math.Abs(press[s]), 500) * 1000 / 450;
                if (s >= 0 && _fromEdge[c] < Reach)
                {
                    _tectonic[c] = kind;
                    int[] profile = Profiles[kind];
                    int k = _fromEdge[c];
                    if (kind == Rift)
                    {
                        // Where the valley runs: along the plate edge, but wandering to one side or the other of it.
                        int side = _plate[s] < _plate[across[s]] ? 1 : -1;
                        int wander = Math.Clamp(stray[c], -RiftWander, RiftWander) * (Reach - k) / Reach;
                        int far = Math.Abs(side * (k * 1000 + 500) - wander);
                        lift = RiftLift(far, rugged[c]) * Math.Min(Math.Abs(press[s]), 500) / 450;
                        _sinking[c] = far < RiftWidth;
                    }
                    else if (k < profile.Length)
                    {
                        lift = profile[k] * Math.Min(Math.Abs(press[s]), 500) / 450;
                        // A mid-ocean ridge is a smooth swell, not a rugged range.
                        if (lift > 0 && kind != Ridge) lift = lift * Math.Clamp(1000 + rugged[c], 250, 1600) / 1000;
                    }
                }
                height[c] = ground + noise[c] + lift;
            }

            // Volcanoes. A hotspot under the crust builds one, then another as the plate drifts over it, so it leaves a chain
            // of older ones behind, each lower as it wears down and sinks. Each is a broad dome, or a few overlapping ones
            // from vents beside the first. Where molten rock wells up along an island arc, its volcanoes make a string of islands.
            var volcano = new int[_n];
            int hotspots = 1 + Plates.Count / 5;
            ulong volcanoSalt = Salt(VolcanoSalt);
            for (int i = 0; i < hotspots; i++)
            {
                int at = _dice.Below(_n);
                int rise = 4500 + _dice.Below(3000);
                Plate plate = Plates[_plate[at]];
                int behind = ((plate.Heading + 6) % 12 + 1) / 2 % 6; // the hex side nearest the way it came from
                for (int step = 0; step < ChainLength; step++)
                {
                    int top = rise * (ChainLength - step) / ChainLength;
                    int vents = 2 + Roll(Hash(volcanoSalt, i * 64 + step * 8), 3);
                    for (int v = 0; v < vents; v++)
                    {
                        ulong vent = Hash(volcanoSalt, i * 64 + step * 8 + v + 1), more = HexWorld.Mix(vent), most = HexWorld.Mix(more);
                        int centre = at, side = Roll(vent, 6), far = v == 0 ? 0 : 1 + Roll(more, 2);
                        for (int s = 0; s < far; s++) centre = _nb[centre * 6 + side];
                        Dome(volcano, centre, 3 + Roll(most, 2), v == 0 ? top : top * (60 + Roll(HexWorld.Mix(most), 41)) / 100, true);
                    }
                    for (int s = 0; s < 3; s++) at = _nb[at * 6 + behind];
                }
            }
            ulong arcSalt = Salt(ArcSalt);
            for (int c = 0; c < _n; c++)
            {
                if (_tectonic[c] != Arc || _fromEdge[c] != 1 || magma[c] <= ArcQuiet) continue;
                int flow = Math.Min(magma[c] - ArcQuiet, ArcFull) * 1000 / ArcFull;
                ulong key = Hash(arcSalt, c), more = HexWorld.Mix(key);
                if (Roll(key, 1000) < ArcVents * flow / 1000)
                    Dome(volcano, c, 3 + Roll(more, 2), 3400 + 800 * flow / 1000 + Roll(HexWorld.Mix(more), 1501), false);
            }
            for (int c = 0; c < _n; c++)
            {
                height[c] += volcano[c];
                _volcanic[c] = volcano[c] > 0;
            }
            return height;
        }

        /// <summary>
        /// Raises a round dome of rock, top metres high in the middle and sloping to nothing radius hexes out, where it is
        /// higher than any dome already there. Hexes high on a hotspot's dome are marked as the hotspot's.
        /// </summary>
        private void Dome(int[] volcano, int centre, int radius, int top, bool hotspot)
        {
            long reach = radius * radius * 10000L;
            // Out from the middle, keeping each hex's offset (times 100) and how many steps out it is.
            var cells = new List<int> { centre };
            var xs = new List<int> { 0 };
            var ys = new List<int> { 0 };
            var steps = new List<int> { 0 };
            var seen = new HashSet<int> { centre };
            for (int i = 0; i < cells.Count; i++)
            {
                long away = (long)xs[i] * xs[i] + (long)ys[i] * ys[i];
                if (away < reach)
                {
                    int lift = (int)(top * (reach - away) / reach);
                    int cell = cells[i];
                    if (lift > volcano[cell]) volcano[cell] = lift;
                    if (hotspot && lift * 2 >= top) _hotspot[cell] = true;
                }
                if (steps[i] > radius) continue;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[cells[i] * 6 + d];
                    if (!seen.Add(next)) continue;
                    cells.Add(next);
                    xs.Add(xs[i] + SideX[d]);
                    ys.Add(ys[i] + SideY[d]);
                    steps.Add(steps[i] + 1);
                }
            }
        }

        /// <summary>
        /// How much a continent pulled apart rises or sinks, so far (in thousandths of a hex) from the middle of the rift: a
        /// broad bulge with a narrow valley along its top, deep in some stretches and shallow in others. So most of a rift
        /// valley stays above the sea, with lakes in it, and the sea only gets in where the land was low already.
        /// </summary>
        private static int RiftLift(int far, int rugged)
        {
            int k = far / 1000;
            if (k >= RiftSwell.Length - 1) return 0;
            int swell = RiftSwell[k] + (RiftSwell[k + 1] - RiftSwell[k]) * (far - k * 1000) / 1000;
            if (far >= RiftWidth) return swell;
            return swell - RiftDrop * Math.Clamp(700 + rugged, 200, 1300) / 1000 * (RiftWidth - far) / RiftWidth;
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
            WaterShare = 66 + _dice.Below(7);
            var sorted = (int[])height.Clone();
            Array.Sort(sorted);
            int sea = sorted[(int)((long)_n * WaterShare / 100)];
            for (int c = 0; c < _n; c++) height[c] -= sea;
        }

        // Tablelands behind ranges: how high the spread crust stands where it spreads far and where it hardly does (metres, when the
        // plates meet head on), and how many thousandths of a hex it spreads from the plate edge, give or take.
        private const int SpreadTop = 3600, SpreadLow = 1400, SpreadWide = 4500;
        private const int RimWidth = 2000; // a tableland's side, from its top to its foot, in thousandths of a hex
        private const int SwellFrom = 120, SwellOver = 170; // where the mantle's swell noise lifts the land, and how soon it's at full height
        private const int SwellTop = 750, SwellVaries = 400; // how many metres it lifts it, and how much that differs from place to place

        /// <summary>
        /// Gives the land its plains and plateaus. Old crust, long out of reach of any plate edge, has been worn flat and low, or is
        /// still hilly where its rock is hard. Where plates crumple a continent, the thickened crust is too hot and weak to hold up
        /// more height, so it spreads out sideways, and debris fills the gaps between its ranges: a high tableland behind them, like
        /// Tibet or the Altiplano, wide in some stretches and missing in others. Beyond it the crust bends down under the load and
        /// fills with the mountains' debris, a plain. Elsewhere hot rock welling up deep below lifts a whole country at once, with
        /// its plains still flat on top and a steep rim towards the coast, like southern Africa. The thin, stretched crust under
        /// the sea's edge doesn't rise, so the coasts stay where they are.
        /// </summary>
        private void LevelLand(int[] height)
        {
            FindOcean(height);
            int[] fromSea = Distances(_ocean, null, 3);
            var broad = new int[_n];
            for (int c = 0; c < _n; c++) broad[c] = _ocean[c] ? 0 : Math.Max(height[c], 0);
            for (int i = 0; i < 4; i++) broad = Blur(broad, _nb);
            int[] worn = Noise(WornSalt, 2000, 600), spread = Noise(SpreadSalt, 10000, 5000, 3000);
            int[] swell = Noise(SwellSalt, 1600, 350), table = Noise(TableSalt, 1500);
            for (int c = 0; c < _n; c++)
            {
                if (height[c] <= 0) continue; // sea, or a hollow that mud will fill
                int near = fromSea[c] < 0 ? 3 : fromSea[c]; // steps from the sea, up to 3
                int k = _fromEdge[c], bumps = height[c] - broad[c];

                // How rough the land is, and how much of its height it has kept, both per thousand.
                int rough = Math.Clamp(700 + worn[c / 7] * 3, 100, 1900);
                int kept = 1000;
                if (_volcanic[c]) rough = 1000;
                else if (_squeeze[c] > 0 && k < 5) (rough, kept) = (700, 900); // worn down as it rises
                else if (_tectonic[c] != NoEdge && k < 5) rough = 900;
                else
                {
                    if (_squeeze[c] > 0) rough = Math.Min(rough, 300); // debris from the range beside it
                    kept = 350 + Math.Min(rough, 1250) * 500 / 1250;
                }
                int top = (broad[c] + bumps * rough / 1000) * kept / 1000;

                int lift = SwellTop + SwellVaries * Math.Clamp(table[c / 49], -400, 400) / 400;
                top += lift * Math.Clamp((swell[c / 7] - SwellFrom) * 1000 / SwellOver, 0, 1000) / 1000 * near / 3;

                if (_squeeze[c] > 0)
                {
                    int wide = SpreadWide + spread[c];
                    int plateau = Math.Clamp(SpreadLow + (wide - 4000) * (SpreadTop - SpreadLow) / 5000, SpreadLow, SpreadTop);
                    plateau = plateau * Math.Min(_squeeze[c] + 250, 1000) / 1000 * Math.Clamp((wide - k * 1000) * 1000 / RimWidth, 0, 1000) / 1000;
                    top = Math.Max(top, plateau * near / 3 + bumps * 300 / 1000);
                }
                height[c] = Math.Max(top, 1);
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
        /// The zones decide where it's warm and where the air sinks or rises. The wind blows mostly one way, bending a little from
        /// place to place, out of the dry zones and into the wet ones. Over the sea it picks up water, more where it's warm.
        /// Over land it drops some as rain or snow: much more where it has to climb, so mountains are wet on the windward
        /// side and dry behind, and hardly any where the air sinks. Worked out on level 2.
        /// </summary>
        private void MakeWeather(int[] height)
        {
            Wind = _dice.Below(6);
            PlaceZones(height);
            int[] nb2 = Neighbours[2];
            int n2 = _n / 7;
            var pull = new long[n2]; // all the zones' weights, and the warmth they add up to
            var warmest = new long[n2];
            var sinking = new int[n2];
            var rising = new int[n2];
            var mild = new int[n2];
            var blowX = new int[n2];
            var blowY = new int[n2];
            const long open = 1000000000L / OpenDistance;
            Array.Fill(pull, open);
            Array.Fill(warmest, open * OpenWarmth);
            int[] ragged = Noise(ZoneSalt, 0, 900);
            foreach (Zone zone in Zones)
            {
                var (away, xs, ys) = Away(zone.Middle * 7);
                int warmthHere = ZoneWarmth[(int)zone.Climate];
                bool dry = zone.Climate == Climate.Dry, wet = zone.Climate == Climate.Wet;
                int[] strength = dry ? sinking : wet ? rising : mild;
                for (int x = 0; x < n2; x++)
                {
                    long weight = 1000000000L / (ZoneCore * 3 + away[x]);
                    pull[x] += weight;
                    warmest[x] += weight * warmthHere;
                    if (zone.Climate == Climate.Cold) continue;
                    int far = away[x] * (1000 + Math.Clamp(ragged[x], -400, 400)) / 1000;
                    if (far >= ZoneReach) continue;
                    int felt = far <= ZoneCore ? 1000 : 1000 * (ZoneReach - far) / (ZoneReach - ZoneCore);
                    strength[x] = Math.Max(strength[x], felt);
                    if (away[x] == 0 || (!dry && !wet)) continue;
                    int length = Math.Max(1, Isqrt(away[x] * 100)), sign = dry ? 1 : -1; // in tenths of a hex
                    blowX[x] += sign * Push * felt / 1000 * xs[x] * 5 / length; // xs counts half hexes, ys rows 0.87 apart
                    blowY[x] += sign * Push * felt / 1000 * ys[x] * 87 / 10 / length;
                }
            }
            int[] warmth = Noise(WarmthSalt, 2200, 900, 0);
            for (int c = 0; c < _n; c++) _warmth[c] = (int)(warmest[c / 7] / pull[c / 7]);
            int[] smoothed = Blur(_warmth, _nb);
            for (int c = 0; c < _n; c++) _warmth[c] = smoothed[c] + warmth[c] / 14;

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
            int[] bend = Noise(WindSalt, 1000, 400);
            var wind = new int[n2];
            for (int x = 0; x < n2; x++)
            {
                int w = (Wind + (bend[x] < -60 ? 5 : bend[x] > 60 ? 1 : 0)) % 6;
                int wx = SideX[w] + blowX[x], wy = SideY[w] + blowY[x], most = int.MinValue;
                for (int d = 0; d < 6; d++)
                {
                    int along = wx * SideX[d] + wy * SideY[d];
                    if (along <= most) continue;
                    most = along;
                    wind[x] = d;
                }
            }
            _winds = wind;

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
                    int holds = Math.Clamp(2000 + 15 * heat[x], 500, 6000); // cold air can't carry much
                    inflow = Math.Min(inflow, holds);
                    int climb = Math.Max(0, high[x] - Math.Max(high[up], 0)); // none at sea
                    int share = Math.Min(500, 120 + climb * 1000 / 2500 + (heat[x] < 0 ? 80 : 0) + RisingRain * rising[x] / 1000);
                    share = share * (1000 - (1000 - SinkingRain) * sinking[x] / 1000) / 1000;
                    int rain = inflow * share / 1000;
                    // Plants and lakes give some back, and fronts bring some behind mountains too.
                    next[x] = inflow - rain + rain * (Breathed + RisingBreathed * rising[x] / 1000) / 1000 + Fronts * mild[x] / 1000;
                    fallen[x] = rain;
                    if (sea[x]) next[x] = Math.Min(holds, inflow + 300 + 3 * Math.Max(heat[x], 0));
                }
                water = next;
            }

            // The winds shift with the seasons, so over the year the rain is spread about.
            fallen = Blur(Blur(fallen, nb2), nb2);
            // Down to level 3: smooth it a little, then more where the ground climbs into the wind. Hollows below the sea get
            // their rain too: they silt up into land later.
            for (int c = 0; c < _n; c++) _rain[c] = fallen[c / 7] * RainScale / 100;
            int[] smooth = Blur(_rain, _nb);
            for (int c = 0; c < _n; c++)
            {
                int up = _nb[c * 6 + (wind[c / 7] + 3) % 6];
                int climb = Math.Max(0, height[c] - Math.Max(height[up], 0));
                _rain[c] = smooth[c] * (1000 + Math.Min(climb, 2000) * 400 / 1000) / 1000;
            }
        }

        /// <summary>
        /// Puts a zone at the middle of each continent: the level 1 hex with the most of its land in and around it, unless
        /// another zone is close by. Going by so much land at once, a lake or a valley hardly moves it. One zone, chosen by the
        /// dice, is cold. The two furthest from it are hot, one dry and one wet, and all the rest are mild.
        /// </summary>
        private void PlaceZones(int[] height)
        {
            int continents = 0;
            for (int c = 0; c < _n; c++) continents = Math.Max(continents, _crust[c] + 1);
            var aways = new List<int[]>();
            for (int i = 0; i < continents; i++)
            {
                var land = new int[_n / 49];
                for (int c = 0; c < _n; c++) if (_crust[c] == i && height[c] > 0) land[c / 49] += 10000;
                for (int b = 0; b < ZoneBlurs; b++) land = Blur(land, Neighbours[1]);
                int middle = 0;
                for (int x = 1; x < land.Length; x++) if (land[x] > land[middle]) middle = x;
                if (land[middle] == 0) continue;
                bool room = true;
                foreach (int[] other in aways) if (other[middle * 7] < ZonesApart) room = false;
                if (!room) continue;
                Zones.Add(new Zone(middle));
                aways.Add(Away(middle * 7).Squared);
            }
            if (Zones.Count == 0) return;

            int[] fromCold = aways[_dice.Below(Zones.Count)];
            Zones.Sort((a, b) => fromCold[a.Middle * 7] != fromCold[b.Middle * 7]
                ? fromCold[a.Middle * 7].CompareTo(fromCold[b.Middle * 7]) : a.Middle.CompareTo(b.Middle));
            // One cold, one dry and one wet zone, or as many of those as there's room for. A lone zone is mild.
            int last = Zones.Count - 1, dry = last - 1 + _dice.Below(2);
            for (int i = 0; i <= last; i++)
                Zones[i].Climate = last == 0 ? Climate.Mild : i == 0 ? Climate.Cold : i == dry ? Climate.Dry
                    : i >= last - 1 ? Climate.Wet : Climate.Mild;
        }

        /// <summary>
        /// How far every level 2 hex is from one of them, squared, going the shortest way round, and which way: x in half hexes,
        /// y in rows. Works outwards from the centre, and again wherever a shorter way round turns up.
        /// </summary>
        private (int[] Squared, int[] X, int[] Y) Away(int centre)
        {
            int[] nb = Neighbours[2];
            int size = nb.Length / 6;
            var squared = new int[size];
            var xs = new int[size];
            var ys = new int[size];
            Array.Fill(squared, int.MaxValue);
            squared[centre] = 0;
            var queue = new Queue<int>();
            queue.Enqueue(centre);
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                for (int d = 0; d < 6; d++)
                {
                    int next = nb[cell * 6 + d], x = xs[cell] + StepX[d], y = ys[cell] + StepY[d], far = (x * x + 3 * y * y) / 4;
                    if (far >= squared[next]) continue;
                    squared[next] = far;
                    xs[next] = x;
                    ys[next] = y;
                    queue.Enqueue(next);
                }
            }
            return (squared, xs, ys);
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
            var last = new int[top + 1];
            Array.Fill(first, -1);
            var next = new int[_n];
            var reached = new bool[_n];
            for (int c = 0; c < _n; c++)
            {
                if (!_ocean[c]) continue;
                reached[c] = true;
                filled[c] = 0;
                down[c] = -1;
                Queue(first, last, next, 0, c);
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
                    Queue(first, last, next, level, other);
                }
            }
        }

        /// <summary>Puts a hex at the back of the queue for its height, so hexes at the same height come out first in, first out.</summary>
        private static void Queue(int[] first, int[] last, int[] next, int level, int cell)
        {
            next[cell] = -1;
            if (first[level] < 0) first[level] = cell;
            else next[last[level]] = cell;
            last[level] = cell;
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
        /// On the last pass, what's cut away is followed down to the sea. Some of it is sand, left at the river's mouth.
        /// </summary>
        private void Erode(int[] height, bool last)
        {
            long[] load = last ? new long[_n] : new long[0];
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
                if (last) load[cell] = height[cell] - lowered;
                height[cell] = lowered;
            }
            if (last)
                for (int i = _n - 1; i >= 0; i--)
                {
                    int cell = order[i], to = down[cell];
                    if (to < 0 || _ocean[cell] || filled[cell] > height[cell]) continue; // mud stays behind in hollows
                    if (_ocean[to]) _sand[to] += (int)(load[cell] * RiverSand / 100);
                    else load[to] += load[cell];
                }
            // What the water carries settles in the hollows, so all but the deepest silt up into flat plains. A rift valley's
            // floor keeps sinking, so its long lakes last.
            for (int c = 0; c < _n; c++)
                if (!_ocean[c] && !_sinking[c] && filled[c] > height[c]) height[c] += (filled[c] - height[c]) * Silting / 100;
        }

        private const int Silting = 50; // how much of a hollow fills with mud on each pass, as a percentage

        // ---- The coasts ----

        // How strong the waves a wind raises are, travelling its way, 60 degrees off it, 120 degrees off and against it, as a
        // percentage. Storms and swell from far away bring some from everywhere.
        private static readonly int[] Blown = { 100, 70, 40, 30, 40, 70 };
        private const int Fetch = 24; // after this many hexes of open sea, waves grow no more
        private const int WavePasses = 6, WaveCut = 28; // so many passes, each cutting this many metres off ordinary rock
        private const int CalmWaves = 600; // waves weaker than this, from all the sea round a hex together, only move sand
        private const int ShelfDepth = -15; // what's left where the waves have cut a hex right away: a shallow shelf
        private const int RockSand = 80, RiverSand = 300; // how much of what waves and rivers wear away is sand, as a percentage
        private const int DriftRounds = 12;
        private const int StormLoss = 60; // how much sand the biggest waves drag out to sea each round, per thousand
        private const int SiltWaves = 600, NewLand = 4; // calmer water than this can silt up into land this high
        private const int SomeSand = 8, PlentyOfSand = 40; // what makes a beach, and what buries the whole shore
        private const int CliffWaves = 450; // waves this strong against one side of a hex keep it steep
        private const int CliffLow = 40, CliffMost = 260; // a cliff is at least this high, and the waves don't keep one higher than this

        /// <summary>
        /// The waves. They grow as they cross open water, so they're strong where the wind has a long run over the sea and weak in
        /// bays and behind islands, and they lose strength over shallows. Worked out for waves travelling in each of the 6
        /// directions, which a little spreading at the end bends round headlands.
        /// </summary>
        private void MakeWaves(int[] height)
        {
            var grown = new int[_n * 6];
            Array.Fill(grown, 1000);
            for (int c = 0; c < _n; c++)
            {
                if (!_ocean[c]) continue;
                for (int d = 0; d < 6; d++)
                {
                    if (_ocean[_nb[c * 6 + (d + 3) % 6]]) continue;
                    // Waves going this way start from this shore.
                    int strong = 0, at = c;
                    for (int run = 0; run < Fetch && _ocean[at]; run++)
                    {
                        strong += (1000 - strong) / 6;
                        if (height[at] > -60) strong -= strong / 6;
                        grown[at * 6 + d] = strong;
                        at = _nb[at * 6 + d];
                    }
                }
            }
            _swell = new int[_n * 6];
            for (int c = 0; c < _n; c++)
            {
                _waves[c] = 0;
                if (!_ocean[c]) continue;
                for (int d = 0; d < 6; d++)
                {
                    int left = _nb[c * 6 + (d + 2) % 6], right = _nb[c * 6 + (d + 4) % 6]; // the hexes it comes from a little to each side
                    int spread = 2 * grown[c * 6 + d] + (_ocean[left] ? grown[left * 6 + d] : 0) + (_ocean[right] ? grown[right * 6 + d] : 0);
                    int swell = spread * Blown[(d - _winds[c / 7] + 6) % 6] / 400;
                    _swell[c * 6 + d] = swell;
                    _waves[c] = Math.Max(_waves[c], swell);
                }
            }
        }

        /// <summary>How hard the waves in a sea hex beat on the hex in direction d from it, from 0 to 1000.</summary>
        private int Beat(int sea, int d) =>
            (2 * _swell[sea * 6 + d] + _swell[sea * 6 + (d + 1) % 6] + _swell[sea * 6 + (d + 5) % 6]) / 4;

        /// <summary>
        /// The waves cut into the foot of the land, quickly into soft rock and slowly into hard. High ground lasts, as there's more
        /// of it to wear away, and stands as a cliff. Where a hex has been cut right away a shallow shelf is left, which
        /// takes the strength out of the waves that cross it. So soft low coasts become bays, and hard or high ones headlands.
        /// The rock that's worn away, and what the rivers bring, becomes sand, and the waves carry it along the shore.
        /// </summary>
        private void WearCoasts(int[] height)
        {
            FindOcean(height);
            MakeWaves(height);
            int[] rock = Noise(HardSalt, 0, 1500, 1500);
            var shelf = new bool[_n];
            var gone = new List<int>();
            for (int pass = 0; pass < WavePasses; pass++)
            {
                gone.Clear();
                for (int c = 0; c < _n; c++)
                {
                    if (_ocean[c] || height[c] <= 0) continue;
                    int beaten = 0, open = 0;
                    for (int d = 0; d < 6; d++)
                    {
                        int sea = _nb[c * 6 + d];
                        if (!_ocean[sea]) continue;
                        open++;
                        if (shelf[sea]) beaten += 200;
                        else beaten += Beat(sea, (d + 3) % 6);
                    }
                    // Waves bend towards shallow water, so they close in on land that sticks out from all round.
                    if (open > 3) beaten += beaten * (open - 3) / 2;
                    if (beaten <= CalmWaves) continue;
                    int hard = Math.Clamp(1000 + rock[c] * 2, 400, 2500);
                    if (_volcanic[c] || _squeeze[c] > 0) hard = Math.Max(hard, 1500);
                    int cut = Math.Min(WaveCut * (beaten - CalmWaves) / hard, height[c] - _worn[c]);
                    _worn[c] += cut;
                    for (int d = 0; d < 6; d++)
                        if (_ocean[_nb[c * 6 + d]]) _sand[_nb[c * 6 + d]] += cut * RockSand / 100 / open;
                    if (_worn[c] >= height[c]) gone.Add(c);
                }
                foreach (int c in gone)
                {
                    height[c] = ShelfDepth;
                    _ocean[c] = shelf[c] = true;
                }
            }
            FindOcean(height);
            MakeWaves(height);
            DriftSand(height);
        }

        /// <summary>
        /// Waves that come in at a slant carry sand along the shore, further the stronger they are. So it's swept off headlands and
        /// comes to rest where the water is calmer: in bays, behind headlands and beside river mouths. Where the sea floor drops
        /// away steeply some is lost down it.
        /// </summary>
        private void DriftSand(int[] height)
        {
            var shore = new bool[_n];
            var coast = new List<int>();
            for (int c = 0; c < _n; c++)
            {
                if (!_ocean[c]) continue;
                for (int d = 0; d < 6; d++) shore[c] |= !_ocean[_nb[c * 6 + d]];
                if (shore[c]) coast.Add(c);
            }
            // Where each stretch of shore's sand goes, and how much of it each round, per thousand.
            var to = new int[coast.Count];
            var share = new int[coast.Count];
            var lost = new int[coast.Count];
            for (int i = 0; i < coast.Count; i++)
            {
                int c = coast[i], x = 0, y = 0;
                for (int d = 0; d < 6; d++)
                {
                    x += _swell[c * 6 + d] * SideX[d] / 100;
                    y += _swell[c * 6 + d] * SideY[d] / 100;
                }
                to[i] = -1;
                for (int d = 0; d < 6; d++)
                {
                    int next = _nb[c * 6 + d], along = (x * SideX[d] + y * SideY[d]) / 100;
                    if (!shore[next] || along <= share[i]) continue;
                    to[i] = next;
                    share[i] = along;
                }
                share[i] = Math.Min(share[i], 800);
                lost[i] = _waves[c] * _waves[c] / 1000 * StormLoss / 1000 + (height[c] < -1000 ? 100 : 0);
            }
            for (int c = 0; c < _n; c++) if (!shore[c]) _sand[c] = 0; // out at sea, or where land has taken its place
            var moved = new int[_n];
            for (int round = 0; round < DriftRounds; round++)
            {
                for (int i = 0; i < coast.Count; i++)
                {
                    int c = coast[i];
                    // Storms drag sand off the most exposed shores, and where the floor drops away steeply it's lost down it.
                    _sand[c] -= (int)((long)_sand[c] * lost[i] / 1000);
                    if (to[i] < 0) continue;
                    int carried = (int)((long)_sand[c] * share[i] / 1000);
                    moved[c] -= carried;
                    moved[to[i]] += carried;
                }
                foreach (int c in coast)
                {
                    _sand[c] += moved[c];
                    moved[c] = 0;
                }
            }
            // Sand builds the floor up towards the surface. Where the water is calm it goes on until there's new land, as in river
            // deltas and silted up bays, and what comes after lies along the new shore.
            foreach (int c in coast)
            {
                int built = height[c] + _sand[c];
                if (built > -8 && _waves[c] < SiltWaves)
                {
                    height[c] = NewLand;
                    for (int d = 0; d < 6; d++)
                    {
                        int next = _nb[c * 6 + d];
                        if (_ocean[next] && !shore[next]) _sand[next] = Math.Max(_sand[next], _sand[c] / 2);
                    }
                }
                else height[c] = Math.Max(height[c], Math.Min(built, -8));
            }
            FindOcean(height);
            for (int c = 0; c < _n; c++) if (!_ocean[c]) _waves[c] = _sand[c] = 0;
        }

        /// <summary>
        /// The ground on level 4 on each side of the line between a level 3 land hex and the sea, where no river runs out. Strong waves
        /// have taken the low ground at the foot of the land and cut back into it, so what's left ends in a cliff. Where
        /// there's plenty of sand it lies there instead, in front of the cliff or over the low ground. Calm shores just slope down.
        /// </summary>
        private void ShapeShores(int[] height, int[] smooth)
        {
            int[] h3 = Heights[SimLevel];
            WaterKind[] w3 = Waters[SimLevel];
            for (int a = 0; a < _n; a++)
            {
                if (w3[a] != WaterKind.None) continue;
                for (int d = 0; d < 6; d++)
                {
                    int o = _nb[a * 6 + d];
                    if (w3[o] != WaterKind.Ocean || _down[a] == o) continue;
                    int inner = a * 7 + d + 1, outer = o * 7 + (d + 3) % 6 + 1;
                    bool strong = Beat(o, (d + 3) % 6) >= CliffWaves, sandy = _sand[o] >= SomeSand;
                    bool buried = _sand[o] >= PlentyOfSand && h3[o] > -120;
                    if (buried) height[outer] = smooth[outer] = 3;
                    else if (strong || sandy) height[outer] = smooth[outer] = Math.Min(smooth[outer], -8);
                    if (sandy && h3[a] < CliffMost / 2) height[inner] = smooth[inner] = buried ? 8 : 5;
                    else if (strong && _worn[a] * 2 >= h3[a]) height[inner] = smooth[inner] = -8;
                    else if (strong && smooth[inner] > 0)
                    {
                        int top = Math.Min(h3[a], CliffMost);
                        height[inner] = Math.Max(height[inner], top);
                        smooth[inner] = Math.Max(smooth[inner], top);
                    }
                }
            }
        }

        /// <summary>Notes the waves, sand and cliffs of the sea and the land beside it: see Shores. waves and sand are the sea hexes'.</summary>
        private void MarkShores(int level, int[] waves, int[] sand)
        {
            int[] nb = Neighbours[level], surface = Surfaces[level];
            WaterKind[] water = Waters[level];
            byte[] shores = Shores[level];
            for (int c = 0; c < shores.Length; c++)
            {
                if (water[c] == WaterKind.Lake) continue;
                int wave = 0, most = 0;
                bool coast = false;
                if (water[c] == WaterKind.Ocean) (wave, most) = (waves[c], sand[c]);
                else
                    for (int d = 0; d < 6; d++)
                    {
                        int next = nb[c * 6 + d];
                        if (water[next] != WaterKind.Ocean) continue;
                        coast = true;
                        wave = Math.Max(wave, waves[next]);
                        most = Math.Max(most, sand[next]);
                    }
                shores[c] = (byte)((most >= PlentyOfSand ? 2 : most >= SomeSand ? 1 : 0) | Math.Min(wave / 250, 3) << 2
                    | (coast && wave >= CliffWaves && surface[c] >= CliffLow ? 16 : 0));
            }
        }

        /// <summary>Whether sand covers the whole of a land hex: there's plenty and the ground is low.</summary>
        private bool Sandy(int level, int c) =>
            (Shores[level][c] & 3) == 2 && Waters[level][c] != WaterKind.Ocean && Surfaces[level][c] < CliffLow;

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

            // Inside a lake basin there are no rivers, only an overflowing lake's outlet, which runs on if a river fed the lake.
            var through = new byte[_n];
            for (int c = 0; c < _n; c++)
                if (_group[c] >= 0) through[c] = surface[_group[c]] < rims[_group[c]] ? DeadEnd : isOutlet[c] ? Open : Hidden;
            RunRivers(height, down, order, through);
        }

        private const byte Open = 0, Hidden = 1, DeadEnd = 2; // whether a river shows in a hex, crosses it unseen or ends there

        /// <summary>
        /// Which rivers are shown: about as many as an atlas of the Earth shows, up in the mountains as well as down on the plains.
        /// A river is any hex that gathers enough water. Fast water on a steep slope cuts itself a channel with less than slow
        /// water on the flat: real channels start where the water times the slope squared is big enough. Once there's one it runs
        /// on, whatever the ground is like, to the sea or a lake that keeps its water. Then each is followed up to its source,
        /// always up the branch with the most water, as an atlas does: the other streams are there, but too small to show.
        /// Ice is frozen, so a river whose source is under it starts where the ice ends.
        /// </summary>
        private void RunRivers(int[] height, int[] down, int[] order, byte[] through)
        {
            var fed = new bool[_n]; // a river runs in from upstream
            bool Frozen(int c) => Icy(Temperature(_warmth[c], Surfaces[SimLevel][c]), _rain[c]);
            void Run(int c)
            {
                fed[down[c]] = true;
                if (through[c] == Hidden) return;
                _down[c] = down[c];
                for (int d = 0; d < 6; d++) if (_nb[c * 6 + d] == down[c]) _downSide[c] = d;
            }
            Array.Fill(_down, -1);
            for (int i = _n - 1; i >= 0; i--)
            {
                int c = order[i], to = down[c];
                if (_ocean[c] || to < 0 || through[c] == DeadEnd || _flow[c] <= 0) continue;
                if (!fed[c])
                {
                    long slope = height[c] - Math.Max(height[to], 0);
                    long need = slope <= SteepSlope ? RiverFlow
                        : Math.Max(RiverFlow * SteepSlope * SteepSlope / (slope * slope), SteepFlow);
                    if (_flow[c] < need || Frozen(c)) continue;
                }
                Run(c);
            }
            for (int i = 0; i < _n; i++)
            {
                int at = order[i];
                if (_down[at] < 0) continue;
                while (!fed[at])
                {
                    int best = -1;
                    for (int d = 0; d < 6; d++)
                    {
                        int up = _nb[at * 6 + d];
                        if (down[up] == at && !_ocean[up] && (best < 0 || _flow[up] > _flow[best])) best = up;
                    }
                    if (best < 0 || through[best] != Open || _flow[best] < SourceFlow || Frozen(best)) break;
                    Run(best);
                    at = best;
                }
            }
        }

        /// <summary>Marks a river running out of one hex through side d into the next, keeping the bigger size and flow on each.</summary>
        private void Link(int level, int from, int d, int to, long flow)
        {
            byte[] rivers = Rivers[level], flows = Flows[level];
            int size = RiverSize(flow);
            byte code = FlowCode(flow);
            flows[from] = Math.Max(flows[from], code);
            flows[to] = Math.Max(flows[to], code);
            rivers[from] = (byte)(Math.Max(rivers[from] >> 6, size) << 6 | (rivers[from] & 63) | 1 << d);
            rivers[to] = (byte)(Math.Max(rivers[to] >> 6, size) << 6 | (rivers[to] & 63) | 1 << (d + 3) % 6);
        }

        /// <summary>
        /// A flow squeezed into a byte: 16 steps for every doubling, starting at 1 for 256 or less. So the flow is about
        /// 2 ^ (8 + code / 16).
        /// </summary>
        private static byte FlowCode(long flow)
        {
            int doublings = 0;
            while (flow >> doublings + 1 > 0) doublings++;
            int code = (doublings - 8) * 16 + (int)(((flow << 4) >> doublings) & 15);
            return (byte)Math.Min(Math.Max(code, 1), 255);
        }

        private static int RiverSize(long flow)
        {
            int size = 0;
            while (size < 3 && flow >= RiverSizes[size + 1]) size++;
            return size;
        }

        // ---- Land ----

        /// <summary>Ice builds up where more snow falls than the summer melts. Cold dry places like Siberia stay bare.</summary>
        private static bool Icy(int temperature, int rain) =>
            temperature < -150 || (temperature < -20 && rain >= 700 + 3 * (temperature + 150));

        /// <summary>The rain as a percentage of the water the warmth could dry up.</summary>
        private static int Wetness(int temperature, int rain) => rain * 100 / (350 + 4 * Math.Max(temperature, 0));

        public static bool IsDesert(int temperature, int rain) => Wetness(temperature, rain) < 25 && temperature >= 80;

        /// <summary>
        /// What a hex looks like, from what the generator worked out. rugged is the biggest drop to a neighbour; scale says how
        /// big a drop counts as rugged on this level (per thousand of level 3's). summit means no neighbour is higher, and beach that
        /// the waves have piled up enough sand to cover it.
        /// </summary>
        private static Land Classify(int height, WaterKind water, int surface, int temperature, int rain, int rugged, long flow,
            bool coast, bool beach, bool summit, int scale)
        {
            if (water == WaterKind.Ocean) return height > -150 ? Land.ShallowWater : height > -1800 ? Land.Water : Land.DeepWater;
            if (water == WaterKind.Lake) return surface - height < 60 ? Land.ShallowWater : Land.Water;
            if (water == WaterKind.DryLake && temperature >= 0) return Land.Sand; // salt flats
            int steep = rugged * 1000 / scale;
            if (Icy(temperature, rain)) return Land.IceCap;
            if (height >= 4400 || (height >= 3000 && summit)) return Land.Peak;
            if (height >= 2200 || (height >= 1300 && steep >= 900)) return Land.Mountain;
            if (temperature < -60) return Land.Tundra;
            int wet = Wetness(temperature, rain);
            bool desert = IsDesert(temperature, rain); // its hills are bare rock
            if (height >= 1000) return steep >= 500 && !desert ? Land.Hill : Land.HighLand;
            if (steep >= 400 || (height >= 700 && steep >= 200)) return desert ? Land.HighLand : Land.Hill;

            if (beach) return Land.Sand;
            if (flow >= RiverSizes[3]) return wet >= 120 && height < 100 ? Land.Swamp : Land.LowLand; // flood plains
            if (wet < 25) return !desert ? Land.Land : steep < 150 && !coast && flow < RiverFlow ? Land.Dunes : Land.Sand;
            if (wet < 50) return Land.Land;
            if (height < 120 && steep < 80 && wet >= 110) return Land.Swamp;
            if (temperature >= 200 && wet >= 120) return Land.Jungle;
            if (wet >= 90) return Land.Forest;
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

        /// <summary>
        /// The land that any map's heights and climate would give under these rules, with no rivers or lakes. It's for checking
        /// the rules against the real Earth, without its beaches. neighbours is laid out like Neighbours, with a hex's own number past a map's edge.
        /// </summary>
        public static Land[] LandsFrom(bool[] sea, int[] height, int[] temperature, int[] rain, int[] neighbours)
        {
            var lands = new Land[height.Length];
            var surface = new int[height.Length];
            var water = new WaterKind[height.Length];
            for (int c = 0; c < height.Length; c++)
            {
                surface[c] = sea[c] ? 0 : height[c];
                water[c] = sea[c] ? WaterKind.Ocean : WaterKind.None;
            }
            for (int c = 0; c < height.Length; c++)
            {
                var (rugged, summit, coast) = Around(c, surface, water, neighbours);
                lands[c] = Classify(height[c], water[c], surface[c], temperature[c], rain[c], rugged, 0, coast, false, summit, 1000);
            }
            return lands;
        }

        private void FinishLevel3(int[] height)
        {
            Array.Copy(height, Heights[SimLevel], _n);
            for (int c = 0; c < _n; c++)
            {
                Temperatures[SimLevel][c] = Temperature(_warmth[c], Surfaces[SimLevel][c]);
                Rains[SimLevel][c] = _rain[c];
                if (_down[c] >= 0) Link(SimLevel, c, _downSide[c], _down[c], _flow[c]);
            }
            MarkShores(SimLevel, _waves, _sand);
            for (int c = 0; c < _n; c++)
            {
                var (rugged, summit, coast) = Around(c, Surfaces[SimLevel], Waters[SimLevel], _nb);
                Lands[SimLevel][c] = Classify(height[c], Waters[SimLevel][c], Surfaces[SimLevel][c], Temperatures[SimLevel][c],
                    _rain[c], rugged, _down[c] >= 0 ? _flow[c] : 0, coast, Sandy(SimLevel, c), summit, 1000);
            }
        }

        // Gorges. A river can't keep a slope steeper than GorgeSlope / the square root of its water, in metres a level 3 hex, so
        // above a drop it has cut down into the high ground. It has had time to cut GorgeCut / 100 times that root, or GorgeMost.
        private const int GorgeSlope = 22000, GorgeCut = 240, GorgeMost = 1200;

        /// <summary>
        /// How high each river's bed is in the middle of each level 3 hex. Rivers wear their beds to an even slope, gentler the more
        /// water they have, working back upstream from every drop. So where one leaves a plateau or crosses a range it runs in a
        /// gorge, deepest at the edge and shallower upstream, and on a plain it hardly cuts at all. A bed never rises downstream.
        /// Streams are too small to cut one, so they fall into it from its rim.
        /// </summary>
        private int[] RiverBeds()
        {
            int[] h3 = Heights[SimLevel], s3 = Surfaces[SimLevel];
            WaterKind[] w3 = Waters[SimLevel];
            var bed = new int[_n];
            var done = new bool[_n];
            var waiting = new Stack<int>();
            for (int start = 0; start < _n; start++)
            {
                // Down to the first hex whose bed is known, then back up.
                for (int c = start; c >= 0 && !done[c]; c = _down[c])
                {
                    done[c] = true;
                    waiting.Push(c);
                }
                while (waiting.Count > 0)
                {
                    int c = waiting.Pop(), to = _down[c];
                    bed[c] = w3[c] == WaterKind.None ? h3[c] : s3[c]; // water's bed is its surface here: what rivers meet
                    if (w3[c] != WaterKind.None || to < 0 || RiverSize(_flow[c]) == 0) continue;
                    int root = (int)Isqrt(_flow[c]);
                    int lowest = h3[c] - Math.Min(root * GorgeCut / 100, GorgeMost);
                    bed[c] = Math.Min(h3[c], Math.Max(Math.Max(bed[to] + GorgeSlope / root, lowest), bed[to]));
                }
            }
            return bed;
        }

        /// <summary>
        /// Level 4: each hex leans towards the level 3 neighbour it faces, with bumps as big as the ground round it is rough.
        /// Rivers run from the middle of one level 3 hex, through the small hex on its downstream side and the one facing it
        /// across the border, to the middle of the next. Those hexes are the valley floor, cut down to the river's bed. A stream is
        /// too small to have made a valley, so it just runs down the slope, over ground without bumps. A deposit lies under one
        /// small hex.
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
                if (RiverSize(_flow[a]) == 0)
                {
                    foreach (int c in new[] { a * 7, a * 7 + side + 1, b * 7 + back + 1, b * 7 }) height[c] = smooth[c];
                    continue;
                }
                int mid = (h3[a] + h3[b]) / 2;
                height[a * 7] = smooth[a * 7] = h3[a];
                height[a * 7 + side + 1] = smooth[a * 7 + side + 1] = mid;
                height[b * 7 + back + 1] = smooth[b * 7 + back + 1] = mid;
                height[b * 7] = smooth[b * 7] = h3[b];
            }
            ShapeShores(height, smooth);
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

            // The gorges. What grows beside one is what would without it, so land types still go by the ground as it was (uncut).
            // A shore leans towards its lake's bottom, so where a river crosses one it's raised to the river.
            var uncut = (int[])surface.Clone();
            int[] bed = RiverBeds();
            void Carve(int c, int to, int least)
            {
                if (water[c] != WaterKind.None) return;
                if (height[c] < least) uncut[c] = Math.Max(least, 1);
                height[c] = surface[c] = Math.Max(Math.Max(Math.Min(height[c], to), least), 1);
                Temperatures[L][c] = Temperature(_warmth[c / 7], surface[c]);
            }
            for (int a = 0; a < _n; a++)
            {
                int b = _down[a];
                if (b < 0) continue;
                int outer = a * 7 + _downSide[a] + 1, inner = b * 7 + (_downSide[a] + 3) % 6 + 1, drop = bed[a] - bed[b];
                Carve(a * 7, bed[a], bed[b]);
                bool stream = RiverSize(_flow[a]) == 0;
                Carve(outer, stream ? bed[a] : bed[a] - drop / 3, bed[b]);
                Carve(inner, stream ? bed[a] : bed[a] - drop * 2 / 3, bed[b]);
            }

            // River sides on level 4.
            void Join(int from, int to, long through)
            {
                for (int d = 0; d < 6; d++)
                {
                    if (nb4[from * 6 + d] != to) continue;
                    Link(L, from, d, to, through);
                    flow[from] = Math.Max(flow[from], through);
                    flow[to] = Math.Max(flow[to], through);
                    return;
                }
            }
            for (int a = 0; a < _n; a++)
            {
                int b = _down[a];
                if (b < 0) continue;
                int side = _downSide[a];
                int outer = a * 7 + side + 1, inner = b * 7 + (side + 3) % 6 + 1;
                Join(a * 7, outer, _flow[a]);
                Join(outer, inner, _flow[a]);
                Join(inner, b * 7, _flow[a]);
            }

            ulong deposit = Salt(DepositSalt);
            for (int a = 0; a < _n; a++)
                if (Resources[SimLevel][a] != Resource.None) Resources[L][a * 7 + Roll(Hash(deposit, a), 7)] = Resources[SimLevel][a];

            var waves = new int[_n * 7];
            var sand = new int[_n * 7];
            for (int c = 0; c < _n * 7; c++)
            {
                if (water[c] != WaterKind.Ocean) continue;
                // Where the waves have cut into a land hex, the sea there is like the sea in front of it.
                int o = w3[c / 7] == WaterKind.Ocean ? c / 7 : _nb[c / 7 * 6 + c % 7 - 1];
                waves[c] = _waves[o];
                sand[c] = _sand[o];
            }
            MarkShores(L, waves, sand);
            for (int c = 0; c < _n * 7; c++)
            {
                var (rugged, summit, coast) = Around(c, uncut, water, nb4);
                Lands[L][c] = Classify(height[c], water[c], surface[c], Temperatures[L][c], Rains[L][c], rugged, flow[c], coast,
                    Sandy(L, c), summit, 450);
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
            int least = SimLevel - level + 1; // the smallest river shown: great rivers on level 1, big rivers on level 2
            var counts = new int[Enum.GetValues(typeof(Land)).Length];
            for (int x = 0; x < size; x++)
            {
                Array.Clear(counts, 0, counts.Length);
                long height = 0, wetHeight = 0, surface = 0, warmth = 0, rain = 0;
                int lake = 0, ocean = 0, sandy = 0, buried = 0, waves = 0;
                Resource best = Resource.None;
                for (int c = x * span; c < (x + 1) * span; c++)
                {
                    counts[(int)Lands[SimLevel][c]]++;
                    height += Heights[SimLevel][c];
                    surface += Surfaces[SimLevel][c];
                    warmth += Temperatures[SimLevel][c];
                    rain += Rains[SimLevel][c];
                    if (Waters[SimLevel][c] == WaterKind.Lake) lake++;
                    if (Waters[SimLevel][c] == WaterKind.Ocean)
                    {
                        ocean++;
                        waves += _waves[c];
                        if (_sand[c] >= SomeSand) sandy++;
                        if (_sand[c] >= PlentyOfSand) buried++;
                    }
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
                // A beach if a good part of the shore in it has one: about 2 of 7 hexes or 7 of 49 are by the land.
                int few = level == 1 ? 4 : 2;
                if (Waters[level][x] == WaterKind.Ocean)
                    Shores[level][x] = (byte)((buried >= few ? 2 : sandy >= few ? 1 : 0) | Math.Min(waves / ocean / 250, 3) << 2);
            }
            int[] nb = Neighbours[level];
            for (int a = 0; a < _n; a++)
            {
                int b = _down[a];
                if (b < 0 || RiverSize(_flow[a]) < least) continue;
                int from = a / span, to = b / span;
                if (from == to) continue;
                for (int d = 0; d < 6; d++)
                    if (nb[from * 6 + d] == to)
                    {
                        Link(level, from, d, to, _flow[a]);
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
