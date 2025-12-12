using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using HexGrid;

public class Level4Hexagon : MonoBehaviour, IHex<Level4Hexagon>
{
    public string hexID;

    public List<HexDirection> precomputedBorders = new List<HexDirection>();

    [SerializeField]
    private HexNeighbors<Level4Hexagon> _neighbors;

    public HexNeighbors<Level4Hexagon> neighbors
    {
        get => _neighbors;
        set => _neighbors = value;
    }

    public int?[] coords = new int?[5];
    public Vector3 axialCoords;

    public Level3Hexagon parentHex;      // Parent reference
    public Level2Hexagon grandparentHex; // Grandparent reference
    public Level1Hexagon greatGrandParentHex; // Great-grandparent reference
    public int greatGrandparentRegionID;
    public SpriteRenderer spriteRenderer;

    public Level4LandType landType;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();

        if (spriteRenderer == null)
        {
            Debug.LogWarning($"{name} has no SpriteRenderer on the root object. Did you mean to use GetComponentInChildren<SpriteRenderer>()?");
        }
        else
        {
            //Debug.Log($"{name} successfully found SpriteRenderer: {spriteRenderer}");
        }
    }

    public void Initialize(string id, Level3Hexagon parent, Level2Hexagon grandparent, Level1Hexagon greatGrandparent)
    {
        hexID = id;
        parentHex = parent;
        grandparentHex = grandparent;
        greatGrandParentHex = greatGrandparent;
    }

    public void SetCoordinates(Vector3 coords)
    {
        axialCoords = coords;
    }

    public void ApplyLandType(Level4LandType chosenType)
    {
        landType = chosenType;

        if (spriteRenderer != null)
        {
            if (chosenType != null && chosenType.sprite != null)
            {
                spriteRenderer.sprite = chosenType.sprite;
                transform.localScale = Vector3.one * chosenType.spriteScale;
            }
            else
            {
                spriteRenderer.sprite = null; // clear if no type
            }
        }
    }

}
