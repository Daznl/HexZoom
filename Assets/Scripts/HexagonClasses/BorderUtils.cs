using System; 
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class BorderUtils
{
    public static void ComputeBorders<TSelf, TParent>(
        TSelf hex,
        Func<TSelf, HexNeighbors<TSelf>> getNeighbors,
        Func<TSelf, List<HexDirection>> getBorderList,
        Func<TSelf, TParent> getParent,
        Func<TParent, List<TSelf>> getParentBorderList
    )
        where TSelf : class
        where TParent : class
    {
        var borders = getBorderList(hex);
        borders.Clear();

        var parent = getParent(hex);
        var neighbors = getNeighbors(hex);

        // Loop over all directions
        foreach (HexDirection dir in Enum.GetValues(typeof(HexDirection)))
        {
            TSelf neighbor = null;
            switch (dir)
            {
                case HexDirection.E:  neighbor = neighbors.East; break;
                case HexDirection.NE: neighbor = neighbors.NorthEast; break;
                case HexDirection.NW: neighbor = neighbors.NorthWest; break;
                case HexDirection.W:  neighbor = neighbors.West; break;
                case HexDirection.SW: neighbor = neighbors.SouthWest; break;
                case HexDirection.SE: neighbor = neighbors.SouthEast; break;
            }

            if (neighbor == null || !Equals(getParent(neighbor), parent))
            {
                borders.Add(dir);
            }
        }

        // Register in parent’s cache
        if (borders.Count > 0 && parent != null)
        {
            var borderList = getParentBorderList(parent);
            if (!borderList.Contains(hex))
                borderList.Add(hex);
        }
    }
}