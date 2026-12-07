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
- Start with `info`, then `map --level 1 --show region` for where the level 1 hexes are, then `look <address>`.
  `at <latitude> <longitude>` finds the hex somewhere, which is the easy way to act on "in the north".
- To see the planet, `render --out something.png` and open the image. Add an address to see the globe from there.
- Addresses: `9-364` is level 1 hex 9, then petals 3, 6, 4. A shared prefix means "inside the same hex".
- Each level has 12 five-sided hexes with one petal digit missing, so not every address exists.

## Changing the code

- `HexZoom.Core` must stay netstandard2.1 and C# 9 with no packages, so it can be dropped into Unity.
- A world file is only a seed, a size and edits. Changing the hashing in `HexWorld`, the tables in `Terrain.cs` or
  the numbering in `Globe` changes every existing world.
- The Godot game has its own copy of the globe and terrain. Change both, then run `python godot/tests/parity.py`.
- Tests: `dotnet test dotnet/HexZoom.Net.sln`, and `godot/tests/drive.gd` plays the real game (give it a world copy).

## Running the game

```
godot --headless --path godot --import        # once
godot --path godot -- --world FILE
```
