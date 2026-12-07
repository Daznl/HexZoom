using System;
using System.Collections.Generic;
using System.Numerics;

namespace HexZoom
{
    /// <summary>The six ways out of a hex, anticlockwise from east. Same order as the Unity "sides".</summary>
    public enum HexDirection { E, NE, NW, W, SW, SE }

    /// <summary>
    /// A hex in axial coordinates on one level's grid: Q steps east plus R steps north-east.
    /// Zooming in multiplies the grid by (2 + NE), which scales it by exactly sqrt(7) and turns it 19.1 degrees,
    /// so every level lands on whole numbers.
    /// </summary>
    public readonly struct Hex : IEquatable<Hex>
    {
        // Petal 0 is the centre; petal d (1..6) is one step in direction d - 1.
        private static readonly Hex[] Petals =
        {
            new Hex(0, 0), new Hex(1, 0), new Hex(0, 1), new Hex(-1, 1), new Hex(-1, 0), new Hex(0, -1), new Hex(1, -1)
        };

        // (Q + 5R) mod 7 is different for each petal of a flower, so it identifies the petal.
        private static readonly int[] PetalByResidue = { 0, 1, 5, 6, 3, 2, 4 };

        private static readonly Complex NorthEast = new Complex(0.5, Math.Sqrt(3) / 2);
        private static readonly Complex ZoomFactor = 2 + NorthEast;

        public int Q { get; }
        public int R { get; }

        public Hex(int q, int r) { Q = q; R = r; }

        public int Length => (Math.Abs(Q) + Math.Abs(R) + Math.Abs(Q + R)) / 2;
        public int DistanceTo(Hex other) => (this - other).Length;

        public Hex Neighbor(HexDirection direction) => this + Petals[(int)direction + 1];

        /// <summary>Which petal (0..6) of its parent's flower this hex is.</summary>
        public int Petal => PetalByResidue[(((Q + 5 * R) % 7) + 7) % 7];

        /// <summary>The hex one level out that contains this one.</summary>
        public Hex Parent
        {
            get
            {
                Hex centre = this - Petals[Petal];
                return new Hex((3 * centre.Q + centre.R) / 7, (2 * centre.R - centre.Q) / 7);
            }
        }

        /// <summary>One of the seven hexes inside this one, on the next level in.</summary>
        public Hex Child(int petal) => new Hex(2 * Q - R, Q + 3 * R) + Petals[petal];

        /// <summary>Position on this hex's own level, where neighbouring centres are 1 apart and north is +Y.</summary>
        public Complex Position => Q + R * NorthEast;

        /// <summary>Position measured on the level 1 map, which gives true compass bearings from any level.</summary>
        public Complex TruePosition(int level) => Position / Complex.Pow(ZoomFactor, level - 1);

        /// <summary>The hex under a position on that level's own grid.</summary>
        public static Hex At(Complex position)
        {
            double r = position.Imaginary / NorthEast.Imaginary;
            double q = position.Real - r / 2;
            double s = -q - r;
            double rq = Math.Round(q), rr = Math.Round(r), rs = Math.Round(s);
            double dq = Math.Abs(rq - q), dr = Math.Abs(rr - r), ds = Math.Abs(rs - s);
            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new Hex((int)rq, (int)rr);
        }

        /// <summary>How far a level's grid is turned anticlockwise from level 1, in radians.</summary>
        public static double Turn(int level) => (level - 1) * ZoomFactor.Phase;

        // ---- Spiral numbering: 0 is the middle, 1-6 the first ring, 7-18 the second. Matches Unity's (ring, position). ----

        public int SpiralIndex
        {
            get
            {
                int ring = Length;
                for (int side = 0; side < 6; side++)
                {
                    Hex corner = Petals[side + 1] * ring;
                    int along = DistanceTo(corner);
                    if (along < ring && corner + Petals[(side + 2) % 6 + 1] * along == this)
                        return 3 * ring * (ring - 1) + 1 + side * ring + along;
                }
                return 0;
            }
        }

        public static Hex FromSpiralIndex(int index)
        {
            if (index == 0) return default;
            int ring = 1;
            while (3 * ring * (ring + 1) < index) ring++;
            int position = index - 1 - 3 * ring * (ring - 1);
            int side = position / ring;
            return Petals[side + 1] * ring + Petals[(side + 2) % 6 + 1] * (position % ring);
        }

        public IEnumerable<Hex> Within(int radius)
        {
            for (int q = -radius; q <= radius; q++)
                for (int r = Math.Max(-radius, -q - radius); r <= Math.Min(radius, -q + radius); r++)
                    yield return this + new Hex(q, r);
        }

        public static Hex operator +(Hex a, Hex b) => new Hex(a.Q + b.Q, a.R + b.R);
        public static Hex operator -(Hex a, Hex b) => new Hex(a.Q - b.Q, a.R - b.R);
        public static Hex operator *(Hex a, int k) => new Hex(a.Q * k, a.R * k);
        public static bool operator ==(Hex a, Hex b) => a.Equals(b);
        public static bool operator !=(Hex a, Hex b) => !a.Equals(b);
        public bool Equals(Hex other) => Q == other.Q && R == other.R;
        public override bool Equals(object? obj) => obj is Hex other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Q, R);
        public override string ToString() => $"({Q}, {R})";
    }
}
