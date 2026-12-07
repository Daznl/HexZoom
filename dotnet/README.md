# Hex Zoom for .NET

The Hex Zoom map as a plain .NET library and a command-line tool, with no Unity needed.

```
dotnet build HexZoom.Net.sln -c Release
cd HexZoom.Cli/bin/Release/net9.0

hexzoom new --seed 42 --radius 3
hexzoom map --show id
hexzoom look 8-364
hexzoom set 4-000 name=Greenhollow "note=Farming village"
hexzoom path 4-000 1-000
hexzoom render --out map.png
```

`hexzoom help` lists everything. In PowerShell, start commands with `.\hexzoom`.

## How it differs from the Unity version

Unity works out positions with decimals, then compares every hex with every other to find neighbours, so it needs
a cache. Here each hex has whole-number coordinates `(q, r)`: the hex at the centre of its flower is
`(2q - r, q + 3r)` on the next level. Parents, children and neighbours are simple sums, and terrain comes from the
seed and the hex's address, so nothing is generated until it's asked for.

The terrain rules are the same tables the Unity project uses.

| Project | What it is |
| --- | --- |
| `HexZoom.Core` | The hexes, terrain and route finding. Written to compile inside Unity 2022.3 too. |
| `HexZoom.Cli` | The `hexzoom` command. |
| `HexZoom.Tests` | Tests, including one that checks positions against the Unity formula. |
