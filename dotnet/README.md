# Hex Zoom for .NET

The Hex Zoom planet as a plain .NET library and a command-line tool, with no Unity needed.

```
dotnet build HexZoom.Net.sln -c Release
cd HexZoom.Cli/bin/Release/net9.0

hexzoom new --seed 42
hexzoom info
hexzoom map --level 1
hexzoom look 9-364
hexzoom set 4-000 name=Greenhollow "note=Farming village"
hexzoom path 4-000 1-000
hexzoom render --out map.png
```

`hexzoom help` lists everything. In PowerShell, start commands with `.\hexzoom`.

## How it differs from the Unity version

Unity's map has edges. Here opposite edges are joined, so going far enough any way brings you back, and it's drawn on a
ball. Every hex is an identical hexagon with six neighbours. A true sphere can't manage that, as it needs 12 pentagons.

Unity also compares every hex with every other to find neighbours, so it needs a cache. Here each hex has whole-number
coordinates `(q, r)`: the hex at the centre of its flower is `(2q - r, q + 3r)` on the next level. Parents, children
and neighbours are simple sums.

## How the world is made

`WorldMap` lays out the world on the level 2 hexes, after the 2D map generator (`../2d-map-generator`). Each territory
starts from one land seed, the seeds are clustered into continents, and they all grow outward together, breadth first,
through one shared queue. Land spreads most easily along streaks of smooth random "fertility", which gives bays and
peninsulas. Then islands are seeded in open sea, coasts are smoothed, small cut-off seas become lakes, the sea gets
deeper away from the shore, each territory gets a biome (plains, forest, desert, mountain or swamp), and peaks are
raised with ridges running off them and foothills round them. `hexzoom info` lists the territories.

That takes a few milliseconds and is done once per world. Deeper levels are worked out from the address when asked for:
level 3 rolls high or low ground and level 4 the land type, and hexes near the edge of a level 2 hex sometimes take
after the neighbour across it, so borders and coasts get ragged as you zoom in, with beaches along the shore.

New worlds have radius 20: 1,261 hexes on level 1 and 432,523 on level 4.

| Project | What it is |
| --- | --- |
| `HexZoom.Core` | The planet, terrain and route finding. Written to compile inside Unity 2022.3 too. |
| `HexZoom.Cli` | The `hexzoom` command. |
| `HexZoom.Tests` | Tests, including ones that check every hex is the same size, with six neighbours. |
