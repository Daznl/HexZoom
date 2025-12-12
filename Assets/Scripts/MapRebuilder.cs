using System.Collections.Generic;
using System.IO;
using UnityEngine;
using HexGrid;

public class MapRebuilder : MonoBehaviour
{
    [Header("References")]
    public GameManager gameManager;
    public HexMapCache hexMapCache;

    [Header("Prefabs")]
    public GameObject PrefabLevel1;
    public GameObject PrefabLevel2;
    public GameObject PrefabLevel3;
    public GameObject PrefabLevel4;

    private Dictionary<string, Level1Hexagon> l1Lookup = new();
    private Dictionary<string, Level2Hexagon> l2Lookup = new();
    private Dictionary<string, Level3Hexagon> l3Lookup = new();
    private Dictionary<string, Level4Hexagon> l4Lookup = new();

    // --------------------------------------------------
    // Entry point
    // --------------------------------------------------

    //public void HandleGenerateRequest(int radius)
    //{
    //    if (hexMapCache.GetCached(radius) != null)
    //    {
    //        Debug.Log($"♻️ Rebuilding map with radius {radius} from cache");
    //        RebuildMap(radius);
    //        gameManager.hexTypeAssigner.AssignHexTypes();
    //    }
    //    else
    //    {
    //        Debug.Log($"⚙️ Generating fresh map with radius {radius} and caching it");
    //        hexMapCache.GenerateAndCachePersistent(radius);
    //        RebuildMap(radius);
    //        gameManager.hexTypeAssigner.AssignHexTypes();
    //    }
    //}

    public void HandleGenerateRequest(int radius)
    {
        var data = hexMapCache.GetCached(radius);

        if (data != null)
        {
            Debug.Log($"♻️ Rebuilding map with radius {radius} from cache");
        }
        else
        {
            Debug.Log($"⚙️ Generating fresh map with radius {radius} and caching it");
            data = hexMapCache.GenerateSaveAndCache(radius);
        }

        RebuildMap(radius);
        gameManager.hexTypeAssigner.AssignHexTypes();
    }

    public void RebuildMap(int radius)
    {
        HexMapData mapData = hexMapCache.GetCached(radius);
        if (mapData == null)
        {
            Debug.LogError($"❌ No cached data found for radius {radius}");
            return;
        }

        ClearGameManagerState();

        // Step 1 – Rebuild hexagons
        BuildLevel1(mapData.level1Cells);
        BuildLevel2(mapData.level2Cells);
        BuildLevel3(mapData.level3Cells);
        BuildLevel4(mapData.level4Cells);

        // Step 2 – Restore neighbors
        RestoreNeighbors(mapData.level1Cells, l1Lookup);
        RestoreNeighbors(mapData.level2Cells, l2Lookup);
        RestoreNeighbors(mapData.level3Cells, l3Lookup);
        RestoreNeighbors(mapData.level4Cells, l4Lookup);

        // Step 3 – Restore borders (includes special case for Level4 vs Level2)
        RestoreBorders(mapData.level2Cells, l2Lookup);
        RestoreBorders(mapData.level3Cells, l3Lookup);
        RestoreBorders(mapData.level4Cells, l4Lookup);

        Debug.Log($"✅ Rebuilt map radius {radius} with " +
                $"{mapData.level1Cells.Count} L1, {mapData.level2Cells.Count} L2, " +
                $"{mapData.level3Cells.Count} L3, {mapData.level4Cells.Count} L4 cells.");

        gameManager.gMStateFunction.EnterInitialGridLevel1State();
    }

    private static string Key(int[] coords, int depth)
    {
        int n = Mathf.Min(depth, coords.Length);
        if (n <= 0) return "";
        var tmp = new int[n];
        for (int i = 0; i < n; i++) tmp[i] = coords[i];
        return string.Join("_", tmp);
    }

    private void ClearGameManagerState()
    {
        gameManager.level1Hexagons.Clear();
        gameManager.level2Hexagons.Clear();
        gameManager.level3Hexagons.Clear();
        gameManager.level4Hexagons.Clear();

        gameManager.level1HexLookup.Clear();
        gameManager.level2HexLookup.Clear();
        gameManager.level3HexLookup.Clear();
        gameManager.level4HexLookup.Clear();

        l1Lookup.Clear();
        l2Lookup.Clear();
        l3Lookup.Clear();
        l4Lookup.Clear();
    }

    // --------------------------------------------------
    // Level builders
    // --------------------------------------------------
    private void BuildLevel1(List<HexCellData> cells)
    {
        foreach (var cell in cells)
        {
            GameObject go = Instantiate(PrefabLevel1, new Vector3(cell.worldPos.x, cell.worldPos.y, 0), Quaternion.identity);
            var hex = go.GetComponent<Level1Hexagon>();

            hex.coords = ToNullableCoords(cell.coords);
            hex.Initialize(go.name, cell.coords[0], 0);
            gameManager.level1Hexagons.Add(hex);
            gameManager.level1HexLookup[(cell.coords[0], cell.coords[1])] = hex;

            l1Lookup[Key(cell.coords, 2)] = hex;
        }
    }

    private void BuildLevel2(List<HexCellData> cells)
    {
        foreach (var cell in cells)
        {
            GameObject go = Instantiate(PrefabLevel2, new Vector3(cell.worldPos.x, cell.worldPos.y, -1), Quaternion.identity);
            var hex = go.GetComponent<Level2Hexagon>();

            hex.coords = ToNullableCoords(cell.coords);
            hex.Initialize(go.name, l1Lookup[CoordKey(cell.coords, 2)]); // parent is level1
            gameManager.level2Hexagons.Add(hex);
            gameManager.level2HexLookup[(cell.coords[0], cell.coords[1], cell.coords[2])] = hex;

            l2Lookup[Key(cell.coords, 3)] = hex;

            // ✅ Set parent transform to Level1
            string parentKey = CoordKey(cell.coords, 2);
            if (l1Lookup.TryGetValue(parentKey, out var parent))
                go.transform.SetParent(parent.transform);
        }
    }

    private void BuildLevel3(List<HexCellData> cells)
    {
        foreach (var cell in cells)
        {
            GameObject go = Instantiate(PrefabLevel3, new Vector3(cell.worldPos.x, cell.worldPos.y, -2), Quaternion.identity);
            var hex = go.GetComponent<Level3Hexagon>();

            hex.coords = ToNullableCoords(cell.coords);
            hex.Initialize(go.name,
                l2Lookup[CoordKey(cell.coords, 3)], // parent L2
                l1Lookup[CoordKey(cell.coords, 2)] // grandparent L1
            );
            gameManager.level3Hexagons.Add(hex);
            gameManager.level3HexLookup[(cell.coords[0], cell.coords[1], cell.coords[2], cell.coords[3])] = hex;

            l3Lookup[Key(cell.coords, 4)] = hex;

            // ✅ Set parent transform to Level2
            string parentKey = CoordKey(cell.coords, 3);
            if (l2Lookup.TryGetValue(parentKey, out var parent))
                go.transform.SetParent(parent.transform);
        }
    }

    private void BuildLevel4(List<HexCellData> cells)
    {
        foreach (var cell in cells)
        {
            GameObject go = Instantiate(PrefabLevel4, new Vector3(cell.worldPos.x, cell.worldPos.y, -3), Quaternion.identity);
            var hex = go.GetComponent<Level4Hexagon>();

            hex.coords = ToNullableCoords(cell.coords);
            hex.Initialize(go.name,
                l3Lookup[CoordKey(cell.coords, 4)], // parent L3
                l2Lookup[CoordKey(cell.coords, 3)], // grandparent L2
                l1Lookup[CoordKey(cell.coords, 2)]);

            gameManager.level4Hexagons.Add(hex);
            gameManager.level4HexLookup[(cell.coords[0], cell.coords[1], cell.coords[2], cell.coords[3], cell.coords[4])] = hex;

            l4Lookup[Key(cell.coords, 5)] = hex;

            // ✅ Set parent transform to Level3
            string parentKey = CoordKey(cell.coords, 4);
            if (l3Lookup.TryGetValue(parentKey, out var parent))
                go.transform.SetParent(parent.transform);
        }
    }
    // --------------------------------------------------
    // Neighbors & Borders
    // --------------------------------------------------
    private void RestoreNeighbors<T>(List<HexCellData> cells, Dictionary<string, T> lookup) where T : MonoBehaviour
    {
        foreach (var cell in cells)
        {
            string parentKey = CoordKey(cell.coords);

            if (!lookup.TryGetValue(parentKey, out var hex) || hex == null)
            {
                Debug.LogWarning($"Hex not found for key {parentKey}");
                continue;
            }

            if (hex is IHex<T> h)
            {
                HexNeighbors<T> neighborStruct = new HexNeighbors<T>();

                for (int i = 0; i < cell.neighbors.Count; i++)
                {
                    var nWrapper = cell.neighbors[i];
                    if (nWrapper == null || nWrapper.coords == null) continue;

                    // 🔧 Extract the actual coords array
                    string nKey = CoordKey(nWrapper.coords);

                    if (!lookup.TryGetValue(nKey, out var neighbor) || neighbor == null)
                    {
                        Debug.LogWarning($"Neighbor not found for {nKey} (parent {parentKey})");
                        continue;
                    }

                    switch (i)
                    {
                        case 0: neighborStruct.East = neighbor; break;
                        case 1: neighborStruct.NorthEast = neighbor; break;
                        case 2: neighborStruct.NorthWest = neighbor; break;
                        case 3: neighborStruct.West = neighbor; break;
                        case 4: neighborStruct.SouthWest = neighbor; break;
                        case 5: neighborStruct.SouthEast = neighbor; break;
                    }
                }

                h.neighbors = neighborStruct;
            }
        }
    }

    // private void RestoreBorders<T>(List<HexCellData> cells, Dictionary<string, T> lookup) where T : MonoBehaviour
    // {
    //     foreach (var cell in cells)
    //     {
    //         if (!lookup.TryGetValue(CoordKey(cell.coords), out var hex)) continue;

    //         if (hex is Level2Hexagon l2) l2.precomputedBorders = ParseBorders(cell.borderDirs);
    //         if (hex is Level3Hexagon l3) l3.precomputedBorders = ParseBorders(cell.borderDirs);
    //         if (hex is Level4Hexagon l4) l4.precomputedBorders = ParseBorders(cell.borderDirs);
    //     }
    // }

    // --------------------------------------------------
    // Helpers
    // --------------------------------------------------
    private int?[] ToNullableCoords(int[] coords)
    {
        var arr = new int?[coords.Length];
        for (int i = 0; i < coords.Length; i++) arr[i] = coords[i];
        return arr;
    }

    // 🔧 FIX: Strip trailing -1 padding values
    private string CoordKey(int[] coords)
    {
        int validLength = coords.Length;
        while (validLength > 0 && coords[validLength - 1] == -1)
            validLength--;

        if (validLength <= 0) return "";
        int[] sub = new int[validLength];
        System.Array.Copy(coords, sub, validLength);
        return string.Join("_", sub);
    }

    private string CoordKey(int[] coords, int depth)
    {
        int[] sub = new int[depth];
        for (int i = 0; i < depth; i++) sub[i] = coords[i];
        return string.Join("_", sub);
    }

    private List<HexDirection> ParseBorders(List<string> dirs)
    {
        var result = new List<HexDirection>();
        foreach (var d in dirs)
        {
            if (System.Enum.TryParse(d, out HexDirection dir)) result.Add(dir);
        }
        return result;
    }

    private void RestoreBorders<T>(List<HexCellData> cells, Dictionary<string, T> lookup) where T : MonoBehaviour
    {
        foreach (var cell in cells)
        {
            if (!lookup.TryGetValue(CoordKey(cell.coords), out var hex)) continue;

            if (hex is Level2Hexagon l2)
            {
                BorderUtils.ComputeBorders(
                    l2,
                    h => h.neighbors,
                    h => h.precomputedBorders,
                    h => h.parentHex,
                    p => p.borderLevel2Hexes
                );
            }
            else if (hex is Level3Hexagon l3)
            {
                BorderUtils.ComputeBorders(
                    l3,
                    h => h.neighbors,
                    h => h.precomputedBorders,
                    h => h.grandparentHex,
                    p => p.borderLevel3Hexes
                );
            }
            else if (hex is Level4Hexagon l4)
            {
                // Pass 1 – relative to Level1 (great-grandparent)
                BorderUtils.ComputeBorders(
                    l4,
                    h => h.neighbors,
                    h => h.precomputedBorders,
                    h => h.greatGrandParentHex,
                    p => p.borderLevel4Hexes
                );

                // Pass 2 – relative to Level2 (grandparent)
                BorderUtils.ComputeBorders(
                    l4,
                    h => h.neighbors,
                    h => h.precomputedBorders,
                    h => h.grandparentHex,
                    p => p.borderLevel4Hexes
                );
            }
        }
    }
}