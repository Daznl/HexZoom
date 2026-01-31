using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public class HexSiblingHighlight : MonoBehaviour
{
    [SerializeField] private Color highlightColor = new Color(0.5f, 0.5f, 1f, 1f); // light blue tint
    [SerializeField] private float highlightIntensity = 0.5f; // 0 = no change, 1 = full blue

    private List<SpriteRenderer> siblingRenderers = new();
    private Dictionary<SpriteRenderer, Color> originalColors = new();

    private void Start()
    {
        // We assume this script is on the HEX ROOT (LevelNHexagon)
        // and that its parent is the container for all hexes of that level.
        Transform parent = transform.parent;
        if (parent == null)
        {
            Debug.LogWarning($"{name}: HexSiblingHighlight has no parent; can't find siblings.");
            return;
        }

        // For each sibling hex (including ourselves), grab the *child* SpriteRenderer (in 'Visuals' etc.)
        foreach (Transform sibling in parent)
        {
            // ?? Look for SpriteRenderer anywhere under the sibling hex
            var sr = sibling.GetComponentInChildren<SpriteRenderer>();
            if (sr != null)
            {
                siblingRenderers.Add(sr);
                if (!originalColors.ContainsKey(sr))
                    originalColors[sr] = sr.color;
            }
        }
    }

    private void OnMouseEnter()
    {
        foreach (var sr in siblingRenderers)
        {
            if (sr == null) continue;

            // Blend original color with highlight
            Color blended = Color.Lerp(originalColors[sr], highlightColor, highlightIntensity);
            sr.color = blended;
        }
    }

    private void OnMouseExit()
    {
        foreach (var sr in siblingRenderers)
        {
            if (sr == null) continue;

            // Restore original color
            sr.color = originalColors[sr];
        }
    }
}