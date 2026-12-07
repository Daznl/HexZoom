"""Checks the Godot game and the hexzoom command agree on where every hex is and what's there.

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
         ["4-1", "highlow=Low"], ["6-366", "land=IceCap"], ["7-12", "biome=Plains", "altitude=Low"], ["0", "biome=Plains"]]


def run(*command):
    return subprocess.run([str(c) for c in command], capture_output=True, text=True, encoding="utf-8", check=True).stdout


def spot(latitude, longitude):
    a, b = math.radians(float(latitude)), math.radians(float(longitude))
    return math.cos(a) * math.sin(b), math.sin(a), math.cos(a) * math.cos(b)


def from_hexzoom(world):
    rows = [line.split("\t") for level in "1234" for line in run(HEXZOOM, "list", "--level", level, "--world", world).splitlines()]
    return {address: (spot(lat, lon), land) for address, lat, lon, land in rows}


def from_godot(world):
    text = run("godot_console", "--headless", "--path", ROOT / "godot", "-s", "tests/dump.gd", "--", world)
    assert "WRONG" not in text and "ERROR" not in text, text[:2000]
    print("   ", next(line for line in text.splitlines() if line.startswith("LOADED")))
    rows = [line.split()[1:] for line in text.splitlines() if line.startswith("HEX")]
    return {address: (spot(lat, lon), land) for address, lat, lon, land in rows}


with tempfile.TemporaryDirectory() as folder:
    for size, seed, edits in ((1, 0, []), (2, 42, []), (2, 999999, EDITS), (3, 2147483647, EDITS)):
        world = pathlib.Path(folder) / f"{seed}.json"
        run(HEXZOOM, "new", "--size", size, "--seed", seed, "--world", world)
        for edit in edits:
            run(HEXZOOM, "set", *edit, "--world", world)
        a, b = from_hexzoom(world), from_godot(world)
        assert a.keys() == b.keys(), f"different hexes: {sorted(a.keys() ^ b.keys())[:10]}"
        for address in a:
            assert a[address][1] == b[address][1], f"{address} is {a[address][1]} in hexzoom but {b[address][1]} in Godot"
            assert math.dist(a[address][0], b[address][0]) < 0.001, f"{address} is in different places"
        print(f"size {size}, seed {seed}: all {len(a)} hexes match")
