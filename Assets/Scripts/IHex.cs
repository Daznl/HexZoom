using UnityEngine;

namespace HexGrid
{
    public interface IHex<T> where T : class
    {
        HexNeighbors<T> neighbors { get; set; }
        Transform transform { get; }
    }
}