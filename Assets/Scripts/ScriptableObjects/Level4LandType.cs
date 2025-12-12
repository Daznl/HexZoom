using UnityEngine;

[CreateAssetMenu(menuName = "HexMap/Level4LandType")]
public class Level4LandType : ScriptableObject
{
    public string typeName;
    public Sprite sprite;
    [Range(0.1f, 3f)] public float spriteScale = 0.5f; // Adjustable in Inspector
}
