# Hex Zoom

A hex planet where every hex opens into 7 smaller ones. Three versions live here:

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
- A world file is only a seed, a radius and edits. Changing the hashing in `HexWorld`, the tables in `Terrain.cs` or
  the numbering in `Planet` changes every existing world.
- The Godot game has its own copy of the planet and terrain. Change both, then run `python godot/tests/parity.py`.
- Tests: `dotnet test dotnet/HexZoom.Net.sln`, and `godot/tests/drive.gd` plays the real game (give it a world copy).

## Running the game

```
godot --headless --path godot --import        # once
godot --path godot -- --world FILE
```
