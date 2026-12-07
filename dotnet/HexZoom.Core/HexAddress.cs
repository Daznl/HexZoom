using System;
using System.Collections.Generic;
using System.Linq;

namespace HexZoom
{
    /// <summary>
    /// A hex's "postcode": its level 1 number, then one petal digit (0-6) per level below. "8-364" is a level 4 hex.
    /// Anything that starts with "8-36" is inside 8-36.
    /// </summary>
    public sealed class HexAddress : IEquatable<HexAddress>
    {
        public int Root { get; }
        public string Petals { get; }
        public Hex Hex { get; }
        public int Level => Petals.Length + 1;

        public HexAddress(int root, string petals = "")
        {
            Root = root;
            Petals = petals;
            Hex hex = Hex.FromSpiralIndex(root);
            foreach (char petal in petals) hex = hex.Child(petal - '0');
            Hex = hex;
        }

        public static HexAddress Of(Hex hex, int level)
        {
            var petals = new char[level - 1];
            for (int i = level - 2; i >= 0; i--)
            {
                petals[i] = (char)('0' + hex.Petal);
                hex = hex.Parent;
            }
            return new HexAddress(hex.SpiralIndex, new string(petals));
        }

        public static bool TryParse(string text, out HexAddress? address)
        {
            address = null;
            string[] parts = text.Split(new[] { '-' }, 2);
            if (parts[0].Length == 0 || parts[0].Length > 6 || !parts[0].All(c => c >= '0' && c <= '9')) return false;
            string petals = parts.Length == 2 ? parts[1] : "";
            if (parts.Length == 2 && petals.Length == 0) return false;
            if (!petals.All(c => c >= '0' && c <= '6') || petals.Length >= HexWorld.MaxLevels) return false;
            address = new HexAddress(int.Parse(parts[0]), petals);
            return true;
        }

        public HexAddress? Parent => Level == 1 ? null : AncestorAt(Level - 1);
        public HexAddress AncestorAt(int level) => level == Level ? this : new HexAddress(Root, Petals.Substring(0, level - 1));
        public HexAddress Child(int petal) => new HexAddress(Root, Petals + petal);
        public HexAddress Neighbor(HexDirection direction) => Of(Hex.Neighbor(direction), Level);

        public IEnumerable<HexAddress> Descendants(int depth) => depth == 0
            ? new[] { this }
            : Enumerable.Range(0, 7).SelectMany(petal => Child(petal).Descendants(depth - 1));

        public bool Equals(HexAddress? other) => other is object && Root == other.Root && Petals == other.Petals;
        public override bool Equals(object? obj) => Equals(obj as HexAddress);
        public override int GetHashCode() => HashCode.Combine(Root, Petals);
        public override string ToString() => Petals.Length == 0 ? Root.ToString() : $"{Root}-{Petals}";
    }
}
