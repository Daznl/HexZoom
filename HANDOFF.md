# Handoff: Hex Zoom controls, look and smoothing

**Written:** 2026-12-09, by Claude (Opus 5.5).
**Repo:** `C:\Users\danie\Desktop\Gamemaker\HexZoom` (GitHub `Daznl/HexZoom`).
**Branch:** `keys-zoom`, ahead of `main` by the 6 commits below plus this handoff, **not merged or pushed**. The owner was asked whether to
fast-forward `main` to it and push, and hasn't answered yet. Per the owner's rules, `main` only gets finished stages.
**Engines:** Godot 4.6.3 standard build at `C:\Tools\Godot`, .NET 9 SDK. Python is `py` on this PC (`python` is the
Microsoft Store stub).

## 0. Where this stage got to

Done and committed on `keys-zoom`, oldest first:

| Commit | What |
|---|---|
| `04c51f8` | First go at E/Q zooming (superseded by `ab9a1c6`). |
| `31a92aa` | **Pictures turn with their hex again.** The first Godot port (Dec 7) turned the art back to north-up while the grid turned 19.1° a level, which broke the owner's original "spiralling" look from the Unity version. Never undo this. |
| `0e5e72d` | Second go at E/Q (superseded). |
| `d451168` | **Family borders:** siblings get a faint line; where parents differ the border is thicker and darker the further up the family tree the two sides split, with a soft shadow inside. Every side of a hex is checked, so corners join cleanly. |
| `ab9a1c6` | **Levels and zoom are separate.** E/Q change only which level is drawn (the view doesn't move or zoom, so a hex's 7 children appear inside it). The mouse wheel zooms smoothly, never changes the level, and stops at the whole planet. |
| `11b2b65` | **Level 4 smoothing** in both versions (changes every world's level 4 land; the owner asked for it) and **fake height shading** in the shader (lit slopes, cast shadows, a raised-tile bevel). |

Verified at `11b2b65`: `dotnet test` 31/31, `py godot/tests/parity.py` all 504,400 hexes match on 5 worlds,
`tests/drive.gd` ALL PASSED (twice), 144 fps (vsync) whole planet and close up.

**What the owner asked for next, not started (no code written):** "make it so we can angle the camera and the tiles
actually increase in elevation from the center of the sphere." See section 6.1 for the design worked out so far.

## 1. The project in one paragraph

A hex planet where every hex opens into 7 smaller ones, 4 levels deep. Every hex is an identical hexagon: the map is a
hexagon with opposite edges joined, only drawn as a ball. A world file holds only a seed, a radius and hand edits.
Continents, seas, islands, lakes, biomes and mountains come from a generator (after the owner's 2D map generator in
`..\2d-map-generator`) on the level 2 hexes; deeper levels add detail. New worlds have radius 20 (1,261 hexes on level
1, 432,523 on level 4). There are three versions: `Assets/` (old Unity proof of concept, untouched, the owner's
original design), `dotnet/` (library, `hexzoom` command, tests) and `godot/` (the playable game). The .NET and Godot
versions must produce identical worlds.

## 2. How to run

```sh
cd /c/Users/danie/Desktop/Gamemaker/HexZoom
dotnet build dotnet/HexZoom.Net.sln -c Release          # parity.py runs this build: rebuild after Core changes
dotnet test dotnet/HexZoom.Net.sln                       # 31 tests, ~10 s
HZ=dotnet/HexZoom.Cli/bin/Release/net9.0/hexzoom.exe
$HZ new --seed 42 --world w.json                         # radius 20 unless --radius is given
$HZ info --world w.json                                  # lists territories, biomes, peaks, lake count
$HZ render --out map.png --level 2 --world w.json        # best overview of the generated map
$HZ find Peak --level 2 --near 94 --world w.json         # where the mountains are

py godot/tests/parity.py                                 # Godot vs hexzoom, 5 worlds, ~30 s
G=/c/Tools/Godot/godot_console.exe
$G --headless --path godot --import                      # after adding scripts or art
$G --path godot -s tests/drive.gd -- --world COPY.json --shots FOLDER   # plays the game; needs a display, not headless
```

**Showing the game to the owner:** a Godot window started from an agent shell can open on a hidden desktop. Use the
2D project's launcher, as a background task (it returns when the window closes):

```powershell
powershell -File C:\Users\danie\Desktop\Gamemaker\2d-map-generator\godot-2d-map-generate\tools\launch_desktop.ps1 `
  -ProjectPath C:\Users\danie\Desktop\Gamemaker\HexZoom\godot `
  -ExtraArgs '-- --world "C:\Users\danie\Desktop\Gamemaker\HexZoomWorld\world.json"'
```

**Screenshots for checking the look:** write a throwaway `extends SceneTree` script in `godot/tests/` that loads
`res://main.tscn`, sets `main.cam = main.world.planet.position_of(Vector2i(HEX, 1))`, `main.level`, and
`main.px = main._target_px = HEX_PX * main.world.planet.ball * pow(main.ROOT7, level - 1)` (HEX_PX = how big that
level's hexes should be on screen), waits, then saves `root.get_texture().get_image()`. Run it with `--path godot -s`
(not headless) and delete it afterwards. Good spots in the owner's world: hex 94 (coast, plains, swamp), hex 497
(mountains, peaks, highland).

**The owner's world:** `..\HexZoomWorld\world.json` (`Play.cmd` opens it). Named places Greenhollow 4-000, Eastmark
1-000, Old Watch 0-250. Never run the drive test on it (it paints and renames): copy it first.

## 3. Controls and drawing (Godot, `main.gd` + `hex_map.gdshader`)

- **E / Q** change `level` (1-4). Nothing else moves. **Wheel** zooms (`zoom_by`, eased, anchored under the mouse),
  from "whole planet fits" (`_whole_planet_px`) to deepest hexes ~320 px. **Drag / WASD** roll the planet. Click
  inspects, Ctrl+Z undoes, Esc clears. The game starts on level 1 with the whole planet showing and slowly spinning.
- `level_shown()` now just returns `level`; `fade` is always 0 (the cross-fade between levels is unused).
- **The view is a fake sphere:** the flat map is laid round the ball from `cam` outward (azimuthal equidistant):
  a screen point at distance `out` from the middle (in ball radii) is the map spot `cam + dir * asin(out) * ball`.
  `to_map` / `to_screen` / `bring` in `main.gd` do the same maths as the shader's `fragment()`.
- **Shader per pixel:** map spot → level coordinates (`times(p, ZOOM)` per level) → `hex_at` → `number_of` (petal
  digits, parent chain, wrap the level 1 hex, spiral index) → land from the R8 texture → art (turned with the hex) →
  borders and fake height from all 6 neighbours → hover/selection → sunlight from the upper left.
- **Fake height:** `HEIGHT[14]` (water 0, Sand/LowLand 1, Land/Dunes 1.5, Forest 1.8, Hill 2.5, HighLand 3.5,
  Mountain 4.5, Peak/IceCap 5.5, Swamp 0.8). A hex higher than a neighbour gets a slope lit or shaded by the sun;
  a lower one a shadow from a higher neighbour on the sun side; land hexes a small raised-tile bevel. The sun vector
  is turned with each level so it stays upper-left on screen. Borders and height fade out on hexes under ~10 px.

## 4. Architecture

```
dotnet/HexZoom.Core/            netstandard2.1, C# 9, no packages (must still drop into Unity)
  Hex.cs                        axial hex maths, petals, spiral numbering
  Planet.cs                     wrapping, positions, NumberOf(cell): spiral index * 7^(L-1) + petal digits
  WorldMap.cs                   the generator, plus the FacingAt3/FacingAt4 edge tables
  HexWorld.cs                   TerrainAt (smoothed, one hex), LandsOn(level) (whole level, fast), BiomeAt, Vote
  Terrain.cs                    Biome/Land enums, Overview and Weights tables
  Pathfinder.cs                 paths over TerrainAt
dotnet/HexZoom.Cli/             hexzoom command; list/find/render read whole levels through LandsOn
godot/
  planet.gd                     number-based, stores nothing per hex; neighbours_on(level) builds a neighbour table
  world_map.gd                  line-for-line copy of WorldMap.cs
  hex_world.gd                  terrain level by level into packed arrays; _smooth/_vote/_spread for level 4
  hex_map.gdshader              the whole map, per pixel (see section 3)
  main.gd                       view, input, UI; uploads lands as 2048-wide R8 textures
  art/*.png                     PixelLab set, one per land, plus spare Jungle.png and Tundra.png
  tests/drive.gd                plays the real game: zoom, levels, hover, select, name, paint, undo, drag, reload
  tests/dump.gd, parity.py      every hex on every level, Godot vs hexzoom
```

**Hex numbers:** a level 1 hex's number is its spiral index, and hex n's children are 7n to 7n + 6 in petal order.
`9-364` is ((9*7+3)*7+6)*7+4. Petal digits don't change when a hex is slid by a whole period, so only the level 1 hex
is wrapped. **Neighbour table** (`Planet.neighbours_on`): a hex's neighbour in direction d is either a sibling or child
q of its parent's neighbour in direction e, from a 7×6 table worked out with `Hex.parent`/`Hex.petal`; only level 1
needs real wrapping.

## 5. How a world is made

### The map (level 2), `WorldMap`
One SplitMix64 stream seeded with `Mix(Mix(seed) ^ 0xC0FFEE)`, used in a fixed order: fertility (blurred random),
continents and territory budgets (38 % land), breadth-first growth through one shared queue, islands, map smoothing
×2, lakes, biomes (at least one Mountain territory), mountain ridges with heights, paint (sea depth rings, land
altitude), level 1 summary = most common child. Details are in the comments of `WorldMap.cs`.

### Deeper levels, `HexWorld.TerrainAt` / `hex_world._work_out`
- Levels 1 and 2 take biome/altitude from the map; level 3 rolls high/low ground; level 4 rolls the land from the
  `Terrain.cs` weights.
- **Borrowing:** level 3 hexes near an edge take the neighbouring region's biome 30 % of the time, level 4 25 %.
- **Shore:** at level 4 near an edge, water facing land becomes ShallowWater; Plains/Forest/Desert land facing sea
  (not a lake) becomes Sand 70 % of the time.
- **Smoothing (level 4, last):** a hex with at most 1 neighbour of its own land, and 3 or more neighbours sharing
  another, takes the commonest (earlier land on a tie). Two passes, each reading the one before. Painted hexes,
  Biome/Altitude/HighLow-edited ones and shore-made beaches/shallows (`shored` / `SHORED` flag) are left alone but
  still vote. Deeper levels inherit. .NET: `TerrainAt` smooths one hex from the 19 around it (~0.3 s for `look`);
  `LandsOn` does a whole level (`list --level 4` at radius 20 ~2.4 s). Godot: after an edit, only the edited hexes
  plus two rings round them are re-smoothed; drive.gd checks that equals a full redo.
- **Edits:** deepest wins; a Biome/Altitude/HighLow edit switches off map values, borrowing, shore and smoothing for
  everything inside it.

## 6. Open items, in priority order

### 6.1 Tilting camera and real elevation (asked for, not started)

The owner wants to angle the camera and have tiles really stand up from the sphere's centre (radial height), not
just shaded. The current renderer is a flat picture mapped onto a disc (section 3), so this needs a 3D renderer.
The plan worked out, not yet discussed with the owner:

- **Ray-march in the existing shader** rather than build meshes: it keeps "nothing stored per hex" and copes with
  432k level 4 hexes. Each tile is a prism whose top is a sphere of radius `ball + HEIGHT[land] * lift`.
- **World space:** map units (level 1 hex spacings). Ball centre at the origin, radius `ball`; the focus point under
  `cam` is the pole `(0, 0, ball)`, +x east, +y north, +z towards the untilted viewer. A surface direction `d` maps to
  the map spot `cam + normalize(d.xy) * atan2(|d.xy|, d.z) * ball`: the same azimuthal projection as now, extended to
  the whole sphere, so the untilted picture stays the same.
- **Camera:** keep it orthographic (`px / ball` pixels per map unit). Tilt `t` about the x axis: view direction
  `v = (0, sin t, -cos t)`, screen right `(1,0,0)`, screen up `(0, cos t, sin t)`. Pivot = the focus point when zoomed
  in and the ball's centre when the whole planet shows (blend on `px / _whole_planet_px()`), so a tilted whole planet
  stays centred. Suggested keys: hold **R / F** to tilt, 0° to ~65° (R and F are free). Yaw could come later.
- **Height scale:** `lift` ≈ 0.1 × the shown level's hex size (`ROOT7^-(level-1)`), so peaks stand about half a hex
  tall on every level; heights change when the level changes, which is fine because the tiles change too. Fade
  `lift` to 0 when hexes are under ~4-12 px, which also keeps the whole-planet view cheap.
- **March:** intersect the ray with the outer shell (`ball + 5.5 * lift`) and the sea sphere (`ball`). Step through
  the shell in steps of ~0.3 hex (cap ~160), working out the hex number only when it changes. On the first sample
  inside a tile: if it's the same hex as the last sample, the ray came through the top (solve ray vs sphere of that
  radius exactly); if not, bisect ~7 times for the boundary. That's a wall if the boundary is below the tile top,
  otherwise the top just past it.
- **Shading:** tops use the existing `draw_level` (art, borders, hover) lit by the sphere normal and the sun
  `normalize(-0.45, 0.45, 1)` in world space; drop the fake slope from section 3 but keep the bevel and maybe the
  cast shadow. Walls use the hex's `BASE` colour darkened, lit by the side's outward normal (side direction in level
  coordinates, turned back to map coordinates, then onto the sphere's tangent vectors e_theta / e_phi), darker towards
  the bottom.
- **Picking must match:** `to_map` (hover, click, drag, zoom anchor) needs the same march in GDScript (one ray, ≤160
  `planet.at` calls, fine), and `to_screen` (place labels) projects the tile top. `HEIGHT` has to be copied into
  `main.gd`. `drive.gd`'s "screen positions round trip" check will need to skip wall hits, and a tilt check added.
- Space glow: use the ray's closest distance to the centre instead of the screen distance.

### 6.2 The rest

1. **Rivers** from the mountains to the sea (2D generator does this). Easy on the level 2 map; drawing them at levels
   3-4 is the hard part, as children don't line up with their parent's edges.
2. **Resources** and **territory names** (the 2D project has name lists in `assets/names`).
3. **Spare art:** `Jungle.png`, `Tundra.png`. Append to `Land`/`Biome`, both tables, the shader's `LANDS`/`BASE`/
   `HEIGHT`, and `PngMap`.
4. **Tuning:** land share, territory/continent counts, island sizes, ridge thickness, beach density, smoothing
   strength. None configurable yet.
5. **Art niggles:** the ShallowWater tile has a beach in one corner. PixelLab tile set id
   `633a0a8c-f95a-4a84-8e21-fb819038d246` (64 px, hex_pointy, top-down) for more in the same style.
6. **Load time:** ~3 s for a radius 20 world in Godot (smoothing and its neighbour table add ~0.3 s).
7. **Size limits:** .NET radius up to 40; Godot shows 4 levels only up to radius 23 (`MAX_HEXES = 600000`).

## 7. Rules that must not be broken

1. **Godot and .NET must match exactly.** Change both, rebuild Release, run `py godot/tests/parity.py`.
2. **Every hex is an identical hexagon with 6 neighbours.** No pentagons (the owner insists).
3. **Pictures turn with their hex**: every level is the one above turned 19.1°, pictures and all, as in the Unity
   original. Never turn the art back to north-up.
4. **`HexZoom.Core` stays netstandard2.1 / C# 9 / no packages.**
5. Changing `WorldMap`, `TerrainAt`, smoothing, the tables, the hashing or the numbering **changes every existing
   world**, including the owner's. Say so before doing it.
6. Enums are stored by name in world files and by number in Godot: **only append** new Biome/Land values.
7. Keep growth breadth first through one shared queue, so no territory runs away.

## 8. Gotchas

- **Stale Release build:** `dotnet test` builds Debug, but parity.py runs the Release `hexzoom.exe`.
- **Don't call `TerrainAt` for a whole level** in .NET: with smoothing it rolls 19 hexes each. Use `LandsOn(level)`.
- **GDScript packed arrays** are copy-on-write: `_work_out` and `_smooth` copy them into locals and write them back.
  `not flags & EDITED` means `not (flags & EDITED)`. Integer overflow wraps, which SplitMix relies on; `_shift` and
  `_remainder` stand in for unsigned maths.
- **The art is squashed:** each PixelLab tile fills its whole 64×64 square, so the shader stretches y by 0.866.
- **Hover follows the real pointer:** `_mouse_over` comes from mouse_entered/exited, so a test window on the owner's
  desktop loses hover if the real pointer is outside it. drive.gd sets `_mouse_over = true` before the hover check.
- **Drive test:** needs a real display. It paints and renames, so give it a copy of a world.
- **`hexzoom map`** with no `--level` shows level 1 when level 2 has over 5,000 hexes; `find` and `list` search up
  to 500,000 hexes.
- **Files without `Radius`** are read as radius 5; `hexzoom new` and the game's new worlds use 20.
- `user://world.json` (Godot's app data) is a radius 5 world the game made when launched without `--world`.
