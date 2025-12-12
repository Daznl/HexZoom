using System.Collections.Generic;
using UnityEngine;
using System.Threading.Tasks;
using System;

public class CreateHexagonMap : MonoBehaviour
{
    public GameManager gameManager;
    public float hexRadius = 1.0f;

    public enum BiomeType { Mountain, Plains, Desert, Water }
    public enum SubBiomeType { High, Low }

    public GameObject PrefabLevel1;
    public GameObject PrefabLevel2;
    public GameObject PrefabLevel3;
    public GameObject PrefabLevel4;

    public void GenerateHexagonMap(int radius)
    {
        generateLevelOneGrid(radius);
        generateLevelTwoGrid();
        generateLevelThreeGrid();
        generateLevelFourGrid();

        // Hide deeper levels by default
        gameManager.gMStateFunction.DisableHexagons(gameManager.level4Hexagons);
        gameManager.gMStateFunction.DisableHexagons(gameManager.level3Hexagons);
        gameManager.gMStateFunction.DisableHexagons(gameManager.level2Hexagons);
    }

    // ----------------- LEVEL 1 GRID -----------------
    public void generateLevelOneGrid(int radius)
    {
        Debug.Log("Generating Level 1 grid with radius: " + radius);

        InstantiateHex(Vector3.zero, 0, 0, 0, 0); // Center

        for (int r = 1; r <= radius; r++)
        {
            float angleStep = 360f / (6 * r);

            for (int side = 0; side < 6; side++)
            {
                for (int i = 0; i < r; i++)
                {
                    Vector3 hexPos = GetHexPosition(r, side, i);
                    float angle = (side * r + i) * angleStep;
                    InstantiateHex(hexPos, r, side, i, angle); // ✅ pass i here
                }
            }
        }

        PopulateLevelNeighbors(gameManager.level1Hexagons, hexRadius);
    }

    Vector3 GetHexPosition(int ringRadius, int side, int index)
    {
        Vector2 dirA = PrecalculatedAngleDirections[side];
        Vector2 dirB = PrecalculatedAngleDirections[(side + 1) % 6];

        float x = (ringRadius - index) * hexRadius * dirA.x +
                index * hexRadius * dirB.x;
        float y = (ringRadius - index) * hexRadius * dirA.y +
                index * hexRadius * dirB.y;

        return new Vector3(x, y, 0);
    }

    private static readonly Vector2[] PrecalculatedAngleDirections = new Vector2[6]
    {
        new Vector2(Mathf.Cos(0 * Mathf.PI / 3f), Mathf.Sin(0 * Mathf.PI / 3f)),   // 0°
        new Vector2(Mathf.Cos(1 * Mathf.PI / 3f), Mathf.Sin(1 * Mathf.PI / 3f)),   // 60°
        new Vector2(Mathf.Cos(2 * Mathf.PI / 3f), Mathf.Sin(2 * Mathf.PI / 3f)),   // 120°
        new Vector2(Mathf.Cos(3 * Mathf.PI / 3f), Mathf.Sin(3 * Mathf.PI / 3f)),   // 180°
        new Vector2(Mathf.Cos(4 * Mathf.PI / 3f), Mathf.Sin(4 * Mathf.PI / 3f)),   // 240°
        new Vector2(Mathf.Cos(5 * Mathf.PI / 3f), Mathf.Sin(5 * Mathf.PI / 3f))    // 300°
    };

    void InstantiateHex(Vector3 position, int ring, int side, int i, float angle)
    {
        // Create the hex GameObject
        GameObject hex = Instantiate(PrefabLevel1, position, Quaternion.identity);
        hex.name = $"Level1Hex_Ring_{ring}_Angle_{angle:F1}°";

        // Apply subtle color variation
        SpriteRenderer renderer = hex.GetComponent<SpriteRenderer>();
        if (renderer != null)
            renderer.color = ApplySubtleColorVariation(renderer.color);

        // Configure the Level1Hexagon component
        if (hex.TryGetComponent(out Level1Hexagon l1))
        {
            // Initialize basic data
            l1.Initialize(hex.name, ring, angle);
            //l1.biomeType = (ring == 0) ? BiomeType.Plains :
                //(BiomeType)UnityEngine.Random.Range(0, System.Enum.GetValues(typeof(BiomeType)).Length);

            //if (renderer && gameManager?.level1Types != null)
                //renderer.sprite = gameManager.level1Types.GetSprite(l1.biomeType);

            hex.transform.localScale = new Vector3(1f, 1f, 1f);

            // ✅ Assign coordinates
            int posIndex = (ring == 0) ? 0 : (side * ring + i);
            l1.coords[0] = ring;
            l1.coords[1] = posIndex;

            // ✅ Store in list for iteration
            gameManager.level1Hexagons.Add(l1);

            // ✅ Store in dictionary for fast lookup
            gameManager.level1HexLookup[(ring, posIndex)] = l1;
        }
    }

    Color ApplySubtleColorVariation(Color color)
    {
        const float variation = 0f; // currently no variation
        float r = Mathf.Clamp01(color.r + UnityEngine.Random.Range(-variation, variation));
        float g = Mathf.Clamp01(color.g + UnityEngine.Random.Range(-variation, variation));
        float b = Mathf.Clamp01(color.b + UnityEngine.Random.Range(-variation, variation));
        return new Color(r, g, b, color.a);
    }

    // ----------------- MULTI-LEVEL GENERATION -----------------
    public void generateLevelTwoGrid() => GenerateLevelGrid("Level1Hex", pos => ApplyHexTransform(pos), PrefabLevel2, "Level Two");
    public void generateLevelThreeGrid() => GenerateLevelGrid("Level2Hex", pos => ApplyHexTransform(pos), PrefabLevel3, "Level Three");
    public void generateLevelFourGrid() => GenerateLevelGrid("Level3Hex", pos => ApplyHexTransform(pos), PrefabLevel4, "Level Four");

    void GenerateLevelGrid(string hexTag, System.Func<Vector3, Vector3> transformFunc, GameObject prefab, string levelName)
    {
        Debug.Log($"Applying {levelName} Transform to all {hexTag} hexagons.");

        string childPrefix = GetChildLevelPrefix(prefab);

        // Iterate the correct parent list instead of FindGameObjectsWithTag
        // L2 is built on L1 parents, L3 on L2 parents, L4 on L3 parents (as per your callers).
        if (hexTag == "Level1Hex")
        {
            GenerateChildrenForParents(gameManager.level1Hexagons, transformFunc, prefab, childPrefix);
        }
        else if (hexTag == "Level2Hex")
        {
            GenerateChildrenForParents(gameManager.level2Hexagons, transformFunc, prefab, childPrefix);
        }
        else if (hexTag == "Level3Hex")
        {
            GenerateChildrenForParents(gameManager.level3Hexagons, transformFunc, prefab, childPrefix);
        }
        else
        {
            Debug.LogWarning($"Unknown hexTag '{hexTag}'. Expected Level1Hex / Level2Hex / Level3Hex.");
            return;
        }

        // Neighbor population (unchanged)
        if (prefab == PrefabLevel2)
        {
            Debug.Log("PopulateLevelNeighbors2");
            PopulateLevelNeighbors(gameManager.level2Hexagons, hexRadius * 1.0f);
            foreach (var hex in gameManager.level2Hexagons) { ComputeBorders(hex); }
        }
        else if (prefab == PrefabLevel3)
        {
            Debug.Log("PopulateLevelNeighbors3");
            PopulateLevelNeighbors(gameManager.level3Hexagons, hexRadius * 1.0f);
            foreach (var hex in gameManager.level3Hexagons) { ComputeBorders(hex); }
        }
        else if (prefab == PrefabLevel4)
        {
            Debug.Log("PopulateLevelNeighbors4");
            PopulateLevelNeighbors(gameManager.level4Hexagons, hexRadius * 1.0f);
            foreach (var hex in gameManager.level4Hexagons) { ComputeBorders(hex); }
            foreach (var hex in gameManager.level4Hexagons) { ComputeBordersRelativeToLevel2(hex); }
        }
    }

    private void GenerateChildrenForParents<TParent>(
    IEnumerable<TParent> parents,
    Func<Vector3, Vector3> transformFunc,
    GameObject prefab,
    string childPrefix)
    where TParent : MonoBehaviour
    {
        foreach (var parent in parents)
        {
            GameObject parentHex = parent.gameObject;

            // base color from parent sprite
            SpriteRenderer hexRenderer = parentHex.GetComponent<SpriteRenderer>();
            Color baseColor = hexRenderer ? hexRenderer.color : Color.white;

            // mapped center
            Vector3 mappedCenter = transformFunc(parentHex.transform.position);
            string parentId = ExtractParentLocalId(parentHex.name);

            // center child
            string centerName = $"{childPrefix}_{parentId}_Center";
            GameObject centerHex = InstantiateLevelHex(mappedCenter, centerName, baseColor, prefab, parentHex);
            centerHex.transform.SetParent(parentHex.transform, true); // keep world position

            // 6 side children
            for (int side = 0; side < 6; side++)
            {
                Vector3 offset = GetHexPosition(1, side, 0);
                string childName = $"{childPrefix}_{parentId}_Side_{side}";
                GameObject childHex = InstantiateLevelHex(mappedCenter + offset, childName, baseColor, prefab, parentHex);
                childHex.transform.SetParent(parentHex.transform, true); // keep world position
            }
        }
    }

    

    string GetChildLevelPrefix(GameObject prefab)
    {
        if (prefab.TryGetComponent<Level2Hexagon>(out _)) return "Level2Hex";
        if (prefab.TryGetComponent<Level3Hexagon>(out _)) return "Level3Hex";
        if (prefab.TryGetComponent<Level4Hexagon>(out _)) return "Level4Hex";
        if (prefab.TryGetComponent<Level1Hexagon>(out _)) return "Level1Hex";
        return "Hex";
    }

    string ExtractParentLocalId(string parentName)
    {
        int i = parentName.IndexOf("Hex_");
        if (i >= 0 && i + 4 < parentName.Length) return parentName.Substring(i + 4);

        int u = parentName.IndexOf('_');
        return (u >= 0 && u + 1 < parentName.Length) ? parentName.Substring(u + 1) : parentName;
    }

    GameObject InstantiateLevelHex(Vector3 position, string name, Color color, GameObject prefab, GameObject parentHex)
    {
        float zOffset = prefab.TryGetComponent<Level4Hexagon>(out _) ? -3f :
                        prefab.TryGetComponent<Level3Hexagon>(out _) ? -2f :
                        prefab.TryGetComponent<Level2Hexagon>(out _) ? -1f : 0f;

        Vector3 adjustedPos = new Vector3(position.x, position.y, position.z + zOffset);
        GameObject hex = Instantiate(prefab, adjustedPos, Quaternion.identity);
        hex.name = name;

        SpriteRenderer renderer = hex.GetComponent<SpriteRenderer>();
        if (renderer) renderer.color = color;

        // Handle initialization per level
        if (hex.TryGetComponent(out Level1Hexagon l1))
        {
            InitLevel1(hex, renderer, l1);
            gameManager.level1Hexagons.Add(l1);
        }
        else if (hex.TryGetComponent(out Level2Hexagon l2))
        {
            InitLevel2(hex, renderer, l2, parentHex);
            gameManager.level2Hexagons.Add(l2);
            gameManager.level2HexLookup[(l2.coords[0]!.Value, l2.coords[1]!.Value, l2.coords[2]!.Value)] = l2;
        }
        else if (hex.TryGetComponent(out Level3Hexagon l3))
        {
            InitLevel3(hex, l3, parentHex);
            gameManager.level3Hexagons.Add(l3);
            gameManager.level3HexLookup[(l3.coords[0]!.Value, l3.coords[1]!.Value, l3.coords[2]!.Value, l3.coords[3]!.Value)] = l3;
        }
        else if (hex.TryGetComponent(out Level4Hexagon l4))
        {
            InitLevel4(hex, l4, parentHex, adjustedPos);
            gameManager.level4Hexagons.Add(l4);
            gameManager.level4HexLookup[(l4.coords[0]!.Value, l4.coords[1]!.Value, l4.coords[2]!.Value, l4.coords[3]!.Value, l4.coords[4]!.Value)] = l4;
        }

        return hex;
    }

    void InitLevel1(GameObject hex, SpriteRenderer renderer, Level1Hexagon l1)
    {
        //l1.biomeType = (BiomeType)UnityEngine.Random.Range(0, System.Enum.GetValues(typeof(BiomeType)).Length);
        //if (renderer) renderer.sprite = gameManager.level1Types.GetSprite(l1.biomeType);
        hex.transform.localScale = new Vector3(1f, 1f, 1f);
    }

    void InitLevel2(GameObject hex, SpriteRenderer renderer, Level2Hexagon l2, GameObject parent)
    {
        Level1Hexagon p1 = parent.GetComponent<Level1Hexagon>();
        l2.Initialize(hex.name, p1);
        p1.level2Children.Add(l2);

        //if (renderer) renderer.sprite = gameManager.level2Types.GetSprite(p1.biomeType, l2.subBiomeType);
        hex.transform.localScale = new Vector3(1f, 1f, 1f);

        // ✅ coords: [ring, L1pos, L2pos, null, null]
        l2.coords[0] = p1.coords[0];       // ring
        l2.coords[1] = p1.coords[1];       // level-1 position on that ring
        l2.coords[2] = GetChildIndex(hex.name); // 0=center, 1..6 = sides

    }

    void InitLevel3(GameObject hex, Level3Hexagon l3, GameObject parent)
    {
        Level2Hexagon p2 = parent.GetComponent<Level2Hexagon>();

        l3.Initialize(hex.name,  p2, p2.parentHex);
        p2.AddLevel3Child(l3);

        // ✅ coords: [ring, L1pos, L2pos, L3pos, null]
        l3.coords[0] = p2.coords[0];       // ring
        l3.coords[1] = p2.coords[1];       // L1 pos
        l3.coords[2] = p2.coords[2];       // L2 pos
        l3.coords[3] = GetChildIndex(hex.name); // L3 pos (0=center, 1..6)
    }

    void InitLevel4(GameObject hex, Level4Hexagon l4, GameObject parent, Vector3 pos)
    {
        Level3Hexagon p3 = parent.GetComponent<Level3Hexagon>();
        l4.Initialize(hex.name, p3, p3.parentHex, p3.grandparentHex);
        l4.SetCoordinates(pos);

       // ✅ coords: [ring, L1pos, L2pos, L3pos, L4position]
        l4.coords[0] = p3.coords[0];
        l4.coords[1] = p3.coords[1];
        l4.coords[2] = p3.coords[2];
        l4.coords[3] = p3.coords[3];
        l4.coords[4] = GetChildIndex(hex.name);

        p3.level4Children.Add(l4);
        hex.transform.localScale = new Vector3(1f, 1f, 1f);

    }

    private int GetChildIndex(string name)
    {
        // 1) Centers must win before we look for any "_Side_" in the parentId
        if (name.EndsWith("_Center", StringComparison.Ordinal))
            return 0;

        // 2) Only parse the trailing child's own "_Side_{n}"
        int lastSide = name.LastIndexOf("_Side_", StringComparison.Ordinal);
        if (lastSide >= 0)
        {
            int start = lastSide + 6;
            int next = name.IndexOf('_', start);
            string num = (next == -1) ? name.Substring(start) : name.Substring(start, next - start);
            if (int.TryParse(num, out int side))
                return side + 1; // 1..6
        }

        Debug.LogWarning($"GetChildIndex failed to parse: {name}");
        return -1;
    }

    // ----------------- UTILS -----------------
    Vector3 ApplyHexTransform(Vector3 pos, float radiusMult = 5.29f, float angleDeg = 19.11f)
    {
        float r = Mathf.Sqrt(pos.x * pos.x + pos.y * pos.y);
        float theta = Mathf.Atan2(pos.y, pos.x);

        float newR = (r * radiusMult) / 2f;
        float newTheta = theta + Mathf.Deg2Rad * angleDeg;

        return new Vector3(newR * Mathf.Cos(newTheta), newR * Mathf.Sin(newTheta), pos.z);
    }

    string GetRandomLandType(BiomeType biome, SubBiomeType subBiome)
    {
        List<string> options = new List<string>();
        switch (biome)
        {
            case BiomeType.Mountain: options.AddRange(new[] { "Mountain", "Highland" }); break;
            case BiomeType.Plains: options.AddRange(subBiome == SubBiomeType.High ? new[] { "Hill", "Land" } : new[] { "Land" }); break;
            case BiomeType.Desert: options.AddRange(subBiome == SubBiomeType.High ? new[] { "Dunes", "Sand" } : new[] { "Sand" }); break;
            case BiomeType.Water: options.AddRange(subBiome == SubBiomeType.High ? new[] { "DeepWater", "Water" } : new[] { "Water", "ShallowWater" }); break;
        }
        return options[UnityEngine.Random.Range(0, options.Count)];
    }

    public void PopulateLevelNeighbors<T>(List<T> hexList, float neighborDistance, float tolerance = 0.1f)
        where T : MonoBehaviour, HexGrid.IHex<T>
    {
        int count = hexList.Count;

        // Cache positions on main thread
        Vector3[] positions = new Vector3[count];
        for (int i = 0; i < count; i++)
            positions[i] = hexList[i].transform.position;

        // Thread-safe buffer for results
        var neighborResults = new HexNeighbors<T>[count];

        // Parallelize: each hex builds its own neighbor list
        Parallel.For(0, count, i =>
        {
            Vector3 posA = positions[i];
            var neighborsA = new HexNeighbors<T>();

            for (int j = 0; j < count; j++)
            {
                if (i == j) continue;

                Vector3 diff = positions[j] - posA;
                float dist = diff.magnitude;

                if (Mathf.Abs(dist - neighborDistance) < tolerance)
                {
                    float angleAB = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
                    angleAB = (angleAB + 360f) % 360f;

                    AssignNeighbor(ref neighborsA, hexList[j], angleAB);
                }
            }

            neighborResults[i] = neighborsA;
        });

        // Apply results back on main thread
        for (int i = 0; i < count; i++)
            hexList[i].neighbors = neighborResults[i];
    }

    private void AssignNeighbor<T>(ref HexNeighbors<T> n, T neighbor, float angle)
        where T : MonoBehaviour, HexGrid.IHex<T>
    {
        if (angle >= 30 && angle < 90)       n.NorthEast = neighbor;
        else if (angle >= 330 || angle < 30) n.East      = neighbor;
        else if (angle >= 270 && angle < 330)n.SouthEast = neighbor;
        else if (angle >= 210 && angle < 270)n.SouthWest = neighbor;
        else if (angle >= 150 && angle < 210)n.West      = neighbor;
        else if (angle >= 90 && angle < 150) n.NorthWest = neighbor;
    }
    void ComputeBorders(Level2Hexagon hex)
    {
        BorderUtils.ComputeBorders<Level2Hexagon, Level1Hexagon>(
            hex,
            h => h.neighbors,
            h => h.precomputedBorders,
            h => h.parentHex,
            p => p.borderLevel2Hexes
        );
    }

    void ComputeBorders(Level3Hexagon hex)
    {
        BorderUtils.ComputeBorders<Level3Hexagon, Level1Hexagon>(
            hex,
            h => h.neighbors,
            h => h.precomputedBorders,
            h => h.grandparentHex,
            p => p.borderLevel3Hexes
        );
    }

    void ComputeBorders(Level4Hexagon hex)
    {
        BorderUtils.ComputeBorders<Level4Hexagon, Level1Hexagon>(
            hex,
            h => h.neighbors,
            h => h.precomputedBorders,
            h => h.greatGrandParentHex,
            p => p.borderLevel4Hexes
        );
    }

    void ComputeBordersRelativeToLevel2(Level4Hexagon hex)
    {
        BorderUtils.ComputeBorders<Level4Hexagon, Level2Hexagon>(
            hex,
            h => h.neighbors,
            h => h.precomputedBorders,
            h => h.grandparentHex,
            p => p.borderLevel4Hexes
        );
    }
}