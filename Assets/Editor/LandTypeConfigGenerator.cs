using UnityEngine;
using UnityEditor;
using System.IO;

public class LandTypeConfigGenerator
{
    [MenuItem("Tools/HexMap/Generate LandTypeConfigs")]
    public static void GenerateLandTypeConfigs()
    {
        string folderPath = "Assets/HexMap/LandTypeConfigs";
        if (!Directory.Exists(folderPath))
        {
            Directory.CreateDirectory(folderPath);
        }

        foreach (CreateHexagonMap.BiomeType biome in System.Enum.GetValues(typeof(CreateHexagonMap.BiomeType)))
        {
            foreach (LandTypeConfig.AltitudeGroup altitude in System.Enum.GetValues(typeof(LandTypeConfig.AltitudeGroup)))
            {
                foreach (LandTypeConfig.HighLowGroup highLow in System.Enum.GetValues(typeof(LandTypeConfig.HighLowGroup)))
                {
                    // Create new config
                    LandTypeConfig config = ScriptableObject.CreateInstance<LandTypeConfig>();
                    config.biome = biome;
                    config.altitude = altitude;
                    config.highLow = highLow;

                    // File name: Biome_Altitude_HighLow.asset
                    string assetName = $"{biome}_{altitude}_{highLow}.asset";
                    string fullPath = Path.Combine(folderPath, assetName);

                    // Save asset
                    AssetDatabase.CreateAsset(config, fullPath);
                }
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("Generated all LandTypeConfig assets!");
    }
}