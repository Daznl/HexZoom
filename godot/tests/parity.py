"""Checks the Godot game and the hexzoom command agree on every hex.

    python godot/tests/parity.py

Needs godot on the PATH, and dotnet/HexZoom.Net.sln built in Release.
"""
import pathlib
import re
import subprocess
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
HEXZOOM = ROOT / "dotnet/HexZoom.Cli/bin/Release/net9.0/hexzoom.exe"
EDITS = [["0", "biome=Water"], ["0-2", "land=Peak"], ["0-21", "biome=Desert"], ["3", "altitude=High"],
         ["4-1", "highlow=Low"], ["5-666", "land=IceCap"], ["6-12", "biome=Plains", "altitude=Low"]]


def run(*command):
    return subprocess.run([str(c) for c in command], capture_output=True, text=True, encoding="utf-8", check=True).stdout


def from_hexzoom(world):
    text = run(HEXZOOM, "map", "--depth", "3", "--world", world)
    # The key is the last line. It's two spaces between entries, each "glyph Name".
    key = {entry[0]: entry[2:] for entry in text.strip().splitlines()[-1].split("  ")}
    rows = [line for line in text.splitlines()[2:-2] if line.strip()]
    # Drawn left to right, top to bottom, so comparing in that order needs no coordinates.
    return [[key[c] for c in row.replace(" ", "")] for row in rows]


def from_godot(world):
    text = run("godot_console", "--headless", "--path", ROOT / "godot", "-s", "tests/dump.gd", "--", world)
    rows = {}
    for q, r, land in re.findall(r"HEX (-?\d+) (-?\d+) (\w+)", text):
        rows.setdefault(int(r), []).append((int(q), land))
    return [[land for _, land in sorted(rows[r])] for r in sorted(rows, reverse=True)]


with tempfile.TemporaryDirectory() as folder:
    for seed in (0, 1, 42, 999999, 2147483647):
        world = pathlib.Path(folder) / f"{seed}.json"
        run(HEXZOOM, "new", "--radius", "1", "--seed", seed, "--world", world)
        for edit in EDITS if seed % 2 else []:
            run(HEXZOOM, "set", *edit, "--world", world)
        a, b = from_hexzoom(world), from_godot(world)
        assert sum(map(len, a)) == 7 * 343, "hexzoom's map wasn't read properly"
        assert a == b, f"seed {seed}: the two versions disagree"
        print(f"seed {seed}: {sum(map(len, a))} hexes match")
