using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class HexMapSaveFile
{
    public List<HexCellData> level1Cells = new List<HexCellData>();
    public List<HexCellData> level2Cells = new List<HexCellData>();
    public List<HexCellData> level3Cells = new List<HexCellData>();
    public List<HexCellData> level4Cells = new List<HexCellData>();
}