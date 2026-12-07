using System;
using System.Collections.Generic;
using System.Linq;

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
            Planet planet = world.Planet;
            PlanetCell start = planet.Find(from)!.Value, goal = planet.Find(to)!.Value;
            int Remaining(PlanetCell cell) => planet.Distance(cell, goal);

            var best = new Dictionary<PlanetCell, int> { [start] = 0 };
            var cameFrom = new Dictionary<PlanetCell, PlanetCell>();
            var open = new SortedDictionary<int, Stack<PlanetCell>>();
            var done = new HashSet<PlanetCell>();
            void Add(PlanetCell cell, int estimate)
            {
                if (!open.TryGetValue(estimate, out var stack)) open[estimate] = stack = new Stack<PlanetCell>();
                stack.Push(cell);
            }

            Add(start, Remaining(start));
            while (open.Count > 0)
            {
                var nearest = open.First();
                PlanetCell here = nearest.Value.Pop();
                if (nearest.Value.Count == 0) open.Remove(nearest.Key);
                if (here == goal) return Build(planet, here, cameFrom, best[here]);
                if (!done.Add(here)) continue;

                foreach (PlanetCell there in planet.Neighbors(here))
                {
                    int? step = CostToEnter(world.TerrainAt(there).Land, travel);
                    if (step == null) continue;
                    int cost = best[here] + step.Value;
                    if (best.TryGetValue(there, out int old) && old <= cost) continue;
                    best[there] = cost;
                    cameFrom[there] = here;
                    Add(there, cost + Remaining(there));
                }
            }
            return null;
        }

        private static HexPath Build(Planet planet, PlanetCell end, Dictionary<PlanetCell, PlanetCell> cameFrom, int cost)
        {
            var steps = new List<HexAddress> { planet.AddressOf(end) };
            while (cameFrom.TryGetValue(end, out PlanetCell previous))
            {
                end = previous;
                steps.Add(planet.AddressOf(end));
            }
            steps.Reverse();
            return new HexPath(steps, cost);
        }
    }
}
