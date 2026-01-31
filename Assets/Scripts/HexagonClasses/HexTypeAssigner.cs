using UnityEngine;
using System.Collections.Generic;
using System.Linq;

[System.Serializable]
public class BiomeSpriteConfig
{
    public CreateHexagonMap.BiomeType biome;
    public Sprite sprite;
    public float spriteScale = 1f;
}

[System.Serializable]
public class Level2BiomeAltitudeSpriteConfig
{
    public CreateHexagonMap.BiomeType biome;
    public LandTypeConfig.AltitudeGroup altitude;
    public Sprite sprite;
    public float spriteScale = 1f;
}

[System.Serializable]
public class HighLowSpriteConfig
{
    public LandTypeConfig.HighLowGroup highLow;
    public Sprite sprite;
    public float spriteScale = 1f;
}

public class HexTypeAssigner : MonoBehaviour
{
    [Header("Configs")]
    public List<LandTypeConfig> landTypeConfigs = new List<LandTypeConfig>();

    [Header("Level 1 Visuals (Biome)")]
    public List<BiomeSpriteConfig> level1BiomeSprites = new List<BiomeSpriteConfig>();

    public List<Level2BiomeAltitudeSpriteConfig> level2BiomeAltitudeSprites
        = new List<Level2BiomeAltitudeSpriteConfig>();

    [Header("Level 3 Visuals (High/Low)")]
    public List<HighLowSpriteConfig> level3HighLowSprites = new List<HighLowSpriteConfig>();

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
    //private void AssignLevel1Biomes()
    //{
    //    foreach (var l1 in gameManager.level1Hexagons)
    //    {
    //        // Random biome assignment (can later be rule-based)
    //        l1.biome = (CreateHexagonMap.BiomeType)Random.Range(
    //            0, System.Enum.GetValues(typeof(CreateHexagonMap.BiomeType)).Length
    //        );
    //    }
    //}

    //// ---------------- LEVEL 2 ----------------
    //private void AssignLevel2Altitudes()
    //{
    //    foreach (var l2 in gameManager.level2Hexagons)
    //    {
    //        l2.altitude = (LandTypeConfig.AltitudeGroup)Random.Range(0, 3); // Low, Middle, High
    //    }
    //}

    //// ---------------- LEVEL 3 ----------------
    //private void AssignLevel3HighLow()
    //{
    //    foreach (var l3 in gameManager.level3Hexagons)
    //    {
    //        l3.highLow = (LandTypeConfig.HighLowGroup)Random.Range(0, 2); // Low, High
    //    }
    //}

    private void AssignLevel1Biomes()
    {
        foreach (var l1 in gameManager.level1Hexagons)
        {
            // Random biome assignment (can later be rule-based)
            l1.biome = (CreateHexagonMap.BiomeType)Random.Range(
                0, System.Enum.GetValues(typeof(CreateHexagonMap.BiomeType)).Length
            );

            // Find the matching sprite config
            var visual = level1BiomeSprites.FirstOrDefault(b => b.biome == l1.biome);
            if (visual != null && visual.sprite != null)
            {
                l1.ApplyBiomeSprite(visual.sprite, visual.spriteScale);
            }
            else
            {
                // optional: clear or leave default
                // if (l1.spriteRenderer != null) l1.spriteRenderer.sprite = null;
            }
        }
    }

    private void AssignLevel2Altitudes()
    {
        foreach (var l2 in gameManager.level2Hexagons)
        {
            // 1) Assign random altitude
            l2.altitude = (LandTypeConfig.AltitudeGroup)Random.Range(0, 3);

            // 2) Get the biome from the parent Level1
            var biome = l2.parentHex != null ? l2.parentHex.biome : CreateHexagonMap.BiomeType.Plains;

            // 3) Look up (Biome + Altitude)
            var config = level2BiomeAltitudeSprites.FirstOrDefault(c =>
                c.biome == biome &&
                c.altitude == l2.altitude);

            // 4) Apply sprite
            if (config != null && config.sprite != null)
            {
                l2.ApplyAltitudeSprite(config.sprite, config.spriteScale);
            }
            else
            {
                Debug.LogWarning($"⚠️ No Level2 sprite mapping for {biome}/{l2.altitude}");
            }
        }
    }

    private void AssignLevel3HighLow()
    {
        foreach (var l3 in gameManager.level3Hexagons)
        {
            // Keep your existing random High/Low assignment
            l3.highLow = (LandTypeConfig.HighLowGroup)Random.Range(0, 2);

            // NEW: Apply parent Level2 sprite
            l3.CopySpriteFromParent();
        }
    }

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