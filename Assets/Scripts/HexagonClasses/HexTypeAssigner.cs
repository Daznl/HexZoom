using UnityEngine;
using System.Collections.Generic;
using System.Linq;

public class HexTypeAssigner : MonoBehaviour
{
    [Header("Configs")]
    public List<LandTypeConfig> landTypeConfigs = new List<LandTypeConfig>();

    private GameManager gameManager;

    void Awake()
    {
        gameManager = FindObjectOfType<GameManager>();
    }

    /// <summary>
    /// Call this after CreateHexagonMap.GenerateHexagonMap()
    /// </summary>
    public void AssignHexTypes()
    {
        AssignLevel1Biomes();
        AssignLevel2Altitudes();
        AssignLevel3HighLow();
        AssignLevel4LandTypes();
    }

    // ---------------- LEVEL 1 ----------------
    private void AssignLevel1Biomes()
    {
        foreach (var l1 in gameManager.level1Hexagons)
        {
            // Random biome assignment (can later be rule-based)
            l1.biome = (CreateHexagonMap.BiomeType)Random.Range(
                0, System.Enum.GetValues(typeof(CreateHexagonMap.BiomeType)).Length
            );
        }
    }

    // ---------------- LEVEL 2 ----------------
    private void AssignLevel2Altitudes()
    {
        foreach (var l2 in gameManager.level2Hexagons)
        {
            l2.altitude = (LandTypeConfig.AltitudeGroup)Random.Range(0, 3); // Low, Middle, High
        }
    }

    // ---------------- LEVEL 3 ----------------
    private void AssignLevel3HighLow()
    {
        foreach (var l3 in gameManager.level3Hexagons)
        {
            l3.highLow = (LandTypeConfig.HighLowGroup)Random.Range(0, 2); // Low, High
        }
    }

    // ---------------- LEVEL 4 ----------------
    private void AssignLevel4LandTypes()
{
    foreach (var l4 in gameManager.level4Hexagons)
    {
        var l3 = l4.parentHex;
        var l2 = l3.parentHex;
        var l1 = l2.parentHex;

        // Find matching config
        var config = landTypeConfigs.FirstOrDefault(c =>
            c.biome == l1.biome &&
            c.altitude == l2.altitude &&
            c.highLow == l3.highLow);

        // Roll weighted random outcome
        if (config != null)
        {
            var chosenType = config.GetRandomLandType();
            //Debug.Log($"{l1.biome}/{l2.altitude}/{l3.highLow} → {chosenType?.name ?? "NULL"}");

            l4.ApplyLandType(chosenType);
        }
        else
        {
            //Debug.LogWarning($"No config for {l1.biome}/{l2.altitude}/{l3.highLow}");
            l4.landType = null;
        }
    }
}
}