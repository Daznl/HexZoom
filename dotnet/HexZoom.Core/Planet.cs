using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace HexZoom
{
    /// <summary>One hex on the planet.</summary>
    public readonly struct PlanetCell : IEquatable<PlanetCell>
    {
        public int Level { get; }
        public Hex Hex { get; }

        public PlanetCell(int level, Hex hex) { Level = level; Hex = hex; }

        public bool Equals(PlanetCell other) => Level == other.Level && Hex == other.Hex;
        public override bool Equals(object? obj) => obj is PlanetCell other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Level, Hex);
        public static bool operator ==(PlanetCell a, PlanetCell b) => a.Equals(b);
        public static bool operator !=(PlanetCell a, PlanetCell b) => !a.Equals(b);
    }

    /// <summary>
    /// A planet made only of identical hexagons. No ball can be: Euler's formula demands 12 pentagons. So this is a
    /// hexagon-shaped flat map whose opposite edges are joined, which is only ever shown on a ball. Go far enough in any
    /// direction and you come back to where you started, and there are no edges, poles or odd ones out.
    /// Copies of the map tile the plane, so "wrapping" a hex means finding which copy it's in and sliding it back.
    /// </summary>
    public sealed class Planet
    {
        private static readonly Complex Zoom = new Hex(2, 1).Position;
        private readonly Hex[] _periods = new Hex[HexWorld.MaxLevels + 1]; // how far apart copies of the map are on each level

        public int Radius { get; }

        public Planet(int radius)
        {
            Radius = radius;
            _periods[1] = new Hex(radius + 1, radius);
            for (int level = 2; level <= HexWorld.MaxLevels; level++) _periods[level] = _periods[level - 1].Child(0);
        }

        public long CountAt(int level) => (3L * Radius * (Radius + 1) + 1) * (long)Math.Pow(7, level - 1);

        /// <summary>How big a ball to show it on so that, like a real planet, you see half of it at a time.</summary>
        public double BallRadius => 0.2364 * _periods[1].Position.Magnitude;

        // ---- Getting around ----

        /// <summary>The one true cell for a hex, however far off the map it is.</summary>
        public PlanetCell Wrap(int level, Hex hex)
        {
            Hex root = hex;
            for (int i = 1; i < level; i++) root = root.Parent;
            if (root.Length <= Radius) return new PlanetCell(level, hex);

            Hex guess = Hex.At(root.Position / _periods[1].Position);
            Hex copy = guess.Within(1).First(c => (root - c.Times(_periods[1])).Length <= Radius);
            return new PlanetCell(level, hex - copy.Times(_periods[level]));
        }

        public IEnumerable<PlanetCell> Neighbors(PlanetCell cell) =>
            Enumerable.Range(0, 6).Select(d => Wrap(cell.Level, cell.Hex.Neighbor((HexDirection)d)));

        /// <summary>
        /// Every hex's 6 neighbours on levels 1 to deepest, by number: on level L, hex n's neighbour in direction d is
        /// tables[L][6n + d] (tables[0] is empty). A hex's neighbour is either one of its siblings or a child of its parent's
        /// neighbour, so only level 1 needs the map's wrapping. The same as Planet.neighbours_on in the Godot game.
        /// </summary>
        public int[][] NeighbourTables(int deepest)
        {
            var tables = new int[deepest + 1][];
            tables[0] = Array.Empty<int>();
            int count = (int)CountAt(1);
            tables[1] = new int[count * 6];
            for (int n = 0; n < count; n++)
            {
                Hex hex = Hex.FromSpiralIndex(n);
                for (int d = 0; d < 6; d++) tables[1][n * 6 + d] = (int)NumberOf(Wrap(1, hex.Neighbor((HexDirection)d)));
            }
            // Stepping from petal p in direction d lands on petal stepPetal, in the parent's neighbour in direction stepUp
            // (or in the same parent, if stepUp is -1).
            var stepUp = new int[42];
            var stepPetal = new int[42];
            var petals = Enumerable.Range(0, 7).Select(p => new Hex(0, 0).Child(p) - new Hex(0, 0).Child(0)).ToList();
            for (int p = 0; p < 7; p++)
                for (int d = 0; d < 6; d++)
                {
                    Hex there = petals[p].Neighbor((HexDirection)d);
                    stepUp[p * 6 + d] = petals.IndexOf(there.Parent) - 1;
                    stepPetal[p * 6 + d] = there.Petal;
                }
            for (int level = 2; level <= deepest; level++)
            {
                int[] up = tables[level - 1];
                int size = checked((int)CountAt(level));
                var table = new int[size * 6];
                for (int n = 0; n < size; n++)
                {
                    int parent = n / 7, from = n % 7 * 6;
                    for (int d = 0; d < 6; d++)
                    {
                        int step = stepUp[from + d];
                        table[n * 6 + d] = (step < 0 ? parent : up[parent * 6 + step]) * 7 + stepPetal[from + d];
                    }
                }
                tables[level] = table;
            }
            return tables;
        }

        public PlanetCell Parent(PlanetCell cell) => new PlanetCell(cell.Level - 1, cell.Hex.Parent);

        public PlanetCell Child(PlanetCell cell, int petal) => new PlanetCell(cell.Level + 1, cell.Hex.Child(petal));

        public IEnumerable<(HexAddress Address, PlanetCell Cell)> Descendants(HexAddress address, int depth) => depth == 0
            ? new[] { (address, Find(address)!.Value) }
            : Enumerable.Range(0, 7).SelectMany(petal => Descendants(address.Child(petal), depth - 1));

        public IEnumerable<(HexAddress Address, PlanetCell Cell)> AllAt(int level) =>
            Enumerable.Range(0, (int)CountAt(1)).SelectMany(root => Descendants(new HexAddress(root), level - 1));

        /// <summary>How many steps apart two hexes on a level are, going whichever way round is shortest.</summary>
        public int Distance(PlanetCell a, PlanetCell b)
        {
            Hex apart = b.Hex - a.Hex, period = _periods[a.Level];
            return Hex.At(apart.Position / period.Position).Within(1).Min(c => (apart - c.Times(period)).Length);
        }

        // ---- Addresses ----

        public PlanetCell? Find(HexAddress address)
        {
            if (address.Root >= CountAt(1)) return null;
            Hex hex = Hex.FromSpiralIndex(address.Root);
            foreach (char petal in address.Petals) hex = hex.Child(petal - '0');
            return new PlanetCell(address.Level, hex);
        }

        /// <summary>
        /// Hexes are numbered from 0 on each level so that a hex's children are numbers 7n to 7n + 6, in petal order.
        /// A level 1 hex's number is its spiral index.
        /// </summary>
        public long NumberOf(PlanetCell cell)
        {
            long number = 0, place = 1;
            Hex hex = cell.Hex;
            for (int level = cell.Level; level > 1; level--)
            {
                number += hex.Petal * place;
                place *= 7;
                hex = hex.Parent;
            }
            return hex.SpiralIndex * place + number;
        }

        public HexAddress AddressOf(PlanetCell cell)
        {
            var petals = new char[cell.Level - 1];
            Hex hex = cell.Hex;
            for (int i = cell.Level - 2; i >= 0; i--)
            {
                petals[i] = (char)('0' + hex.Petal);
                hex = hex.Parent;
            }
            return new HexAddress(hex.SpiralIndex, new string(petals));
        }

        // ---- Positions: how far east and north of the middle of hex 0, in level 1 hexes ----

        public Complex Position(PlanetCell cell) => cell.Hex.Position / Complex.Pow(Zoom, cell.Level - 1);

        public PlanetCell At(int level, Complex position) => Wrap(level, Hex.At(position * Complex.Pow(Zoom, level - 1)));

        /// <summary>The shortest way from one position to another.</summary>
        public Complex Way(Complex from, Complex to)
        {
            Complex apart = to - from, period = _periods[1].Position;
            return Hex.At(apart / period).Within(1).Select(c => apart - c.Position * period).OrderBy(way => way.Magnitude).First();
        }
    }
}
