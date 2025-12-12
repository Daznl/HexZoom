using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public class HexagonHoverScale : MonoBehaviour
{
    [SerializeField] private float scaleMultiplier = 1.1f; // How much bigger on hover
    private Vector3 originalScale;

    private void Start()
    {
        originalScale = transform.localScale;
    }

    private void OnMouseEnter()
    {
        transform.localScale = originalScale * scaleMultiplier;
    }

    private void OnMouseExit()
    {
        transform.localScale = originalScale;
    }
}
