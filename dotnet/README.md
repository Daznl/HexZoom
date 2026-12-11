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

`WorldMap` builds the world the way a real one forms, on the level 3 hexes, and every number in it is whole:

1. **Rock.** About 15 plates grow from scattered seeds and each drifts its own way. Continents of thick crust grow
   separately (along streaks of smooth random "fertility", after the 2D map generator in `../2d-map-generator`), so some sit
   across plate edges. Continents stand high and ocean floor lies deep. Where plates meet, colliding continents raise
   ranges with plateaus behind them, ocean floor diving under a continent raises a coastal range and digs a trench,
   ocean meeting ocean makes strings of islands where molten rock wells up, and plates pulling apart open rifts on land and
   smooth, deep ridges under the sea. Hotspots leave chains of volcanoes behind the drifting plate.
2. **Water.** The sea is filled until it covers 66-72 % of the planet, and that level becomes height 0. Then the land gets its
   **plains and plateaus**: old crust far from any plate edge has worn flat and low, or stays hilly where its rock is hard;
   crust thickened by a collision spreads into a high tableland behind the range; and hot rock welling up deep below lifts
   whole countries at once, like southern Africa. The coasts stay where they are.
3. **Resources** where those rocks are: copper, gold and silver in volcanoes; iron, tin, gems and marble where continents
   crumple; salt and copper in rifts; coal and oil in low basins and under shallow seas; iron, gold and diamonds in old
   continent hearts; salt on dry lake beds.
4. **Weather.** Warm and cold regions (there are no poles), 6.5 degrees colder per kilometre up. The wind blows mostly one
   way per world. Each landmass has a climate zone at its middle, 7 level 1 hexes across, that's cold, dry (hot air
   sinks and blows out) or wet (hot air rises and draws sea air in): one of each, and the rest mild. It fades
   into its neighbours. The wind picks up water over warm sea and drops it as rain or snow, most where it climbs, so
   mountains have a wet side and a dry rain shadow.
5. **Rivers.** Six times over: every hex drains downhill (hollows fill to their rim and spill), the rain upstream is
   added up, and running water (and ice, twice as hard) cuts each hex down towards where it drains, so valleys deepen
   and cut back into the mountains. Mud fills the hollows a little each time. Then deep hollows become lakes: full ones
   overflow into a river, and ones in dry places that the sun empties faster than rivers fill become salt lakes or dry
   salt flats. Rivers show where enough water gathers (less on steep ground), and each is followed up to its source or the
   edge of the ice, so there are about as many as in an atlas of the Earth.
6. **Coasts.** Waves grow as they cross open water, so they're strong where the wind has a long run over the sea and weak in bays
   and behind islands. They cut away soft low shores quickly, and hard or high ones slowly, which end in cliffs. They close in on
   land that sticks out, so headlands and small islands wear most. The rock they break up and the mud from rivers become sand, which they carry
   along the shore until the water is calmer: that's where the beaches are. Calm sandy shallows silt up into new land.
7. **Land** comes from all of that: sea depth, ice where it's very cold, peaks and mountains by height and steepness,
   tundra, hills and highlands, then deserts, steppe, swamps, jungle, forest or lowland by how wet the ground is for its
   warmth, with flood plains along big rivers and sand where the waves have piled up plenty.

Level 4 leans each hex towards the level 3 neighbour it faces, with bumps as rough as the ground, and runs rivers
through the small hexes between level 3 hexes. There each river has cut its bed down to an even slope, so it runs in a gorge
where it leaves a plateau or crosses a range, and hardly cuts at all on a plain. Levels 1 and 2 show the commonest land inside, average heights, the best
resource, and only the bigger rivers. `hexzoom info` sums the world up; `look` gives a hex's height, weather, river and
resource; `render --show height` draws the height map with its rivers, and `--show waves` the waves, beaches (yellow) and cliffs (red-brown). It takes about a second for radius 30.
`compare` counts the world beside the real Earth (see `earth/earth.py`): how much is desert, ice or forest, what lies next to what,
and how much is plain, plateau, hills or mountains.

A hex inside a biome, altitude or high/low edit is rolled from those instead, the old way, and smoothed.

New worlds have radius 30: 2,791 hexes on level 1 and 957,313 on level 4.

| Project | What it is |
| --- | --- |
| `HexZoom.Core` | The planet, terrain and route finding. Written to compile inside Unity 2022.3 too. |
| `HexZoom.Cli` | The `hexzoom` command. |
| `HexZoom.Tests` | Tests, including ones that check every hex is the same size, with six neighbours. |
