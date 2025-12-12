using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// ---------- Serializable Data Structures ----------

[System.Serializable]
public class HexCellData
{
    public int[] coords;
    public Vector2 worldPos;
    public bool isBorder;
    public List<string> borderDirs = new List<string>();
    public List<NeighborCoords> neighbors = new List<NeighborCoords>();
}

[System.Serializable]
public class NeighborCoords {
    public int[] coords = new int[5];
}

[Serializable]
public class HexMapData {
    public int radius;

    public List<HexCellData> level1Cells = new List<HexCellData>();
    public List<HexCellData> level2Cells = new List<HexCellData>();
    public List<HexCellData> level3Cells = new List<HexCellData>();
    public List<HexCellData> level4Cells = new List<HexCellData>();
}

// ---------- Cache / Save / Load ----------

