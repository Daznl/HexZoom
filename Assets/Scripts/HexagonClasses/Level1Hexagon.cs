using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using HexGrid;

public class Level1Hexagon : MonoBehaviour, IHex<Level1Hexagon>
{
    public int regionID;
    
    public List<Level2Hexagon> borderLevel2Hexes = new List<Level2Hexagon>();
    public List<Level3Hexagon> borderLevel3Hexes = new List<Level3Hexagon>();
    public List<Level4Hexagon> borderLevel4Hexes = new List<Level4Hexagon>();
    public string hexID;  

    [SerializeField]
    private HexNeighbors<Level1Hexagon> _neighbors;
    public HexNeighbors<Level1Hexagon> neighbors
    {
        get => _neighbors;
        set => _neighbors = value;
    }
    public int?[] coords = new int?[5];
    public Vector3 axialCoords;
    public float angle;
    public int ring;        // Ring value (distance from the center)
    public List<Level2Hexagon> level2Children = new List<Level2Hexagon>();   // List of Level 2 children

    public CreateHexagonMap.BiomeType biome;

    public SpriteRenderer spriteRenderer;

    private void Awake()
    {
        // IMPORTANT: we now look in children
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        if (spriteRenderer == null)
        {
            Debug.LogWarning($"{name} has no SpriteRenderer in children.");
        }
    }
    public void Initialize(string id, int ringValue, float angleValue)
    {
        hexID = id;
        ring = ringValue;
        angle = angleValue;
    }

    public void SetCoordinates(Vector3 coords)
    {
        this.axialCoords = coords;
    }

    // Add a Level 2 child to the list and aggregate its production rate
    public void AddLevel2Child(Level2Hexagon child)
    {
        level2Children.Add(child);
    }

    public void ApplyBiomeSprite(Sprite sprite, float scale = 1f)
    {
        if (spriteRenderer == null) return;

        spriteRenderer.sprite = sprite;
        spriteRenderer.transform.localScale = Vector3.one * scale;
    }

    // Update the total production rate when a Level 2 hexagon reports a change

}