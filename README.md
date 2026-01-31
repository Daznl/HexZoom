# Hex Zoom Grid

https://github.com/user-attachments/assets/ba83ee67-b5f7-41a8-8d03-0ff6c31c4ba9

## Hexagonal Multi-Level Map System — Proof of Concept (Unity)

This project is a Unity-based proof of concept exploring a limitation found in many hexagonal-grid games: hexagons cannot contain smaller tessellating hexagons. While traditional hex-based worlds provide more natural movement and map flow compared to Cartesian grids—allowing travel in six directions and producing more organic layouts—they impose a hard limit on how much detail each tile can represent.

This system rethinks that constraint.

To achieve deep zoom without breaking tessellation rules, this project implements a multi-level hexagonal structure, where each hexagon can be “opened” to reveal a higher-resolution layer of interior hexagons. This is made possible by:

- Applying a slight rotational offset to each subsequent layer
- Expanding the parent-child radial distance by a controlled factor
- Preserving coordinate relationships across all zoom levels

The result is a scalable hex-based mapping technique capable of increasing detail as the player zooms inward—something not achievable with standard hex grids alone. The following images shows the relationship between the initial 7 hexagons and their internal children.

<img width="1061" height="1456" alt="HexZoom Explanation" src="https://github.com/user-attachments/assets/3faa74e0-a646-4372-8103-dae113e5fea6" />

## Rebuilder & Caching System

Generating a large multi-level hex map normally takes a long time — thousands of hexes need to be positioned, connected, and analyzed.
To make this fast, the project uses two systems:
### 1. HexMapCache — Saves the Map Once

- Instead of rebuilding the whole map every time, the game:
- Generates the full hex map once
- Saves all the important data to a file (coords, neighbors, borders, positions)
- Loads it instantly next time

This turns a long generation step into a quick file load.

### 2. Map Rebuilder — Instantly Recreates the Map

When the game starts (or when a map is requested), the Rebuilder:

- Clears the scene
- Instantiates each hex using the saved positions
- Restores all neighbor links and borders
- Rebuilds all 4 levels of hexes exactly as they were

No heavy calculations happen here — it’s basically plugging everything back in from a blueprint.






