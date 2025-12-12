using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using HexGrid;

public class Level2Hexagon : MonoBehaviour, IHex<Level2Hexagon>
{
    public string hexID;   // Unique identifier (e.g., Ring_X_Angle_Y)

    [SerializeField]
    private HexNeighbors<Level2Hexagon> _neighbors;
    public List<HexDirection> precomputedBorders = new List<HexDirection>();

    public List<Level4Hexagon> borderLevel4Hexes = new List<Level4Hexagon>();

    public HexNeighbors<Level2Hexagon> neighbors
    {
        get => _neighbors;
        set => _neighbors = value;
    }

    public int?[] coords = new int?[5];
    public Vector3 axialCoords;  // Store the hexagon coordinates
    public Level1Hexagon parentHex;   // Reference to Level 1 parent hex
    public int parentRegionID;
    public List<Level3Hexagon> level3Children = new List<Level3Hexagon>();   // List of Level 3 children

    public LandTypeConfig.AltitudeGroup altitude;
    public void Initialize(string id, Level1Hexagon parent)
    {
        hexID = id;
        parentHex = parent;
    }

    public void SetCoordinates(Vector3 coords)
    {
        this.axialCoords = coords;
    }

    // Add a Level 3 child and set up event listener
    public void AddLevel3Child(Level3Hexagon child)
    {
        level3Children.Add(child);

    }
}
