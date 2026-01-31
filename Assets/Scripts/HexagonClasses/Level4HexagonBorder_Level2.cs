using System.Collections.Generic;
using UnityEngine;

public class Level4HexagonBorder_Level2 : MonoBehaviour
{
    [Header("Sprites")]
    public Sprite singleEdgeBorderSprite;   // single edge sprite

    [Header("Visuals")]
    private float borderScale = 2.5f;
    [SerializeField] private int sortingOrder = 15;

    private Level4Hexagon hex;
    private readonly List<GameObject> activeBorders = new();

    private void Start()
    {
        hex = GetComponent<Level4Hexagon>();
    }

    private void OnMouseEnter()
    {
        if (hex == null || hex.grandparentHex == null) return;

        foreach (var borderHex in hex.grandparentHex.borderLevel4Hexes)
        {
            var comp = borderHex.GetComponent<Level4HexagonBorder_Level2>();
            if (comp != null) comp.ShowBordersForThisHex();
        }
    }

    private void OnMouseExit()
    {
        if (hex == null || hex.grandparentHex == null) return;

        foreach (var borderHex in hex.grandparentHex.borderLevel4Hexes)
        {
            var comp = borderHex.GetComponent<Level4HexagonBorder_Level2>();
            if (comp != null) comp.HideBordersForThisHex();
        }
    }

    // ----- Per-hex API -----

    public void ShowBordersForThisHex()
    {
        if (hex == null || hex.precomputedBorders.Count == 0) return;
        if (activeBorders.Count > 0) return; // already shown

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
        if (hex == null)
            return;

        GameObject borderObj = new GameObject("BorderSprite_Level2");

        Transform parent = (hex.spriteRenderer != null)
            ? hex.spriteRenderer.transform
            : transform;

        borderObj.transform.SetParent(parent, false);
        borderObj.transform.localPosition = Vector3.zero;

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
        sr.sortingOrder = sortingOrder;
        sr.sprite = singleEdgeBorderSprite;

        activeBorders.Add(borderObj);
    }
}
