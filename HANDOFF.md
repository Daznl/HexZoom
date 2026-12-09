# Handoff: Hex Zoom world generator

**Written:** 2026-12-09, by Claude (Opus 5.5).
**Repo:** `C:\Users\danie\Desktop\Gamemaker\HexZoom` (GitHub `Daznl/HexZoom`, `main` pushed).
**Commits this stage:** `f8d3087` (.NET generator), `ee1c75d` (Godot port, number-based hexes, new art). Built on
branch `map-generator`, then `main` was fast-forwarded to it.
**Engines:** Godot 4.6.3 standard build at `C:\Tools\Godot`, .NET 9 SDK. Python is `py` on this PC (`python` is the
Microsoft Store stub).

## 1. The project in one paragraph

A hex planet where every hex opens into 7 smaller ones, 4 levels deep. Every hex is an identical hexagon: the map is a
hexagon with opposite edges joined, only drawn as a ball. A world file holds only a seed, a radius and hand edits.
This stage added a **world generator**, after the owner's 2D map generator (`..\2d-map-generator`). Territories grow
breadth first from seeds clustered into continents. Then come islands, lakes, sea depth rings, a biome per
territory, and mountain ranges. The generator runs on the level 2 hexes; deeper levels add detail. New worlds have
**radius 20** (1,261 hexes on level 1, 432,523 on level 4; it used to be 91 and 31,213). The art was replaced by a
PixelLab pixel-art set that adds **Forest** and **Swamp**.

There are three versions in the repo: `Assets/` (old Unity proof of concept, untouched), `dotnet/` (library, `hexzoom`
command, tests) and `godot/` (the playable game). The .NET and Godot versions must produce identical worlds.

## 2. How to run

```sh
cd /c/Users/danie/Desktop/Gamemaker/HexZoom
dotnet build dotnet/HexZoom.Net.sln -c Release          # parity.py runs this build: rebuild after Core changes
dotnet test dotnet/HexZoom.Net.sln                       # 30 tests, ~5 s
HZ=dotnet/HexZoom.Cli/bin/Release/net9.0/hexzoom.exe
$HZ new --seed 42 --world w.json                         # radius 20 unless --radius is given
$HZ info --world w.json                                  # lists territories, biomes, peaks, lake count
$HZ render --out map.png --level 2 --world w.json        # best overview of the generated map
$HZ render 14-6 --out coast.png --level 4 --radius 4 --world w.json   # close-up around a hex

py godot/tests/parity.py                                 # Godot vs hexzoom, 5 worlds, ~40 s
G=/c/Tools/Godot/godot_console.exe
$G --headless --path godot --import                      # after adding scripts or art
$G --path godot -s tests/drive.gd -- --world COPY.json --shots FOLDER   # plays the game; needs a display, not headless
```

**Showing the game to the owner:** a Godot window started from an agent shell can open on a hidden desktop. Use the
2D project's launcher, as a background task:

```powershell
powershell -File C:\Users\danie\Desktop\Gamemaker\2d-map-generator\godot-2d-map-generate\tools\launch_desktop.ps1 `
  -ProjectPath C:\Users\danie\Desktop\Gamemaker\HexZoom\godot `
  -ExtraArgs '-- --world "C:\Users\danie\Desktop\Gamemaker\HexZoomWorld\world.json"'
```

**The owner's world:** `..\HexZoomWorld\world.json` (`Play.cmd` opens it). It was raised from radius 5 to 20 this
stage. The original is `world-radius5-backup.json` next to it. Its named places (Greenhollow 4-000, Eastmark 1-000,
Old Watch 0-250) kept their addresses and sit on the south coast of the central continent.

## 3. Architecture

```
dotnet/HexZoom.Core/            netstandard2.1, C# 9, no packages (must still drop into Unity)
  Hex.cs                        axial hex maths, petals, spiral numbering (unchanged)
  Planet.cs                     wrapping, positions; new NumberOf(cell): spiral index * 7^(L-1) + petal digits
  WorldMap.cs        NEW        the generator, plus the FacingAt3/FacingAt4 edge tables
  HexWorld.cs                   seed/radius/edits; Map (lazy WorldMap); TerrainAt(address) = all the deeper rules
  Terrain.cs                    Biome/Land enums (Forest, Swamp appended), Overview and Weights tables
  Pathfinder.cs                 unchanged (Forest and Swamp cost 1 to walk, by default)
dotnet/HexZoom.Cli/             hexzoom command; info lists territories; PngMap colours = art averages
godot/
  planet.gd                     REWRITTEN: number-based, stores nothing per hex
  world_map.gd       NEW        line-for-line copy of WorldMap.cs
  hex_world.gd                  REWRITTEN: terrain worked out level by level into packed arrays
  hex_map.gdshader              works out each pixel's hex number itself; lands come from R8 textures by number
  main.gd                       uploads lands as 2048-wide R8 textures; art loaded nearest-neighbour to 256 px
  art/*.png                     PixelLab set, one per land, plus spare Jungle.png and Tundra.png
  tests/drive.gd                plays the game; checks the wheel zooms without changing level and E/Q change level without zooming
  tests/dump.gd                 prints every hex for parity.py; optional 2nd argument = deepest level
  tests/parity.py               5 worlds incl. radius 20 with edits, every hex on every level
```

### Hex numbers (both versions)

A level 1 hex's number is its spiral index, and hex n's children are 7n to 7n + 6 in petal order. Address `9-364` is
number ((9*7+3)*7+6)*7+4. Parent = n / 7, so nothing per hex needs storing. The shader does the same: hex coordinates
→ petal digits → parent chain → wrap the level 1 hex back onto the map → spiral index. Petal digits don't change when
a hex is slid by a whole period, so only the level 1 hex is wrapped.

## 4. How a world is made

### The map (level 2), `WorldMap`

All dice come from one SplitMix64 stream seeded with `Mix(Mix(seed) ^ 0xC0FFEE)`, used in a fixed order.

1. **Fertility:** random 0-99 per hex, blurred 3 times, stretched to 3-95 %. It's the chance that land spreads into a
   hex, which gives coasts bays and peninsulas instead of round blobs.
2. **Continents:** `territories = clamp((N+400)/800, 3, 40)` (11 at radius 20), `continents = max(2, (T+2)/4)`.
   Continent middles are spread out: each is picked among hexes at least 3/4 of the furthest distance from the earlier
   ones. Each continent and territory gets a random weight; land target is 38 % of the map, shared out as territory
   budgets. Territory seeds are placed near their continent's middle.
3. **Growth:** one shared FIFO queue, breadth first, as in the 2D generator. A hex that fails its roll is queued
   again; a territory stops at its budget.
4. **Islands:** `max(1, T/3)`, seeded far out at sea (at least 4 from the mainland), budget 0.3-0.8 % of the map
   each, never growing within 3 of the mainland.
5. **Smoothing ×2:** sea with 4+ land neighbours becomes land, land with ≤1 land neighbour becomes sea.
6. **Lakes:** sea bodies no bigger than 2 % of the map. Then 0-2 inland lakes of 2-6 hexes in each big mainland
   territory.
7. **Biomes:** mainland weighted Plains 30, Forest 25, Desert 15, Mountain 12, Swamp 10; islands Plains, Forest,
   Desert. At least one mainland territory is forced to Mountain.
8. **Mountains:** peaks per territory by biome (Mountain 3-5, Desert 0-1, Plains/Forest 1 in 3, Swamp 0), each with a
   3-8 step ridge walk. Height: peak 4, ridge 3, then 2 or 1 next to the ridge and 1 or 0 two away.
9. **Paint:** sea altitude High/Middle/Low by distance from shore (shallow, water, deep); lakes High. Land: height 4,
   3 and 2 → Mountain biome High/Middle/Low; a Mountain territory is Mountain Low throughout; height 1 → territory
   biome High; otherwise Low on the coast, Middle inland, and 15 % jitter.
10. **Level 1 summary:** the most common (biome, altitude) of its 7 children.

### Deeper levels, `HexWorld.TerrainAt` / `hex_world._work_out`

- Level 1 and 2 take biome and altitude from the map. Level 3 rolls high/low ground; level 4 rolls the land from
  `Terrain.cs` Weights.
- **Borrowing:** a level 3 hex (not the middle petal) takes the biome and altitude of the level 2 neighbour it faces
  30 % of the time. A level 4 hex near the edge (18 of 49 positions, `FacingAt4`) does so 25 % of the time, unless
  its level 3 parent already borrowed. That's what breaks up the flower-shaped borders.
- **Shore:** at level 4, near the edge, water facing land becomes ShallowWater. Plains, Forest or Desert land facing
  sea (not a lake) becomes Sand 70 % of the time.
- **Smoothing** (level 4, after everything above): a hex with at most 1 neighbour of its own land, and 3 or more
  neighbours sharing another, takes the commonest (earlier land on a tie). Two passes, each reading the one before.
  Painted hexes, Biome/Altitude/HighLow-edited ones and the shore's beaches/shallows are left alone but still vote.
  Deeper levels inherit. .NET: `TerrainAt` smooths one hex from the 19 around it; `LandsOn(level)` does a whole level
  (`list`, `find`, `render` use it). Godot: `_smooth` with a level 4 neighbour table from `Planet.neighbours_on`;
  after an edit it redoes only the edited hexes plus two rings round them.
- **Edits** work as before (deepest wins). Any Biome/Altitude/HighLow edit on a hex or its ancestors switches off
  map values, borrowing and shore for everything inside it.
- Independent dice for each decision come from different bits of the hex's random: high/low `>> 20`, borrowing
  `>> 32`, beaches `>> 40`, land roll uses the whole value.

## 5. Rules that must not be broken

1. **Godot and .NET must match exactly.** `world_map.gd` must roll the dice in the same order as `WorldMap.cs`, with
   the same candidate lists in the same (index) order. Change both, rebuild Release, run `py godot/tests/parity.py`.
2. **Every hex is an identical hexagon with 6 neighbours.** No pentagons (the owner insists).
3. **`HexZoom.Core` stays netstandard2.1 / C# 9 / no packages.**
4. Changing `WorldMap`, `TerrainAt`, the tables, the hashing or the numbering **changes every existing world**,
   including the owner's. Say so before doing it.
5. Enums are stored by name in world files and by number in Godot: **only append** new Biome/Land values.
6. Keep growth breadth first through one shared queue (the 2D generator's rule), so no territory runs away.

## 6. Open items, in priority order

1. **Rivers.** The 2D generator runs rivers downhill from each mountain range (and a planned river across plains).
   Here they'd fit on the level 2 map as chains of hexes. The hard part is drawing them at levels 3-4: the 7 children of
   a hex don't line up with its edges (each level is turned 19.1°). Ideas: mark a river hex's middle petal plus the
   petals facing its in and out neighbours (`FacingAt3`), or draw rivers in the shader as lines between hex centres.
2. **Resources** (the 2D generator spreads them from rare seeds), and **territory names** (the 2D project has name
   lists in `assets/names`).
3. **Use the spare art:** `Jungle.png` and `Tundra.png` exist but aren't lands yet. Adding them means appending to
   `Land`/`Biome`, both tables (C# and GDScript), the shader's `LANDS`/`BASE`, and `PngMap`. There are no poles to
   put tundra by, so it would need its own rule, e.g. high-altitude cold territories.
4. **Tuning the owner may want to see:** land share (38 %), territory and continent counts, island sizes, how thin
   the mountain ridges are, how dotted the beaches are. None of it is configurable yet; `hexzoom new` could take
   options like the 2D CLI's `--deserts`, `--swamps`.
5. **Art niggles:** the ShallowWater tile has a beach in one corner, which repeats across open shallows. Land and
   Hill average nearly the same colour (the PNG renderer darkens Hill to tell them apart). PixelLab tile set id
   `633a0a8c-f95a-4a84-8e21-fb819038d246` (16 tiles, 64 px, hex_pointy, top-down, segmentation outline) if more
   in the same style are wanted. The old Unity art is in git history before `ee1c75d`.
6. **Load time:** the game takes ~3 s to load a radius 20 world, mostly working out the 432,523 level 4 hexes
   in GDScript (smoothing and its neighbour table add ~0.3 s). An outside edit only redoes what's inside the changed hexes (all of it if over 50 edits changed).
7. **Size limits:** .NET allows radius up to 40 (`HexWorld.MaxRadius`). Godot shows 4 levels only up to radius 23
   (`MAX_HEXES = 600000`); bigger worlds drop to 3 levels there.

## 7. Gotchas

- **Stale Release build:** `dotnet test` builds Debug, but parity.py runs the Release `hexzoom.exe`. A parity
  failure right after changing Core is usually that.
- **parity.py file names** are `{radius}-{seed}.json`; two worlds with the same seed used to collide.
- **GDScript:** `world_map.gd` keeps its growth queue as a member (`_queue`) rather than passing a PackedInt32Array
  around, to avoid copy-on-write surprises. `hex_world._work_out` copies the packed arrays into locals for speed and
  writes them back at the end. `not flags & EDITED` means `not (flags & EDITED)`. Integer overflow wraps, which
  SplitMix relies on; `_shift` and `_remainder` stand in for unsigned maths.
- **The art is squashed:** each PixelLab tile fills its whole 64×64 square, so the shader stretches y by 0.866. Deeper
  Each picture turns with its hex, so every level is the one above turned 19.1°, pictures and all, as in the Unity
  original. The owner wants it that way: never turn the art back to north-up (an early Godot version did, which
  broke the spiralling look).
- **`hexzoom map`** with no `--level` shows level 1 when level 2 has over 5,000 hexes; `find` and `list` search up
  to 500,000 hexes.
- **Files without `Radius`** are read as radius 5 (from before it was saved), while `hexzoom new` and the game's new
  worlds use 20.
- **Levels and zoom are separate.** E and Q change the level shown (`level` in `main.gd`) and leave the view alone, so
  a hex's 7 children appear inside it at the same scale. The mouse wheel zooms smoothly and never changes the level;
  it stops at the whole planet. Borders fade out when hexes are under ~10 px, or a deep level seen from afar would be
  all border.
- **Height (drawing only):** `HEIGHT` in `hex_map.gdshader` gives each land a height; water is flat at 0. A hex
  higher than a neighbour gets a slope lit or shaded by the sun (upper left, turned with each level), a lower one a
  shadow from a higher neighbour on the sun side, and every land hex a small raised-tile bevel.
- **Drive test:** needs a real display. It paints and renames, so give it a copy of a world.
- `user://world.json` (Godot's app data) is a radius 5 world the game made when launched without `--world`.
