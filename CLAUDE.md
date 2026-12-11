# Hex Zoom

A hex planet where every hex opens into 7 smaller ones. Start with `HANDOFF.md` (state, open items, gotchas). Three versions live here:

- `Assets/` - the original Unity 2022.3 proof of concept. Still a flat map.
- `dotnet/` - the .NET version. Use this one to explore or edit a world from the command line.
- `godot/` - the playable game (Godot 4.6, GDScript). Shares world files with `hexzoom`, and shows edits made
  with `hexzoom set` within a second while it's running.

## Using the world (dotnet/)

```
dotnet build dotnet/HexZoom.Net.sln -c Release      # once
dotnet/HexZoom.Cli/bin/Release/net9.0/hexzoom.exe help
```

- Always pass `--world FILE` (or set `HEXZOOM_WORLD`), because the default is `world.json` in the current folder.
- Start with `info`, then `map --level 1 --show id` for where the level 1 hexes are, then `look <address>`.
  `at <east> <north>` finds the hex that many level 1 hexes from the middle of hex 0.
- To see the planet, `render --out something.png` and open the image. Add an address to see the ball from there.
- Addresses: `9-364` is level 1 hex 9, then petals 3, 6, 4. A shared prefix means "inside the same hex".
- Every hex is an identical hexagon with 6 neighbours, which the user insists on. A true sphere can't do that (it needs
  12 pentagons), so it's a flat map with opposite edges joined, only drawn as a ball. Don't reintroduce pentagons.

## Changing the code

- `HexZoom.Core` must stay netstandard2.1 and C# 9 with no packages, so it can be dropped into Unity.
- A world file is only a seed, a radius and edits. `WorldMap.cs` makes the whole world on level 3, rock first (plates,
  sea level, plains and plateaus, resources, weather, rivers cutting valleys, waves cutting cliffs and moving sand, lakes), then land types from height and climate; level 4 adds
  detail and levels 1-2 sum up. `HexWorld.TerrainAt` applies edits. Changing any of that, the hashing, the tables in
  `Terrain.cs` or the numbering in `Planet` changes every existing world.
- The Godot game has its own copy of the planet, generator and terrain (`planet.gd`, `world_map.gd`, `hex_world.gd`).
  The generator must roll its dice and do its (whole-number) sums in exactly the same order in both. Change both, then
  run `py godot/tests/parity.py` (on this PC `python` is only the Store stub). Rebuild Release first: it runs
  `hexzoom.exe`. It compares every hex's land, surface height, river, resource and shore.
- Hex numbers: a level 1 hex's number is its spiral index and hex n's children are 7n to 7n + 6, so nothing is stored
  per hex. The shader works numbers out per pixel and reads each level's lands from a texture by number.
- The art in `godot/art` is a PixelLab set (pointy-top hexes squashed to fill 64x64), 4 pictures per land (`Forest.png`, `Forest2.png`...),
  made from `art-source/` by `make_art.py`. Keep them calm and low in contrast: things will be placed on the hexes later.
  Shores, rivers, waterfalls and the ragged edges between lands aren't pictures: the shader draws them.
- Tests: `dotnet test dotnet/HexZoom.Net.sln`, and `godot/tests/drive.gd` plays the real game (give it a world copy).
- `hexzoom render --show height --out h.png` draws the height map with rivers (`--show warmth` and `rain` the climate, `waves` the waves, beaches and cliffs); `look` gives height, weather, river, waves, resource.
- **Always check a world against the real Earth**, as the user asked: `hexzoom compare` prints its figures beside the
  Earth's (desert, ice, rain, what lies beside what) and `py dotnet/earth/earth.py FOLDER` draws the Earth in the same
  hexes and colours. Look at several seeds side by side with it after any change to the generator.
- The game draws every hex as a column at its real height, traced per pixel in `hex_map.gdshader`. `main.gd`'s `pick` and
  `to_screen` do the same maths for the mouse: change them together, and `drive.gd` checks they agree.
- Painted land gets a height that suits it: `TerrainRules.Reshape` and `STANDS` in `hex_world.gd` must match.

## Running the game

```
godot --headless --path godot --import        # once
godot --path godot -- --world FILE
```
