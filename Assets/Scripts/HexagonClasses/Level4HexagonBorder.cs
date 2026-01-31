using System.Collections.Generic;
using UnityEngine;


public class Level4HexagonBorder : MonoBehaviour
{
    [Header("Sprites")]
    public Sprite singleEdgeBorderSprite;   // ← one universal sprite

    [Header("Visuals")]
    private float borderScale = 2.5f;
    [SerializeField] private int sortingOrder = 10;

    private Level4Hexagon hex;
    private readonly List<GameObject> activeBorders = new List<GameObject>();

    private void Start()
    {
        hex = GetComponent<Level4Hexagon>();
    }

    private void OnMouseEnter()
    {
        Debug.Log($"{gameObject.name} -> OnMouseEnter triggered");

        if (hex == null)
        {
            Debug.LogWarning($"{gameObject.name} has no hex reference!");
            return;
        }

        if (hex.greatGrandParentHex == null)
        {
            Debug.LogWarning($"{gameObject.name} has no greatGrandParentHex!");
            return;
        }

        Debug.Log($"{gameObject.name} greatGrandParentHex = {hex.greatGrandParentHex.name}, border count = {hex.greatGrandParentHex.borderLevel4Hexes.Count}");

        foreach (var borderHex in hex.greatGrandParentHex.borderLevel4Hexes)
        {
            Debug.Log($"Iterating borderHex {borderHex.name}");
            var comp = borderHex.GetComponent<Level4HexagonBorder>();
            if (comp != null)
            {
                //Debug.Log($"Calling ShowBordersForThisHex() on {borderHex.name}");
                comp.ShowBordersForThisHex();
            }
            else
            {
                Debug.LogWarning($"{borderHex.name} has no Level4HexagonBorder component!");
            }
        }
    }

    private void OnMouseExit()
    {
        if (hex == null || hex.greatGrandParentHex == null) return;

        foreach (var borderHex in hex.greatGrandParentHex.borderLevel4Hexes)
        {
            var comp = borderHex.GetComponent<Level4HexagonBorder>();
            if (comp != null) comp.HideBordersForThisHex();
        }
    }

    // ----- Per-hex API -----

    public void ShowBordersForThisHex()
{
    // if (hex == null)
    // {
    //     Debug.LogWarning($"{gameObject.name} has no hex reference in ShowBordersForThisHex!");
    //     return;
    // }

    // if (hex.precomputedBorders == null || hex.precomputedBorders.Count == 0)
    // {
    //     Debug.LogWarning($"{gameObject.name} has no precomputed borders to show.");
    //     return;
    // }

    // if (activeBorders.Count > 0)
    // {
    //     Debug.Log($"{gameObject.name} already has {activeBorders.Count} active borders, skipping re-add.");
    //     return; // already active
    // }

    // Debug.Log($"{gameObject.name} will create {hex.precomputedBorders.Count} borders...");

    foreach (var dir in hex.precomputedBorders)
    {
        //Debug.Log($"{gameObject.name} adding border in direction: {dir}");
        AddBorderSprite(dir);
    }
}

    public void HideBordersForThisHex()
    {
        foreach (var go in activeBorders)
            Destroy(go);
        activeBorders.Clear();
    }

    // ----- Spawn one sprite per exposed edge -----

    private void AddBorderSprite(HexDirection dir)
    {
        if (hex == null)
            return;

        GameObject borderObj = new GameObject("BorderSprite");

        Transform parent = (hex.spriteRenderer != null)
            ? hex.spriteRenderer.transform
            : transform;

        borderObj.transform.SetParent(parent, false);

        // Slightly forward on Z relative to the sprite
        borderObj.transform.localPosition = new Vector3(0f, 0f, -0.01f);

        float angle = dir switch
        {
            HexDirection.E => 0f,
            HexDirection.NE => 60f,
            HexDirection.NW => 120f,
            HexDirection.W => 180f,
            HexDirection.SW => 240f,
            HexDirection.SE => 300f,
            _ => 0f
        };
        borderObj.transform.localRotation = Quaternion.Euler(0, 0, angle);

        Vector3 baseScale = (hex.spriteRenderer != null)
            ? hex.spriteRenderer.transform.localScale
            : Vector3.one;

        borderObj.transform.localScale = baseScale * borderScale;

        SpriteRenderer sr = borderObj.AddComponent<SpriteRenderer>();
        sr.sprite = singleEdgeBorderSprite;
        sr.sortingOrder = Mathf.Max(sortingOrder, 1000);

        activeBorders.Add(borderObj);
    }
}
