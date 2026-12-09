using System;
using System.Collections.Generic;
using System.Numerics;

namespace HexZoom
{
    /// <summary>One region the generator grew from a single seed.</summary>
    public sealed class Territory
    {
        public int Id { get; }
        public Biome Biome { get; internal set; }
        public bool IsIsland { get; }
        public int Size { get; internal set; }
        public int Peaks { get; internal set; }

        internal Territory(int id, bool isIsland) { Id = id; IsIsland = isIsland; }
    }

    /// <summary>
    /// Lays out continents, seas, islands, lakes and mountain ranges on the level 2 hexes, after the 2D map generator:
    /// each territory starts from one land seed and they all grow outward together, breadth first, through one shared
    /// queue. Then come smoothing, lakes, water depth rings, a biome for each territory, and mountain ranges with
    /// foothills round them. Deeper levels only add detail (see HexWorld).
    ///
    /// The Godot game has a line-for-line copy in world_map.gd. Both must use the dice in exactly the same order.
    /// </summary>
    public sealed class WorldMap
    {
        public const int Level = 2;
        public const int Sea = -1;

        private const byte LandKind = 0, SeaKind = 1, LakeKind = 2;

        public int Seed { get; }
        public int Radius { get; }
        public int Count { get; }

        /// <summary>For level 2 hex n, its neighbour in direction d is Neighbours[6n + d].</summary>
        public int[] Neighbours { get; }

        /// <summary>Which territory each level 2 hex belongs to, or Sea. Lakes belong to the territory round them.</summary>
        public int[] Owner { get; }
        public Biome[] Biomes { get; }
        public Altitude[] Altitudes { get; }
        public bool[] Lakes { get; }
        public List<Territory> Territories { get; } = new List<Territory>();

        /// <summary>The most common biome and altitude inside each level 1 hex.</summary>
        public Biome[] SummaryBiomes { get; }
        public Altitude[] SummaryAltitudes { get; }

        private readonly byte[] _kind;
        private readonly int[] _fertile;
        private readonly Dice _dice;

        public WorldMap(int seed, Planet planet)
        {
            Seed = seed;
            Radius = planet.Radius;
            Count = (int)planet.CountAt(Level);
            Neighbours = new int[Count * 6];
            for (int n = 0; n < Count; n++)
            {
                Hex hex = Hex.FromSpiralIndex(n / 7).Child(n % 7);
                for (int d = 0; d < 6; d++) Neighbours[n * 6 + d] = (int)planet.NumberOf(planet.Wrap(Level, hex.Neighbor((HexDirection)d)));
            }
            Owner = new int[Count];
            Biomes = new Biome[Count];
            Altitudes = new Altitude[Count];
            Lakes = new bool[Count];
            _kind = new byte[Count];
            _fertile = new int[Count];
            _dice = new Dice(HexWorld.Mix(HexWorld.Mix((ulong)(uint)seed) ^ 0xC0FFEE));

            GrowContinents();
            GrowIslands();
            for (int pass = 0; pass < 2; pass++) Smooth();
            FindSeasAndLakes();
            AddInlandLakes();
            ChooseBiomes();
            int[] height = RaiseMountains();
            Paint(height);

            SummaryBiomes = new Biome[Count / 7];
            SummaryAltitudes = new Altitude[Count / 7];
            Summarise();
        }

        // ---- Land ----

        /// <summary>
        /// How likely land is to spread into each hex, as a percentage. It's smooth noise, so land reaches out
        /// along the likely streaks and leaves bays where it's unlikely.
        /// </summary>
        private void MakeFertility()
        {
            for (int c = 0; c < Count; c++) _fertile[c] = _dice.Below(100);
            for (int pass = 0; pass < 3; pass++)
            {
                var before = (int[])_fertile.Clone();
                for (int c = 0; c < Count; c++)
                {
                    int total = before[c] * 2;
                    for (int d = 0; d < 6; d++) total += before[Neighbours[c * 6 + d]];
                    _fertile[c] = total / 8;
                }
            }
            for (int c = 0; c < Count; c++) _fertile[c] = Math.Clamp(5 + (_fertile[c] - 38) * 4, 3, 95);
        }

        private void GrowContinents()
        {
            MakeFertility();
            Array.Fill(Owner, Sea);
            int territories = Math.Clamp((Count + 400) / 800, 3, 40);
            int continents = Math.Max(2, (territories + 2) / 4);
            int landTarget = Count * 38 / 100;

            // Continent middles, spread out: each is somewhere far from the ones before.
            var middles = new List<int> { _dice.Below(Count) };
            var continentWeights = new List<int> { 1 + _dice.Below(4) };
            while (middles.Count < continents)
            {
                int[] apart = Distances(c => middles.Contains(c), c => true);
                int furthest = Max(apart);
                middles.Add(Pick(c => apart[c] * 4 >= furthest * 3));
                continentWeights.Add(1 + _dice.Below(4));
            }

            var weights = new int[territories];
            int total = 0;
            for (int t = 0; t < territories; t++)
            {
                weights[t] = continentWeights[t % continents] * (2 + _dice.Below(4));
                total += weights[t];
            }

            int continentTotal = Sum(continentWeights);
            var queue = new Queue<int>();
            var budgets = new List<int>();
            for (int t = 0; t < territories; t++)
            {
                int continent = t % continents;
                int[] fromMiddle = Distances(c => c == middles[continent], c => true);
                int share = landTarget * continentWeights[continent] / continentTotal;
                int spread = Math.Max(1, Isqrt(share) / 3);
                int seed = Pick(c => Owner[c] == Sea && fromMiddle[c] <= spread);
                if (seed < 0) seed = Pick(c => Owner[c] == Sea);
                budgets.Add(Math.Max(1, landTarget * weights[t] / total));
                Claim(seed, new Territory(t, false), queue);
            }
            Grow(queue, budgets, c => true);
        }

        private void GrowIslands()
        {
            int islands = Math.Max(1, Territories.Count / 3);
            int[] fromMainland = Distances(c => Owner[c] != Sea, c => true);
            var queue = new Queue<int>();
            var budgets = new List<int>();
            foreach (Territory territory in Territories) budgets.Add(int.MaxValue); // already grown
            for (int i = 0; i < islands; i++)
            {
                int[] fromLand = Distances(c => Owner[c] != Sea, c => true);
                int far = Max(fromLand);
                if (far < 4) break;
                int seed = Pick(c => fromLand[c] * 3 >= far * 2 && fromMainland[c] >= 4);
                if (seed < 0) break;
                budgets.Add(Math.Max(3, Count * (3 + _dice.Below(6)) / 1000));
                Claim(seed, new Territory(Territories.Count, true), queue);
            }
            Grow(queue, budgets, c => fromMainland[c] >= 3);
        }

        private void Claim(int cell, Territory territory, Queue<int> queue)
        {
            Territories.Add(territory);
            Owner[cell] = territory.Id;
            territory.Size = 1;
            queue.Enqueue(cell);
        }

        /// <summary>Breadth first through one queue, so no territory gets ahead of the others.</summary>
        private void Grow(Queue<int> queue, List<int> budgets, Func<int, bool> allowed)
        {
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                Territory territory = Territories[Owner[cell]];
                if (territory.Size >= budgets[territory.Id]) continue;
                bool open = false;
                for (int d = 0; d < 6; d++)
                {
                    int next = Neighbours[cell * 6 + d];
                    if (Owner[next] != Sea || !allowed(next)) continue;
                    if (territory.Size < budgets[territory.Id] && _dice.Below(100) < _fertile[next])
                    {
                        Owner[next] = territory.Id;
                        territory.Size++;
                        queue.Enqueue(next);
                    }
                    else open = true;
                }
                if (open && territory.Size < budgets[territory.Id]) queue.Enqueue(cell);
            }
        }

        /// <summary>Fills bays that are mostly land and drops specks of land that are mostly sea.</summary>
        private void Smooth()
        {
            var before = (int[])Owner.Clone();
            for (int c = 0; c < Count; c++)
            {
                int land = 0, first = Sea;
                for (int d = 0; d < 6; d++)
                {
                    int owner = before[Neighbours[c * 6 + d]];
                    if (owner == Sea) continue;
                    land++;
                    if (first == Sea) first = owner;
                }
                if (before[c] == Sea && land >= 4) Owner[c] = first;
                else if (before[c] != Sea && land <= 1) Owner[c] = Sea;
            }
            foreach (Territory territory in Territories) territory.Size = 0;
            foreach (int owner in Owner) if (owner != Sea) Territories[owner].Size++;
        }

        // ---- Water ----

        /// <summary>Small bodies of water cut off from the rest are lakes.</summary>
        private void FindSeasAndLakes()
        {
            for (int c = 0; c < Count; c++) _kind[c] = Owner[c] == Sea ? SeaKind : LandKind;
            var group = new int[Count];
            Array.Fill(group, -1);
            var sizes = new List<int>();
            for (int start = 0; start < Count; start++)
            {
                if (_kind[start] != SeaKind || group[start] >= 0) continue;
                int id = sizes.Count, size = 0;
                var queue = new Queue<int>();
                group[start] = id;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int cell = queue.Dequeue();
                    size++;
                    for (int d = 0; d < 6; d++)
                    {
                        int next = Neighbours[cell * 6 + d];
                        if (_kind[next] == SeaKind && group[next] < 0)
                        {
                            group[next] = id;
                            queue.Enqueue(next);
                        }
                    }
                }
                sizes.Add(size);
            }
            for (int c = 0; c < Count; c++)
                if (group[c] >= 0 && sizes[group[c]] * 50 <= Count)
                {
                    _kind[c] = LakeKind;
                    Lakes[c] = true;
                }
            // A lake belongs to the territory it's in: the first one found on its shore, if it touches one.
            for (int c = 0; c < Count; c++)
            {
                if (_kind[c] != LakeKind) continue;
                for (int d = 0; d < 6; d++)
                {
                    int next = Neighbours[c * 6 + d];
                    if (_kind[next] != LandKind) continue;
                    Owner[c] = Owner[next];
                    break;
                }
            }
        }

        /// <summary>A few lakes inside the larger territories, as in the 2D generator's plains.</summary>
        private void AddInlandLakes()
        {
            int[] inland = Distances(c => _kind[c] != LandKind, c => true);
            foreach (Territory territory in Territories)
            {
                if (territory.IsIsland || territory.Size < 40) continue;
                int lakes = _dice.Below(3);
                for (int i = 0; i < lakes; i++)
                {
                    int start = Pick(c => _kind[c] == LandKind && Owner[c] == territory.Id && inland[c] >= 3);
                    if (start < 0) break;
                    int size = 2 + _dice.Below(5);
                    var queue = new Queue<int>();
                    queue.Enqueue(start);
                    while (queue.Count > 0 && size > 0)
                    {
                        int cell = queue.Dequeue();
                        if (_kind[cell] != LandKind) continue;
                        _kind[cell] = LakeKind;
                        Lakes[cell] = true;
                        size--;
                        for (int d = 0; d < 6; d++)
                        {
                            int next = Neighbours[cell * 6 + d];
                            if (_kind[next] == LandKind && Owner[next] == territory.Id && inland[next] >= 2 && _dice.Below(100) < 60)
                                queue.Enqueue(next);
                        }
                    }
                }
            }
        }

        // ---- Biomes and mountains ----

        private void ChooseBiomes()
        {
            Biome[] mainland = { Biome.Plains, Biome.Forest, Biome.Desert, Biome.Mountain, Biome.Swamp };
            int[] mainlandWeights = { 30, 25, 15, 12, 10 };
            Biome[] island = { Biome.Plains, Biome.Forest, Biome.Desert };
            int[] islandWeights = { 40, 40, 20 };
            int mountains = 0, continental = 0;
            foreach (Territory territory in Territories)
            {
                territory.Biome = territory.IsIsland ? Weighted(island, islandWeights) : Weighted(mainland, mainlandWeights);
                if (!territory.IsIsland) continental++;
                if (!territory.IsIsland && territory.Biome == Biome.Mountain) mountains++;
            }
            if (mountains == 0 && continental >= 3) Territories[_dice.Below(continental)].Biome = Biome.Mountain;
        }

        /// <summary>Peaks with ridges running off them, then foothills round the ridges. Returns each hex's height, 0 to 4.</summary>
        private int[] RaiseMountains()
        {
            int[] inland = Distances(c => _kind[c] != LandKind, c => true);
            var height = new int[Count];
            foreach (Territory territory in Territories)
            {
                int peaks = territory.Biome switch
                {
                    Biome.Mountain => 3 + _dice.Below(3),
                    Biome.Swamp => 0,
                    _ when territory.IsIsland => _dice.Below(3) == 0 ? 1 : 0,
                    Biome.Desert => _dice.Below(2),
                    _ => _dice.Below(3) == 0 ? 1 : 0,
                };
                for (int i = 0; i < peaks; i++)
                {
                    int peak = Pick(c => _kind[c] == LandKind && Owner[c] == territory.Id && inland[c] >= 3);
                    if (peak < 0) peak = Pick(c => _kind[c] == LandKind && Owner[c] == territory.Id && inland[c] >= 2);
                    if (peak < 0) break;
                    territory.Peaks++;
                    height[peak] = 4;
                    int direction = _dice.Below(6), length = 3 + _dice.Below(6), at = peak;
                    for (int step = 0; step < length; step++)
                    {
                        int turn = _dice.Below(10);
                        if (turn < 2) direction = (direction + 5) % 6;
                        else if (turn < 4) direction = (direction + 1) % 6;
                        int next = Neighbours[at * 6 + direction];
                        if (_kind[next] != LandKind || inland[next] < 2) break;
                        if (height[next] < 3) height[next] = 3;
                        at = next;
                    }
                }
            }
            int[] fromRidge = Distances(c => height[c] >= 3, c => _kind[c] == LandKind);
            for (int c = 0; c < Count; c++)
            {
                if (fromRidge[c] == 1) height[c] = _dice.Below(100) < 75 ? 2 : 1;
                else if (fromRidge[c] == 2) height[c] = _dice.Below(100) < 60 ? 1 : 0;
            }
            return height;
        }

        private void Paint(int[] height)
        {
            int[] inland = Distances(c => _kind[c] != LandKind, c => true);
            int[] offshore = Distances(c => _kind[c] == LandKind, c => true);
            for (int c = 0; c < Count; c++)
            {
                if (_kind[c] == LakeKind) (Biomes[c], Altitudes[c]) = (Biome.Water, Altitude.High);
                else if (_kind[c] == SeaKind)
                {
                    Biomes[c] = Biome.Water;
                    Altitudes[c] = offshore[c] == 1 ? Altitude.High
                        : offshore[c] == 2 ? Altitude.Middle
                        : offshore[c] == 3 ? (_dice.Below(100) < 40 ? Altitude.Low : Altitude.Middle)
                        : Altitude.Low;
                }
                else
                {
                    Biome biome = Territories[Owner[c]].Biome;
                    if (height[c] == 4) (Biomes[c], Altitudes[c]) = (Biome.Mountain, Altitude.High);
                    else if (height[c] == 3) (Biomes[c], Altitudes[c]) = (Biome.Mountain, Altitude.Middle);
                    else if (height[c] == 2 || biome == Biome.Mountain) (Biomes[c], Altitudes[c]) = (Biome.Mountain, Altitude.Low);
                    else if (height[c] == 1) (Biomes[c], Altitudes[c]) = (biome, Altitude.High);
                    else
                    {
                        Biomes[c] = biome;
                        Altitude altitude = inland[c] == 1 ? Altitude.Low : Altitude.Middle;
                        if (_dice.Below(100) < 15) altitude = altitude == Altitude.Low ? Altitude.Middle : _dice.Below(2) == 0 ? Altitude.Low : Altitude.High;
                        Altitudes[c] = altitude;
                    }
                }
            }
        }

        private void Summarise()
        {
            for (int root = 0; root < Count / 7; root++)
            {
                var counts = new int[18];
                int best = -1, bestCount = 0;
                for (int petal = 0; petal < 7; petal++)
                {
                    int c = root * 7 + petal;
                    int key = (int)Biomes[c] * 3 + (int)Altitudes[c];
                    if (++counts[key] > bestCount) (best, bestCount) = (key, counts[key]);
                }
                SummaryBiomes[root] = (Biome)(best / 3);
                SummaryAltitudes[root] = (Altitude)(best % 3);
            }
        }

        // ---- Helpers ----

        /// <summary>Steps from the nearest source, going only through hexes that can be entered. -1 if out of reach.</summary>
        private int[] Distances(Func<int, bool> isSource, Func<int, bool> canEnter)
        {
            var distance = new int[Count];
            Array.Fill(distance, -1);
            var queue = new Queue<int>();
            for (int c = 0; c < Count; c++)
                if (isSource(c))
                {
                    distance[c] = 0;
                    queue.Enqueue(c);
                }
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                for (int d = 0; d < 6; d++)
                {
                    int next = Neighbours[cell * 6 + d];
                    if (distance[next] >= 0 || !canEnter(next)) continue;
                    distance[next] = distance[cell] + 1;
                    queue.Enqueue(next);
                }
            }
            return distance;
        }

        /// <summary>A random hex out of those that pass, or -1 if none do.</summary>
        private int Pick(Func<int, bool> passes)
        {
            var candidates = new List<int>();
            for (int c = 0; c < Count; c++) if (passes(c)) candidates.Add(c);
            return candidates.Count == 0 ? -1 : candidates[_dice.Below(candidates.Count)];
        }

        private T Weighted<T>(T[] options, int[] weights)
        {
            int roll = _dice.Below(Sum(weights));
            for (int i = 0; i < options.Length; i++)
            {
                roll -= weights[i];
                if (roll < 0) return options[i];
            }
            return options[0];
        }

        private static int Max(int[] values)
        {
            int best = 0;
            foreach (int v in values) best = Math.Max(best, v);
            return best;
        }

        private static int Sum(IEnumerable<int> values)
        {
            int total = 0;
            foreach (int v in values) total += v;
            return total;
        }

        private static int Isqrt(int x)
        {
            int r = 0;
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

        // ---- Where a deeper hex sits inside its level 2 hex ----

        /// <summary>
        /// For a level 3 hex, by its petal: which side of its level 2 hex it's nearest, or -1 for the middle one.
        /// For a level 4 hex, by 7 * level 3 petal + level 4 petal: the same, but -1 unless it's near the edge.
        /// </summary>
        public static readonly int[] FacingAt3 = new int[7], FacingAt4 = new int[49];

        static WorldMap()
        {
            Complex zoom = new Hex(2, 1).Position;
            static int Facing(Complex offset, double near)
            {
                if (offset.Magnitude < near) return -1;
                int best = 0;
                double most = double.MinValue;
                for (int d = 0; d < 6; d++)
                {
                    Complex side = new Hex(0, 0).Neighbor((HexDirection)d).Position;
                    double toward = offset.Real * side.Real + offset.Imaginary * side.Imaginary;
                    if (toward > most) (best, most) = (d, toward);
                }
                return best;
            }
            for (int p = 0; p < 7; p++)
            {
                Complex outer = new Hex(0, 0).Child(p).Position / zoom;
                FacingAt3[p] = Facing(outer, 0.2);
                for (int q = 0; q < 7; q++) FacingAt4[p * 7 + q] = Facing(outer + new Hex(0, 0).Child(q).Position / (zoom * zoom), 0.4);
            }
        }
    }
}
