using UnityEngine;
using System.Collections.Generic;

[CreateAssetMenu(fileName = "LandTypeConfig", menuName = "HexMap/LandTypeConfig", order = 1)]
public class LandTypeConfig : ScriptableObject
{
    [System.Serializable]
    public class WeightedLandType
    {
        public Level4LandType landType;   // Drag & drop from your list of sprites/prefabs
        [Range(0, 100)] public int weight; // Percentage weight
    }

    [Header("Conditions")]
    public CreateHexagonMap.BiomeType biome;          // e.g., Land, Sand, Mountain
    public AltitudeGroup altitude;                    // Low, Middle, High
    public HighLowGroup highLow;                      // Low, High

    [Header("Possible Level 4 Outcomes")]
    public List<WeightedLandType> possibleLandTypes = new List<WeightedLandType>();

    public Level4LandType GetRandomLandType()
    {
        int totalWeight = 0;
        foreach (var lt in possibleLandTypes) totalWeight += lt.weight;

        int roll = Random.Range(0, totalWeight);
        int cumulative = 0;

        foreach (var lt in possibleLandTypes)
        {
            cumulative += lt.weight;
            if (roll < cumulative) return lt.landType;
        }

        return possibleLandTypes.Count > 0 ? possibleLandTypes[0].landType : null;
    }

    public enum AltitudeGroup { Low, Middle, High }
    public enum HighLowGroup { Low, High }
}
