public enum HexDirection { NE, E, SE, SW, W, NW }

[System.Serializable]
public struct HexNeighbors<T> where T : class
{
    public T NorthEast;
    public T East;
    public T SouthEast;
    public T SouthWest;
    public T West;
    public T NorthWest;

    public T GetNeighbor(HexDirection direction)
    {
        return direction switch
        {
            HexDirection.NE => NorthEast,
            HexDirection.E => East,
            HexDirection.SE => SouthEast,
            HexDirection.SW => SouthWest,
            HexDirection.W => West,
            HexDirection.NW => NorthWest,
            _ => null,
        };
    }
    
}