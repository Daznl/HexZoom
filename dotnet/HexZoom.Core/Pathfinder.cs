using System;
using System.Collections.Generic;

namespace HexZoom
{
    public enum Travel { Walk, Sail, Fly }

    public sealed class HexPath
    {
        public IReadOnlyList<HexAddress> Steps { get; }
        public int Cost { get; }
        public HexPath(IReadOnlyList<HexAddress> steps, int cost) { Steps = steps; Cost = cost; }
    }

    /// <summary>A* across one level. Never generates more of the world than it has to look at.</summary>
    public static class Pathfinder
    {
        /// <summary>Cost of entering a hex, or null if it can't be entered.</summary>
        public static int? CostToEnter(Land land, Travel travel)
        {
            bool deep = land == Land.DeepWater || land == Land.Water;
            if (travel == Travel.Fly) return 1;
            if (travel == Travel.Sail) return deep || land == Land.ShallowWater ? 1 : (int?)null;
            if (deep) return null;
            return land switch
            {
                Land.ShallowWater => 3,
                Land.Hill => 2,
                Land.Dunes => 2,
                Land.HighLand => 2,
                Land.Mountain => 4,
                Land.Peak => 6,
                Land.IceCap => 6,
                _ => 1
            };
        }

        public static HexPath? Find(HexWorld world, HexAddress from, HexAddress to, Travel travel)
        {
            if (from.Level != to.Level) throw new ArgumentException("Both ends of a path must be on the same level.");
            int level = from.Level;
            Hex goal = to.Hex;
            var best = new Dictionary<Hex, int> { [from.Hex] = 0 };
            var cameFrom = new Dictionary<Hex, Hex>();
            var open = new SortedSet<(int Estimate, int Q, int R)> { (from.Hex.DistanceTo(goal), from.Hex.Q, from.Hex.R) };

            while (open.Count > 0)
            {
                var next = open.Min;
                open.Remove(next);
                var here = new Hex(next.Q, next.R);
                if (here == goal) return Build(here, cameFrom, level, best[here]);

                for (int d = 0; d < 6; d++)
                {
                    Hex there = here.Neighbor((HexDirection)d);
                    HexAddress address = HexAddress.Of(there, level);
                    if (!world.Contains(address)) continue;
                    int? step = CostToEnter(world.TerrainAt(address).Land, travel);
                    if (step == null) continue;

                    int cost = best[here] + step.Value;
                    bool seen = best.TryGetValue(there, out int old);
                    if (seen && old <= cost) continue;
                    int remaining = there.DistanceTo(goal);
                    if (seen) open.Remove((old + remaining, there.Q, there.R));
                    best[there] = cost;
                    cameFrom[there] = here;
                    open.Add((cost + remaining, there.Q, there.R));
                }
            }
            return null;
        }

        private static HexPath Build(Hex end, Dictionary<Hex, Hex> cameFrom, int level, int cost)
        {
            var steps = new List<HexAddress> { HexAddress.Of(end, level) };
            while (cameFrom.TryGetValue(end, out Hex previous))
            {
                end = previous;
                steps.Add(HexAddress.Of(end, level));
            }
            steps.Reverse();
            return new HexPath(steps, cost);
        }
    }
}
