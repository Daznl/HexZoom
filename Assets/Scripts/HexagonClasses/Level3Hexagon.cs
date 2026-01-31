using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.Linq;
using HexGrid;

public class Level3Hexagon : MonoBehaviour, IHex<Level3Hexagon>
{
    private UIManager uiManager;

    [SerializeField]
    private HexNeighbors<Level3Hexagon> _neighbors;

    public HexNeighbors<Level3Hexagon> neighbors
    {
        get => _neighbors;
        set => _neighbors = value;
    }

    public List<HexDirection> precomputedBorders = new List<HexDirection>();
    public int?[] coords = new int?[5];
    //public Level3HexagonType landType;
    //public string currentLandType;
    public string hexID;   // Unique identifier (e.g., Ring_X_Angle_Y)
    public List<Level4Hexagon> level4Children = new List<Level4Hexagon>();

    public Vector3 axialCoords;
    public Level2Hexagon parentHex;   // Reference to Level 2 parent hex
    public Level1Hexagon grandparentHex;   // Reference to Level 1 grandparent hex
    public int grandparentRegionID;
    public SpriteRenderer spriteRenderer;  // Reference to SpriteRenderer component

    public LandTypeConfig.HighLowGroup highLow;

    private void Awake()
    {
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        if (spriteRenderer == null)
        {
            Debug.LogWarning($"{name} has no SpriteRenderer in children.");
        }

        // Get UIManager through GameManager
        GameManager gameManager = FindObjectOfType<GameManager>();
        if (gameManager != null)
        {
            uiManager = gameManager.GetComponent<UIManager>();
        }
    }

    public void Initialize(string id, Level2Hexagon parent, Level1Hexagon grandparent)
    {
        hexID = id;
        parentHex = parent;
        grandparentHex = grandparent;
    }

    public void CopySpriteFromParent()
    {
        if (parentHex == null || parentHex.spriteRenderer == null || spriteRenderer == null)
            return;

        spriteRenderer.sprite = parentHex.spriteRenderer.sprite;
        spriteRenderer.transform.localScale = parentHex.spriteRenderer.transform.localScale;
    }
}
