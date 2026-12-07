using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace HexZoom
{
    /// <summary>One hex on the sphere: a hex on the flat grid of one of the icosahedron's 20 faces.</summary>
    public readonly struct GlobeCell : IEquatable<GlobeCell>
    {
        public int Level { get; }
        public int Face { get; }
        public Hex Hex { get; }

        public GlobeCell(int level, int face, Hex hex) { Level = level; Face = face; Hex = hex; }

        public bool Equals(GlobeCell other) => Level == other.Level && Face == other.Face && Hex == other.Hex;
        public override bool Equals(object? obj) => obj is GlobeCell other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Level, Face, Hex);
        public static bool operator ==(GlobeCell a, GlobeCell b) => a.Equals(b);
        public static bool operator !=(GlobeCell a, GlobeCell b) => !a.Equals(b);
    }

    /// <summary>
    /// A hex grid wrapped round a sphere. Each face of an icosahedron holds a triangle of the flat grid, and zooming in
    /// multiplies all of them by the same (2 + NE), so flowers still fit together across the joins.
    /// Six triangles meet at a point on a flat grid but only five meet at an icosahedron's corner, so the 12 hexes
    /// on the corners have five sides, and open into 6 rather than 7. No hex sphere can avoid that.
    /// </summary>
    public sealed class Globe
    {
        // Corner 0 is the north pole, 1-5 and 6-10 are rings, and 11 is the south pole.
        // Y is up, longitude 0 faces +Z, and east is +X.
        private static readonly Vector3[] Corners = Enumerable.Range(0, 12).Select(i =>
        {
            if (i == 0 || i == 11) return new Vector3(0, i == 0 ? 1 : -1, 0);
            double latitude = Math.Atan(0.5) * (i <= 5 ? 1 : -1);
            double longitude = (i <= 5 ? (i - 1) * 72 : (i - 6) * 72 + 36) * Math.PI / 180;
            return Direction(latitude, longitude);
        }).ToArray();

        // Corners anticlockwise from outside. The face's grid starts at the first and runs along to the second.
        private static readonly int[][] Faces = Enumerable.Range(0, 20).Select(f =>
        {
            int i = f % 5, j = (f + 1) % 5;
            return (f / 5) switch
            {
                0 => new[] { 0, 1 + i, 1 + j },
                1 => new[] { 1 + i, 6 + i, 1 + j },
                2 => new[] { 6 + i, 6 + j, 1 + j },
                _ => new[] { 11, 6 + j, 6 + i },
            };
        }).ToArray();

        // Across[face][k] is the face on the other side of the edge opposite the face's corner k.
        private static readonly int[][] Across = Faces.Select((corners, face) => Enumerable.Range(0, 3).Select(k =>
            Enumerable.Range(0, 20).First(g => g != face && corners.Where((_, i) => i != k).All(c => Faces[g].Contains(c)))
        ).ToArray()).ToArray();

        private readonly Hex[] _edges = new Hex[HexWorld.MaxLevels + 1]; // how far each level's grid runs along a face's edge
        private readonly GlobeCell[] _roots;
        private readonly Dictionary<GlobeCell, int> _rootNumbers;

        public int Size { get; }

        public Globe(int size)
        {
            Size = size;
            _edges[1] = new Hex(size, 0);
            for (int level = 2; level <= HexWorld.MaxLevels; level++) _edges[level] = _edges[level - 1].Child(0);

            var roots = new List<GlobeCell>();
            for (int face = 0; face < 20; face++)
                for (int r = 0; r <= size; r++)
                    for (int q = 0; q <= size - r; q++)
                        roots.Add(Cell(1, face, new Hex(q, r)));
            _roots = roots.Distinct().ToArray();
            _rootNumbers = _roots.Select((cell, i) => (cell, i)).ToDictionary(x => x.cell, x => x.i);
        }

        public long CountAt(int level) => 10L * Size * Size * (long)Math.Pow(7, level - 1) + 2;

        // ---- Getting around ----

        public bool IsPentagon(GlobeCell cell) => Weights(cell.Level, cell.Hex).Count(w => w == 0) == 2;

        public IEnumerable<GlobeCell> Neighbors(GlobeCell cell)
        {
            var seen = new List<GlobeCell>(6); // a pentagon's six directions lead to five places
            for (int d = 0; d < 6; d++)
            {
                GlobeCell next = Cell(cell.Level, cell.Face, cell.Hex.Neighbor((HexDirection)d));
                if (!seen.Contains(next)) seen.Add(next);
            }
            return seen;
        }

        public GlobeCell Parent(GlobeCell cell) => Cell(cell.Level - 1, cell.Face, cell.Hex.Parent);

        /// <summary>The hexes inside this one, with the petal digit each is known by.</summary>
        public IReadOnlyList<(int Petal, GlobeCell Cell)> Children(GlobeCell cell)
        {
            var children = new List<(int Petal, GlobeCell Cell)>(7);
            for (int petal = 0; petal < 7; petal++)
            {
                GlobeCell child = Cell(cell.Level + 1, cell.Face, cell.Hex.Child(petal));
                if (!children.Any(c => c.Cell == child)) children.Add((petal, child));
            }
            return children;
        }

        public IEnumerable<(HexAddress Address, GlobeCell Cell)> Descendants(HexAddress address, GlobeCell cell, int depth) => depth == 0
            ? new[] { (address, cell) }
            : Children(cell).SelectMany(child => Descendants(address.Child(child.Petal), child.Cell, depth - 1));

        public IEnumerable<(HexAddress Address, GlobeCell Cell)> AllAt(int level) =>
            _roots.SelectMany((root, i) => Descendants(new HexAddress(i), root, level - 1));

        /// <summary>The hexes around this one, laid out flat. Beyond a pentagon the same hex can turn up twice.</summary>
        public IEnumerable<(Hex Offset, GlobeCell Cell)> Around(GlobeCell cell, int radius) =>
            default(Hex).Within(radius).Select(offset => (offset, Cell(cell.Level, cell.Face, cell.Hex + offset)));

        // ---- Addresses ----

        public GlobeCell? Find(HexAddress address)
        {
            if (address.Root >= _roots.Length) return null;
            GlobeCell cell = _roots[address.Root];
            foreach (char petal in address.Petals)
            {
                var match = Children(cell).Where(c => c.Petal == petal - '0').ToList();
                if (match.Count == 0) return null; // a pentagon's missing petal
                cell = match[0].Cell;
            }
            return cell;
        }

        public HexAddress AddressOf(GlobeCell cell)
        {
            var petals = new char[cell.Level - 1];
            while (cell.Level > 1)
            {
                GlobeCell parent = Parent(cell), child = cell;
                petals[cell.Level - 2] = (char)('0' + Children(parent).First(c => c.Cell == child).Petal);
                cell = parent;
            }
            return new HexAddress(_rootNumbers[cell], new string(petals));
        }

        // ---- Positions ----

        /// <summary>Angles in radians. North and east are positive.</summary>
        public static Vector3 Direction(double latitude, double longitude) => new Vector3(
            (float)(Math.Cos(latitude) * Math.Sin(longitude)), (float)Math.Sin(latitude), (float)(Math.Cos(latitude) * Math.Cos(longitude)));

        /// <summary>The middle of a hex, as a direction from the middle of the sphere.</summary>
        public Vector3 Position(GlobeCell cell)
        {
            long[] w = Weights(cell.Level, cell.Hex);
            int[] corners = Faces[cell.Face];
            return Vector3.Normalize(Corners[corners[0]] * w[0] + Corners[corners[1]] * w[1] + Corners[corners[2]] * w[2]);
        }

        /// <summary>The hex in a direction from the middle of the sphere.</summary>
        public GlobeCell At(int level, Vector3 direction)
        {
            int face = 0;
            float best = float.MinValue;
            for (int f = 0; f < 20; f++)
            {
                float towards = Vector3.Dot(direction, Corners[Faces[f][0]] + Corners[Faces[f][1]] + Corners[Faces[f][2]]);
                if (towards > best) { best = towards; face = f; }
            }
            return Cell(level, face, Hex.At(OnFace(level, face, direction)));
        }

        /// <summary>The largest angle between neighbours on a level, which is at the middle of a face.</summary>
        public double WidestStep(int level)
        {
            double edge = Vector3.Distance(Corners[0], Corners[1]);
            double depth = (Corners[0] + Corners[1] + Corners[2]).Length() / 3;
            return edge / (_edges[level].Position.Magnitude * depth) * 1.001;
        }

        /// <summary>Which way north is on a hex's own flat grid, as an angle anticlockwise from its E.</summary>
        public double NorthOnGrid(GlobeCell cell)
        {
            Vector3 here = Position(cell);
            Vector3 north = here.Y * here.Y > 0.9999f ? new Vector3(0, 0, -1) : Vector3.UnitY - here * here.Y;
            return (OnFace(cell.Level, cell.Face, here + north * 0.001f) - OnFace(cell.Level, cell.Face, here)).Phase;
        }

        private Complex OnFace(int level, int face, Vector3 direction)
        {
            Vector3 a = Corners[Faces[face][0]], b = Corners[Faces[face][1]], c = Corners[Faces[face][2]];
            double wa = Vector3.Dot(direction, Vector3.Cross(b, c)), wb = Vector3.Dot(direction, Vector3.Cross(c, a)), wc = Vector3.Dot(direction, Vector3.Cross(a, b));
            return (wb + wc * new Hex(0, 1).Position) / (wa + wb + wc) * _edges[level].Position;
        }

        // ---- The joins between faces ----

        /// <summary>How strongly a hex is pulled to each of its face's corners, in exact whole numbers. Negative means outside.</summary>
        private long[] Weights(int level, Hex h)
        {
            Hex edge = _edges[level];
            long q = edge.Q + edge.R, r = -edge.R; // edge's mirror image, so this divides h by edge
            long s = h.Q * q - h.R * r, t = h.Q * r + h.R * q + h.R * r;
            return new[] { Total(edge) - s - t, s, t };
        }

        private static long Total(Hex edge) => (long)edge.Q * edge.Q + (long)edge.Q * edge.R + (long)edge.R * edge.R;

        /// <summary>The one true cell for a hex on a face's grid, even if it's off the edge of that face.</summary>
        private GlobeCell Cell(int level, int face, Hex h)
        {
            long[] w = Weights(level, h);
            int start = face;
            for (int k; w[k = w[0] < w[1] ? w[0] < w[2] ? 0 : 2 : w[1] < w[2] ? 1 : 2] < 0;)
            {
                // Fold over the edge it's outside. The far corner of the next face mirrors the one we're leaving.
                int next = Across[face][k];
                long outside = w[k];
                int[] from = Faces[face];
                w = Faces[next].Select(c => Array.IndexOf(from, c) is var i && i >= 0 ? w[i] + outside : -outside).ToArray();
                face = next;
            }
            if (w[0] == 0 || w[1] == 0 || w[2] == 0)
            {
                // On an edge or corner several faces share it, so always use the lowest numbered.
                int[] corners = Faces[face];
                int lowest = Enumerable.Range(0, 20).First(f => corners.Where((_, i) => w[i] > 0).All(c => Faces[f].Contains(c)));
                w = Faces[lowest].Select(c => Array.IndexOf(corners, c) is var i && i >= 0 ? w[i] : 0).ToArray();
                face = lowest;
            }
            else if (face == start) return new GlobeCell(level, face, h);

            Hex edge = _edges[level];
            long total = Total(edge);
            return new GlobeCell(level, face, new Hex(
                (int)((w[1] * edge.Q - w[2] * edge.R) / total), (int)((w[1] * edge.R + w[2] * edge.Q + w[2] * edge.R) / total)));
        }
    }
}
