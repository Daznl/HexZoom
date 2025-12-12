using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class HexMapCache : MonoBehaviour
{
    [Header("References")]
    public GameManager gameManager;   // Assign in Inspector

    [Header("Runtime")]
    public HexMapData hexMapData;

    private readonly Dictionary<int, HexMapData> radiusCache = new Dictionary<int, HexMapData>();

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.C))
        {
            for (int radiusToCache = 0; radiusToCache <= 5; radiusToCache++)
            {
                if (File.Exists(SavePath(radiusToCache)))
                {
                    Debug.Log($"✅ Radius {radiusToCache} cache exists. Loading from disk...");
                    hexMapData = LoadFromDisk(radiusToCache);
                }
                else
                {
                    Debug.Log($"⚙️ Generating radius {radiusToCache} (this may take a while)...");
                    hexMapData = GenerateAndCachePersistent(radiusToCache);
                    SaveToDisk(hexMapData);
                    Debug.Log($"💾 Saved radius {radiusToCache} to {SavePath(radiusToCache)}");
                }

                radiusCache[radiusToCache] = hexMapData;
            }
        }
    }

    public HexMapData GenerateSaveAndCache(int radius)
    {
        // Generate the data
        var data = GenerateAndCachePersistent(radius);

        // Save to disk
        SaveToDisk(data);

        // Store in runtime cache
        radiusCache[radius] = data;

        return data;
    }

    public void PrecomputeAll(int maxRadius)
    {
        for (int r = 0; r <= maxRadius; r++)
        {
            if (File.Exists(SavePath(r)))
            {
                Debug.Log($"⏩ Radius {r} already saved. Skipping generation.");
                continue;
            }

            Debug.Log($"⚙️ Generating radius {r}...");
            var data = GenerateAndCachePersistent(r);
            SaveToDisk(data);
            radiusCache[r] = data;
            Debug.Log($"💾 Saved radius {r} to {SavePath(r)}");
        }
    }

    // ---------- Generate & Save ----------

    public HexMapData GenerateAndCachePersistent(int radius)
    {
        Debug.Log($"HexMapCache Generating Map {radius}");
        // 1) Clear old GameManager state
        gameManager.level1Hexagons.Clear();
        gameManager.level2Hexagons.Clear();
        gameManager.level3Hexagons.Clear();
        gameManager.level4Hexagons.Clear();

        gameManager.level1HexLookup.Clear();
        gameManager.level2HexLookup.Clear();
        gameManager.level3HexLookup.Clear();
        gameManager.level4HexLookup.Clear();

        // 2) Generate map
        gameManager.createHexagonMap.GenerateHexagonMap(radius);

        // 3) Build serializable HexMapData
        var data = new HexMapData { radius = radius };

        foreach (var hex in gameManager.level1Hexagons)
            data.level1Cells.Add(ConvertHexToData(hex, new List<HexDirection>()));

        foreach (var hex in gameManager.level2Hexagons)
            data.level2Cells.Add(ConvertHexToData(hex, hex.precomputedBorders));

        foreach (var hex in gameManager.level3Hexagons)
            data.level3Cells.Add(ConvertHexToData(hex, hex.precomputedBorders));

        foreach (var hex in gameManager.level4Hexagons)
            data.level4Cells.Add(ConvertHexToData(hex, hex.precomputedBorders));

        Debug.Log($"✅ Generated full map radius {radius} with " +
                  $"{data.level1Cells.Count} L1, {data.level2Cells.Count} L2, " +
                  $"{data.level3Cells.Count} L3, {data.level4Cells.Count} L4 cells.");

        return data;
    }

    // ---------- Strongly-typed converters ----------

    private HexCellData ConvertHexToData(Level1Hexagon hex, List<HexDirection> borders)
    {
        var cell = MakeCellShell(hex.coords, hex.transform.position, borders);
        AddNeighbors(hex.neighbors, ref cell);
        return cell;
    }

    private HexCellData ConvertHexToData(Level2Hexagon hex, List<HexDirection> borders)
    {
        var cell = MakeCellShell(hex.coords, hex.transform.position, borders);

        AddNeighbors(hex.neighbors, ref cell);
        return cell;
    }

    private HexCellData ConvertHexToData(Level3Hexagon hex, List<HexDirection> borders)
    {
        var cell = MakeCellShell(hex.coords, hex.transform.position, borders);
        AddNeighbors(hex.neighbors, ref cell);
        return cell;
    }

    private HexCellData ConvertHexToData(Level4Hexagon hex, List<HexDirection> borders)
    {
        var cell = MakeCellShell(hex.coords, hex.transform.position, borders);
        AddNeighbors(hex.neighbors, ref cell);
        return cell;
    }

    // ---------- Helpers ----------

    private HexCellData MakeCellShell(int?[] coords, Vector3 worldPos, List<HexDirection> borders)
    {
        var cell = new HexCellData
        {
            coords = ConvertCoords(coords),
            worldPos = new Vector2(worldPos.x, worldPos.y),
            isBorder = borders != null && borders.Count > 0,
            borderDirs = new List<string>(),
            neighbors = new List<NeighborCoords>() // start empty
        };

        if (borders != null)
            for (int i = 0; i < borders.Count; i++)
                cell.borderDirs.Add(borders[i].ToString());

        return cell;
    }

    private static int[] ConvertCoords(int?[] coords)
    {
        if (coords == null)
        {
            Debug.LogError("coords were null");
            return Array.Empty<int>();
        }
        int[] arr = new int[coords.Length];
        for (int i = 0; i < coords.Length; i++)
            arr[i] = coords[i] ?? -1;
        return arr;
    }

    // ---------- Strongly-typed neighbor saver ----------

    private static void AddNeighbors(HexNeighbors<Level1Hexagon> n, ref HexCellData cell)
    {
        TryAddNeighbor(n.East?.coords, ref cell);
        TryAddNeighbor(n.NorthEast?.coords, ref cell);
        TryAddNeighbor(n.NorthWest?.coords, ref cell);
        TryAddNeighbor(n.West?.coords, ref cell);
        TryAddNeighbor(n.SouthWest?.coords, ref cell);
        TryAddNeighbor(n.SouthEast?.coords, ref cell);
    }

    private static void AddNeighbors(HexNeighbors<Level2Hexagon> n, ref HexCellData cell)
    {
        TryAddNeighbor(n.East?.coords, ref cell);
        TryAddNeighbor(n.NorthEast?.coords, ref cell);
        TryAddNeighbor(n.NorthWest?.coords, ref cell);
        TryAddNeighbor(n.West?.coords, ref cell);
        TryAddNeighbor(n.SouthWest?.coords, ref cell);
        TryAddNeighbor(n.SouthEast?.coords, ref cell);
    }

    private static void AddNeighbors(HexNeighbors<Level3Hexagon> n, ref HexCellData cell)
    {
        TryAddNeighbor(n.East?.coords, ref cell);
        TryAddNeighbor(n.NorthEast?.coords, ref cell);
        TryAddNeighbor(n.NorthWest?.coords, ref cell);
        TryAddNeighbor(n.West?.coords, ref cell);
        TryAddNeighbor(n.SouthWest?.coords, ref cell);
        TryAddNeighbor(n.SouthEast?.coords, ref cell);
    }

    private static void AddNeighbors(HexNeighbors<Level4Hexagon> n, ref HexCellData cell)
    {
        TryAddNeighbor(n.East?.coords, ref cell);
        TryAddNeighbor(n.NorthEast?.coords, ref cell);
        TryAddNeighbor(n.NorthWest?.coords, ref cell);
        TryAddNeighbor(n.West?.coords, ref cell);
        TryAddNeighbor(n.SouthWest?.coords, ref cell);
        TryAddNeighbor(n.SouthEast?.coords, ref cell);
    }

    private static void TryAddNeighbor(int?[] coords, ref HexCellData cell)
    {
        if (coords == null) return;
        cell.neighbors.Add(new NeighborCoords { coords = ConvertCoords(coords) });
    }

    // ---------- Save / Load ----------

    private string SavePath(int radius) =>
        Path.Combine(Application.persistentDataPath, $"HexMap_Radius{radius}_Full.json");

    private void SaveToDisk(HexMapData data)
    {
        string json = JsonUtility.ToJson(data, true);
        File.WriteAllText(SavePath(data.radius), json);
    }

    private HexMapData LoadFromDisk(int radius)
    {
        string json = File.ReadAllText(SavePath(radius));
        return JsonUtility.FromJson<HexMapData>(json);
    }

    public HexMapData GetCached(int radius)
    {
        if (radiusCache.TryGetValue(radius, out var data)) return data;
        if (File.Exists(SavePath(radius))) return LoadFromDisk(radius);
        return null;
    }
}