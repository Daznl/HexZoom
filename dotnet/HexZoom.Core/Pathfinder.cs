using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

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
            Globe globe = world.Globe;
            GlobeCell start = globe.Find(from)!.Value, goal = globe.Find(to)!.Value;
            Vector3 target = globe.Position(goal);
            double widest = globe.WidestStep(from.Level);
            // Never more steps than it really takes, which is what makes the route the best one.
            int Remaining(GlobeCell cell) => (int)(Angle(globe.Position(cell), target) / widest);

            var best = new Dictionary<GlobeCell, int> { [start] = 0 };
            var cameFrom = new Dictionary<GlobeCell, GlobeCell>();
            var open = new SortedDictionary<int, Stack<GlobeCell>>();
            var done = new HashSet<GlobeCell>();
            void Add(GlobeCell cell, int estimate)
            {
                if (!open.TryGetValue(estimate, out var stack)) open[estimate] = stack = new Stack<GlobeCell>();
                stack.Push(cell);
            }

            Add(start, Remaining(start));
            while (open.Count > 0)
            {
                var nearest = open.First();
                GlobeCell here = nearest.Value.Pop();
                if (nearest.Value.Count == 0) open.Remove(nearest.Key);
                if (here == goal) return Build(globe, here, cameFrom, best[here]);
                // Rounding can make a better way to a finished hex turn up late, so only skip exact repeats.
                if (done.Contains(here)) continue;
                done.Add(here);

                foreach (GlobeCell there in globe.Neighbors(here))
                {
                    int? step = CostToEnter(world.TerrainAt(there).Land, travel);
                    if (step == null) continue;
                    int cost = best[here] + step.Value;
                    if (best.TryGetValue(there, out int old) && old <= cost) continue;
                    best[there] = cost;
                    cameFrom[there] = here;
                    done.Remove(there);
                    Add(there, cost + Remaining(there));
                }
            }
            return null;
        }

        public static double Angle(Vector3 a, Vector3 b) => Math.Atan2(Vector3.Cross(a, b).Length(), Vector3.Dot(a, b));

        private static HexPath Build(Globe globe, GlobeCell end, Dictionary<GlobeCell, GlobeCell> cameFrom, int cost)
        {
            var steps = new List<HexAddress> { globe.AddressOf(end) };
            while (cameFrom.TryGetValue(end, out GlobeCell previous))
            {
                end = previous;
                steps.Add(globe.AddressOf(end));
            }
            steps.Reverse();
            return new HexPath(steps, cost);
        }
    }
}
