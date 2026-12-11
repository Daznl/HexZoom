"""Checks the Godot game and the hexzoom command agree on where every hex is and what's there: its land, the height of
its surface, its river and how much it carries, its resource and what the waves do there.

    python godot/tests/parity.py

Needs godot on the PATH, and dotnet/HexZoom.Net.sln built in Release.
"""
import math
import pathlib
import subprocess
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
HEXZOOM = ROOT / "dotnet/HexZoom.Cli/bin/Release/net9.0/hexzoom.exe"
EDITS = [["9", "biome=Water"], ["9-2", "land=Peak"], ["9-21", "biome=Desert"], ["3", "altitude=High"],
         ["4-1", "highlow=Low"], ["6-366", "land=IceCap"], ["7-12", "biome=Plains", "altitude=Low"], ["0", "biome=Plains"],
         ["8-3", "biome=Swamp"], ["8-34", "land=Forest"]]


def run(*command):
    return subprocess.run([str(c) for c in command], capture_output=True, text=True, encoding="utf-8", check=True).stdout


def from_hexzoom(world):
    rows = [line.split("\t") for level in "1234" for line in run(HEXZOOM, "list", "--level", level, "--world", world).splitlines()]
    return {row[0]: ((float(row[1]), float(row[2])), tuple(row[3:9])) for row in rows}


def from_godot(world):
    text = run("godot_console", "--headless", "--path", ROOT / "godot", "-s", "tests/dump.gd", "--", world)
    assert "WRONG" not in text and "ERROR" not in text, text[:2000]
    print("   ", next(line for line in text.splitlines() if line.startswith("LOADED")))
    rows = [line.split()[1:] for line in text.splitlines() if line.startswith("HEX")]
    return {row[0]: ((float(row[1]), float(row[2])), tuple(row[3:9])) for row in rows}


with tempfile.TemporaryDirectory() as folder:
    for radius, seed, edits in ((1, 0, []), (3, 42, []), (3, 999999, EDITS), (5, 2147483647, EDITS), (20, 42, EDITS), (30, 42, []), (30, 99, EDITS)):
        world = pathlib.Path(folder) / f"{radius}-{seed}.json"
        run(HEXZOOM, "new", "--radius", radius, "--seed", seed, "--world", world)
        for edit in edits:
            run(HEXZOOM, "set", *edit, "--world", world)
        a, b = from_hexzoom(world), from_godot(world)
        assert a.keys() == b.keys(), f"different hexes: {sorted(a.keys() ^ b.keys())[:10]}"
        for address in a:
            assert a[address][1] == b[address][1], f"{address} is {a[address][1]} in hexzoom but {b[address][1]} in Godot"
            assert math.dist(a[address][0], b[address][0]) < 0.003, f"{address} is in different places"
        print(f"radius {radius}, seed {seed}: all {len(a)} hexes match")
