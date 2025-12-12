using System.Collections.Generic;
using UnityEngine;

public class Level3HexagonBorder : MonoBehaviour
{
    [Header("Sprites")]
    public Sprite singleEdgeBorderSprite;   // one universal edge sprite

    [Header("Visuals")]
    private float borderScale = 0.5f; 
    [SerializeField] private int sortingOrder = 10;

    private Level3Hexagon hex;
    private readonly List<GameObject> activeBorders = new();

    private void Start()
    {
        hex = GetComponent<Level3Hexagon>();
    }

    private void OnMouseEnter()
    {
        if (hex == null || hex.grandparentHex == null) return;

        foreach (var borderHex in hex.grandparentHex.borderLevel3Hexes)
        {
            var comp = borderHex.GetComponent<Level3HexagonBorder>();
            if (comp != null) comp.ShowBordersForThisHex();
        }
    }

    private void OnMouseExit()
    {
        if (hex == null || hex.grandparentHex == null) return;

        foreach (var borderHex in hex.grandparentHex.borderLevel3Hexes)
        {
            var comp = borderHex.GetComponent<Level3HexagonBorder>();
            if (comp != null) comp.HideBordersForThisHex();
        }
    }

    // ----- Per-hex API -----

    public void ShowBordersForThisHex()
    {
        if (hex == null || hex.precomputedBorders.Count == 0) return;
        if (activeBorders.Count > 0) return; // already active

        foreach (var dir in hex.precomputedBorders)
        {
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
        GameObject borderObj = new GameObject("BorderSprite");
        borderObj.transform.SetParent(transform, false);
        borderObj.transform.localPosition = Vector3.zero;

        float angle = dir switch
        {
            HexDirection.E  => 0f,
            HexDirection.NE => 60f,
            HexDirection.NW => 120f,
            HexDirection.W  => 180f,
            HexDirection.SW => 240f,
            HexDirection.SE => 300f,
            _ => 0f
        };
        borderObj.transform.localRotation = Quaternion.Euler(0, 0, angle);
        borderObj.transform.localScale = transform.localScale * borderScale;

        SpriteRenderer sr = borderObj.AddComponent<SpriteRenderer>();
        sr.sortingOrder = sortingOrder;
        sr.sprite = singleEdgeBorderSprite;

        activeBorders.Add(borderObj);
    }
}
