"""Cuts the real Earth into as many hexes as a radius 30 world has, puts it through the generator's own land rules, and
draws it, to hold made-up worlds up against.

    py dotnet/earth/earth.py FOLDER

Downloads the data into FOLDER the first time (130 MB; keep it outside the repo: WorldClim may not be passed on), prints the
Earth's figures for Census.Earth, and draws FOLDER/earth.png in the colours of `hexzoom render`. Needs numpy and Pillow, and
dotnet/HexZoom.Net.sln built in Release. Run it after changing Classify in WorldMap.cs, and copy the figures into Census.cs.

Heights: ETOPO, from NOAA. Warmth and rain: WorldClim 2.1 averages for 1970-2000. Both at 10 minutes of arc.
Rivers: Natural Earth, the ones an atlas shows at 1:50 million.
"""
import io
import json
import pathlib
import subprocess
import sys
import urllib.request
import zipfile

import numpy as np
from PIL import Image

HEXZOOM = pathlib.Path(__file__).resolve().parents[1] / "HexZoom.Cli/bin/Release/net9.0/hexzoom.exe"
CLIMATE = "https://geodata.ucdavis.edu/climate/worldclim/2_1/base/wc2.1_10m_bio.zip"
HEIGHT = "https://coastwatch.pfeg.noaa.gov/erddap/griddap/etopo180.csv?altitude%5B(-90):10:(90)%5D%5B(-180):10:(180)%5D"
RIVERS = "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/ne_50m_rivers_lake_centerlines.geojson"
HEXES = 136759  # level 3 of a radius 30 world
ROWS, COLUMNS = 1080, 2160
DIRECTIONS = ((1, 0), (0, 1), (-1, 1), (-1, 0), (0, -1), (1, -1))  # as in HexDirection
# As in PngMap.Colour, by land number.
COLOURS = np.array([(0x18, 0x30, 0x4f), (0x3b, 0x75, 0xa3), (0x49, 0xad, 0xa6), (0xef, 0xd3, 0x92), (0xfa, 0xb6, 0x5f),
                    (0x88, 0xa9, 0x60), (0x6a, 0x97, 0x3e), (0x55, 0x80, 0x30), (0xa5, 0x8c, 0x61), (0x6a, 0x56, 0x47),
                    (0x6d, 0x77, 0x83), (0xd3, 0xf3, 0xfb), (0x40, 0x69, 0x37), (0x55, 0x57, 0x2d), (0x2a, 0x6b, 0x2a),
                    (0x9a, 0xa5, 0x8c)])


def load(folder):
    """Height, warmth and rain, north first. Warmth and rain are only known on land."""
    for name, url in (("bio.zip", CLIMATE), ("etopo.csv", HEIGHT), ("rivers.geojson", RIVERS)):
        if not (folder / name).exists():
            print("downloading", url)
            urllib.request.urlretrieve(url, folder / name)
    with zipfile.ZipFile(folder / "bio.zip") as files:
        warmth, rain = (np.array(Image.open(io.BytesIO(files.read(f"wc2.1_10m_bio_{k}.tif")))).astype("f4") for k in (1, 12))
    height = np.loadtxt(folder / "etopo.csv", delimiter=",", skiprows=2, usecols=2, dtype="f4")
    height = height.reshape(ROWS + 1, COLUMNS + 1)[::-1][:ROWS, :COLUMNS]
    return height, np.where(warmth < -1000, np.nan, warmth), np.where(rain < 0, np.nan, rain)


def river_spots(folder):
    """Spots every few km along every river, as degrees east and north."""
    spots = []
    for river in json.loads((folder / "rivers.geojson").read_text(encoding="utf-8"))["features"]:
        shape = river["geometry"]
        for line in [shape["coordinates"]] if shape["type"] == "LineString" else shape["coordinates"]:
            line = np.array(line, float)[:, :2]
            for a, b in zip(line[:-1], line[1:]):
                spots.append(a + (b - a) * np.linspace(0, 1, int(np.hypot(*(b - a)) / 0.05) + 2)[:, None])
    return np.concatenate(spots).T


def mollweide(east, north, ball):
    """Where a spot is on the Mollweide projection, which keeps areas true. In radians."""
    theta = north.copy()
    for _ in range(60):
        theta -= (2 * theta + np.sin(2 * theta) - np.pi * np.sin(north)) / np.maximum(2 + 2 * np.cos(2 * theta), 1e-9)
    return 2 * 2 ** 0.5 / np.pi * ball * east * np.cos(theta), 2 ** 0.5 * ball * np.sin(theta)


def key_at(x, y):
    """One number for the hex at a spot: hexes are 1 apart, in rows running east."""
    r = y / (3 ** 0.5 / 2)
    q = x - r / 2
    s = -q - r
    a, b, c = np.rint(q), np.rint(r), np.rint(s)
    off_a, off_b, off_c = abs(a - q), abs(b - r), abs(c - s)
    fix_a = (off_a > off_b) & (off_a > off_c)
    fix_b = ~fix_a & (off_b > off_c)
    a, b = np.where(fix_a, -b - c, a), np.where(fix_b, -a - c, b)
    return (b.astype(int) + 2000) * 4096 + a.astype(int) + 2000


def main():
    folder = pathlib.Path(sys.argv[1])
    folder.mkdir(parents=True, exist_ok=True)
    height, warmth, rain = load(folder)

    north = np.radians(90 - (np.arange(ROWS) + 0.5) / 6)
    east = np.radians(-180 + (np.arange(COLUMNS) + 0.5) / 6)
    ball = (3 ** 0.5 / 2 * HEXES / (4 * np.pi)) ** 0.5  # the planet's radius in hexes
    x, y = mollweide(east[None, :], north[:, None], ball)
    y = y * np.ones((1, COLUMNS))
    weight = (np.cos(north)[:, None] * np.ones((1, COLUMNS))).ravel()
    keys, inside = np.unique(key_at(x, y).ravel(), return_inverse=True)
    inside = inside.ravel()

    def mean(values, where):
        where = where.ravel()
        total = np.bincount(inside[where], (values.ravel() * weight)[where], len(keys))
        share = np.bincount(inside[where], weight[where], len(keys))
        return np.where(share > 0, total / np.maximum(share, 1e-9), np.nan)

    known = np.isfinite(warmth) & np.isfinite(rain)
    sea = mean(known.astype("f4"), np.ones_like(known)) < 0.5
    ground = np.where(sea, np.minimum(np.nan_to_num(mean(height, ~known), nan=-100), -1), np.maximum(mean(height, known), 1))
    place = {k: i for i, k in enumerate(keys)}
    neighbours = np.array([[place.get(k + dr * 4096 + dq, i) for dq, dr in DIRECTIONS] for i, k in enumerate(keys)])
    river = np.isin(keys, key_at(*mollweide(*np.radians(river_spots(folder)), ball)))
    table = np.column_stack([sea, ground, np.where(sea, 150, mean(warmth, known) * 10), np.where(sea, 0, mean(rain, known)), neighbours,
                             river])
    np.savetxt(folder / "earth.tsv", table.astype(int), fmt="%d", delimiter="\t")
    print(subprocess.run([str(HEXZOOM), "compare", "--earth", str(folder / "earth.tsv")], capture_output=True, text=True, check=True).stdout)

    lands = np.loadtxt(folder / "earth.tsv.lands", dtype=int)
    wide = 1400
    scale = wide / (4 * 2 ** 0.5 * ball + 2)
    tall = int(scale * (2 * 2 ** 0.5 * ball + 2))
    down, across = np.mgrid[0:tall, 0:wide]
    key = key_at((across - wide / 2) / scale, (tall / 2 - down) / scale)
    at = np.searchsorted(keys, key).clip(0, len(keys) - 1)
    picture = np.where((keys[at] == key)[..., None], COLOURS[lands[at]], np.array([24, 26, 32]))
    Image.fromarray(picture.astype("u1")).save(folder / "earth.png")


main()
