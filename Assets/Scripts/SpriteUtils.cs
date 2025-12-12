using System.Collections;
using System.Collections.Generic;
using UnityEngine;

    public class SpriteUtils
{
    public static Sprite CombineSprites(Sprite baseSprite, Sprite overlaySprite)
    {
        // Calculate actual width and height in pixels from textureRect
        int baseWidth = (int)baseSprite.textureRect.width;
        int baseHeight = (int)baseSprite.textureRect.height;
        int overlayWidth = (int)overlaySprite.textureRect.width;
        int overlayHeight = (int)overlaySprite.textureRect.height;

        // Verify that base and overlay have the same dimensions
        if (baseWidth != overlayWidth || baseHeight != overlayHeight)
        {
            Debug.LogError($"Base and overlay sprite sizes don't match! Base size: {baseWidth}x{baseHeight}, Overlay size: {overlayWidth}x{overlayHeight}");
            return baseSprite; // Fallback to base sprite if dimensions don’t match
        }

        // Create a new Texture2D with the base sprite’s dimensions
        Texture2D combinedTexture = new Texture2D(baseWidth, baseHeight);

        // Copy the base sprite’s pixels
        Color[] basePixels = baseSprite.texture.GetPixels((int)baseSprite.textureRect.x, (int)baseSprite.textureRect.y, baseWidth, baseHeight);
        combinedTexture.SetPixels(basePixels);

        // Copy the overlay sprite’s pixels with transparency handling
        Color[] overlayPixels = overlaySprite.texture.GetPixels((int)overlaySprite.textureRect.x, (int)overlaySprite.textureRect.y, overlayWidth, overlayHeight);

        for (int i = 0; i < overlayPixels.Length; i++)
        {
            Color baseColor = basePixels[i];
            Color overlayColor = overlayPixels[i];
            combinedTexture.SetPixel(i % baseWidth, i / baseWidth, Color.Lerp(baseColor, overlayColor, overlayColor.a));
        }

        // Apply the combined texture and create the final sprite
        combinedTexture.Apply();
        return Sprite.Create(combinedTexture, baseSprite.rect, new Vector2(0.5f, 0.5f), baseSprite.pixelsPerUnit);
    }
}
