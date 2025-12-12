using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public class HexSiblingHighlight : MonoBehaviour
{
    [SerializeField] private Color highlightColor = new Color(0.5f, 0.5f, 1f, 1f); // light blue tint
    [SerializeField] private float highlightIntensity = 0.5f; // 0 = no change, 1 = full blue

    private SpriteRenderer myRenderer;
    private List<SpriteRenderer> siblingRenderers = new();
    private Dictionary<SpriteRenderer, Color> originalColors = new();

    private void Start()
    {
        myRenderer = GetComponent<SpriteRenderer>();

        // Collect sibling sprite renderers (including self)
        if (transform.parent != null)
        {
            foreach (Transform child in transform.parent)
            {
                var sr = child.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    siblingRenderers.Add(sr);
                    originalColors[sr] = sr.color;
                }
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
            sr.color = originalColors[sr];
        }
    }
}