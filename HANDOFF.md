# Handoff: Hex Zoom, map art

**Written:** 2026-12-11, by Claude (Opus 5.5).
**Repo:** `C:\Users\danie\Desktop\Gamemaker\HexZoom` (GitHub `Daznl/HexZoom`).
**Branch:** `map-art`. The owner approved this stage ("Looks good"), so `main` was fast-forwarded to it and pushed. Per
the owner's rules, `main` only gets finished stages; start the next on a new branch from `main`.
**Engines:** Godot 4.6.3 standard build at `C:\Tools\Godot`, .NET 9 SDK. Python is `py` on this PC (`python` is the
Microsoft Store stub).

**How the owner works:** they say what they want, Claude explains and proposes a plan, they approve it, then Claude
builds. Show pictures of their own world (`hexzoom render`, before and after of the same spots, side by side) before
asking them to look in the game, and open the game for them with the launcher in section 2. They judge by eye; a
technical fix that looks "forced" gets rejected.

## Before anything else: poles were tried and dropped (2026-12-09)

After the islands stage, a "sun" stage gave the planet a north and a south pole with climate belts. The owner had it
**removed entirely**; `main` never had it. The work is kept, unpushed, on the local branch `sun-stage` (ring poles in
`2383f36`, point poles in `c2c5672`, latitude from distances to the poles in `a677d61`, pole markers in `fbd032c`;
its HANDOFF.md tells the whole story).

Why it can't work as the owner wants: every hex has 6 neighbours, so the map is a doughnut (a hexagon whose opposite
edges join), only drawn as a ball. On it every hex has **two** furthest points, so a north pole, a south pole and a
third point X are all equally far apart. X lands on the equator as a big hot spot where the equator crosses itself,
the caps and belts come out as triangles, and from the south pole the north pole is 20.5 level 1 hexes away in three
directions but 41 (through X) in the opposite three, where a real ball of that size would give 26.4 every way. A pole
ring instead was rejected ("it is a sphere"). Reshaping hexes doesn't help: the neighbour count, not the shape, makes
it a doughnut. The owner understood this from a picture of the map laid out flat with its copies tiled round it.
Only two things would give real poles, and neither was chosen: a map that wraps only east-west with the poles at its
top and bottom edges (a fixed globe; squeezed hexes near the poles, no walking over them, a big rewrite), or 12
pentagons (against the owner's rule). Don't propose poles again unless the owner asks.

## 0. Where things are

**Nothing is half done.** Everything is approved and on `main`, pushed.

**Next, offered to the owner and not answered yet** (ask which; none is started):

0. **Things on the hexes.** The owner said things "will eventually be placed on them" (not what: ask). The art is kept calm for it, and resource
   icons sit off to one side so the middle is free. Nothing exists for it yet in the world file or the game. Wide rivers can cover nearly
   half of a hex's middle, so placed things will need to know about `flows` and `rivers`. New kinds of hex (volcano, canyon, reef, savanna) were also
   mentioned to them; those need the generator to know where they go.
   **Waterfalls** are done as far as Claude knows. The owner's `TODO.md` (theirs, not committed; leave it alone) still lists them, so
   ask whether it can be ticked off. Falls show best when the view is turned to face the cliff.
1. **Switch their `world.json` to radius 30** (ask first, keep a backup). The map they approve everything on is
   `..\HexZoomWorld\preview-radius30.json`, the same seed at the bigger size; `Play.cmd` still opens the radius 20 one, which
   looks different (5 zones, not 8, and its wet and dry continents swapped in the oceans stage). Names and edits carry over.
2. **How tall the land stands.** They were asked to try `-` / `+` and say what looks right; "looks great" was the answer, so
   `LIFT` stays as it is unless they say.
3. **Rivers on flat land** run side by side in straight parallel lines instead of joining up (section 6.2, item 2).
4. **More of the 3D map** (section 6.1), and **loading time**, ~11 s at radius 30 (section 6.2, item 5).

### Map art (approved, this stage)

The owner: "Add more variety but make sure that they are not so extreme as to not allow things that will eventually be placed on them.
Remake the rivers and everything else to make this a very attractive map". Only the drawing changed: no world is different.

- **Pictures:** 4 for each land, picked by the hex's number (`picture_of`, `chance`; `VERSIONS` in both `main.gd` and the shader). Four PixelLab
  sheets of 16 (60 generations), ids `b94e5ab0-17c8-45fb-96eb-8ecc9890a243`, `8f041730-5733-4f25-ada4-d4b9c3afa5f0`, `7a5345f4-ef2e-4b5c-9d61-8f2f27c5c151`,
  `fe53d2bc-ff3a-44bd-a91a-a21c8d5152ef`. `art-source/make_art.py` gives each land its colour and evens out the contrast. Forest and
  jungle with a clearing in the middle were tried: from further off they were a field of dots, so a mirrored picture replaced them.
- **Rivers** (`river_at`, `draw_river`): curves, not straight lines. Every branch bends to the lowest side of its hex, so they join like real
  ones, and they cross sides at a spot both hexes work out (`crossing`). Streams stay thin until they join. Banks, gravel, green strips in
  dry land, ripples running downhill. The wandering inside a hex can't be much sharper, or the river folds over itself.
- **As wide as their water** (asked for next: "increase the width of the river on that tile based on the amount of water flowing into it ... as well as
  larger waterfalls"): the generator now keeps each river hex's flow, `Flows` / `flows`, one byte, 16 steps per doubling (`FlowCode`). It
  rolls no dice and changes no world (checked: `list` is the same as before on seeds 42, 7 and 99, radius 30). `river_wide` in the shader turns it into a
  width: flow to the power 0.43, levelling off at nearly half a hex (flows run from 600 to 3 million). Where two hexes meet, both use the smaller of
  their flows, so it's the same on both sides. Falls spread as they drop and dig a pool, by flow and height; the widest rivers have islands and
  mouths fade into the sea. The 4 sizes are still there, for `look` and for how pale a stream is. `hexzoom render` still draws those.
- **Waterfalls:** `draw_wall` draws the fall and `splash` and the pool in `river_at` its foot. Steps under about a tenth of a hex are only ripples.
- **Edges between lands** are ragged where the ground is level. Borders are much fainter, but still thicker between bigger families.
- **Resources** are pixel icons off the middle of the hex (drawn in `make_art.py`), hidden when hexes are under ~12 px.
- Cliffs have a ragged fringe and uneven layers, shadows are cool and sunlight warm, light moves on the sea.
- Verified: `dotnet test` 42/42, `parity.py` all hexes match on 7 worlds (flows too), `drive.gd` ALL PASSED. Frames at 2560x1400 up to about 15 % slower
  than at the first map art commit where many rivers show, the same elsewhere (measured with another game window open, so only the comparison counts). `hexzoom render` and `earth.py` keep their own, older colours. Pictures: `..\HexZoomWorld\preview-art.png`
  and `preview-rivers.png`.
- Good spots for waterfalls: 1773-206 and 1773-260 (turn 2.7), 836-421 (turn 3.7); the biggest rivers: 171-651, 2696-340.

### Coasts (approved, the stage before this)

The owner asked for "nicer beaches using some sort of wave effect ... a wave map generation stage in the water stage that does weathering and
also creates beaches and cliff just like the real world does", approved a plan in two steps, and after both said "That looks great". After step 1
alone, the generator, they asked "by beaches do you just mean shallow water? because I don't see sandy beaches": only whole Sand hexes
showed. Lesson: don't ask them to judge something the game doesn't draw yet.

**How it's drawn:**

- `draw_shore` in `hex_map.gdshader`, from `draw_top`, for any hex beside a different water or a shore. It works from the distance to the nearest
  land/sea border (only neighbours matter within half a hex). Sand lies on both sides of it, only on the sea side under a cliff (land 40 m up or more).
  Sand, waves and water colour blend across borders by distance, so nothing steps from hex to hex. Waves wash up and down the sand, and lines of foam roll
  in (hidden under ~14 px a hex). Close up it's snapped to the art's pixels.
- The sand and wave bits travel in the top 4 bits of `extraN`'s resource byte. Only sea hexes' bits are used.
- `Shores` now covers levels 1-2 too, for sea hexes: summed up in `SumUp` from the level 3 sea inside.
- `ShallowWater.png` is now `Water.png` recoloured turquoise, so no shore is painted in it. The old one is in git before this stage.
- Neighbours are only looked up within reach (40 px or half a hex). Frames: 1280x800 about the same (4-6 ms); 2560x1400 over the sea about 16-17 ms, against 12-16
  before (timings there vary from run to run). The game halves its smoothing if frames stay over 20 ms.

**The generator:**

- `WearCoasts` / `_wear_coasts` was replaced, in the same place in the water phase (section 5, step 7), and `ShapeShores` shapes level 4. `Shores` holds
  sand, waves and cliffs. The old beaches were a 1 in 3 roll on warm low shores.
- Six seeds: beaches 31 % of the coast (Earth 31, Luijendijk 2018), cliffs 44 % (Earth 52, Young & Carilli 2019). "Cliff" here means a shore
  at least 40 m high (`CliffLow`) with strong waves, so the two cliff figures aren't measured quite the same way. Both are in `hexzoom compare`.
- Found on the way: without waves closing in on land that sticks out, tiny islands went from 8 to 20 per world, which the owner doesn't want. Fixed at
  the cause; now about 8 again. **Check that after any change here.** Silting up was added because the waves ate too much low coast (plains).
- `compare` no longer counts the generator's beaches as desert, as the Earth's hexes are too big to
  show any. The Earth's own figures were recounted without the old dice-roll beaches (desert 12.2 -> 12.0 %).
- Climate zones stay put on the owner's world and on seeds 7 and 42. Plains 31.1 -> 30.2 % (Earth 32.8).
- Pictures: `..\HexZoomWorld\preview-coasts.png` (the owner's world, before and after: 718-200, 338-300, 41-400, 718-20) and `preview-waves.png`.
- About 1-2 s more to load at radius 30 (10 -> 11-12 s).
- Verified: `dotnet test` 42/42, `parity.py` all hexes match on 7 worlds, `drive.gd` ALL PASSED.
- If the shore or wave bits change, `--show waves` is the quickest way to see them.

### Gorges (approved, before that)

The owner asked whether plateaus would make gorges "slightly more significant". Measured: at level 3 valleys are already as deep as the
Earth's, but a level 3 hex (~60 km) is wider than any gorge. A level 4 hex (~23 km) fits one, and there `AddDetail` put rivers at the level 3
average height, only 27-44 m below their banks. The owner said yes to cutting them on level 4.

- `RiverBeds` / `_river_beds` (section 5, step 10) gives each river a bed with an even slope, gentler the more water it has, worked
  back upstream from every drop. So gorges form where rivers leave plateaus or cross ranges, deepest at the edge, and plains aren't cut.
- Six seeds: over 500 m up the typical river lies 140-260 m below its banks (was 28-44), a tenth of them over 440-520 m, about 0.5 % over
  1000 m. Under 200 m up nothing changed (2-5 m). Gentler or deeper: `GorgeCut`, `GorgeSlope`, `GorgeMost`.
- Levels 1-3, water and climate don't change. Land types beside a gorge go by the ground as it was without it (`uncut`), or every rim would turn
  into Hill or Mountain. A few hundred gorge floors turn to warmer land (forest, jungle).
- Found on the way: where rivers crossed a lake's shore they ran uphill, as the shore leant to the lake's bottom. Fixed, and the river test
  now checks that no river climbs on level 4 either.
- Streams aren't cut, so they fall into gorges from the rim: good places for the owner's waterfalls.

Verified: `dotnet test` 40/40, `parity.py` all hexes match on 7 worlds. `drive.gd` said 2 FAILED once (which ones wasn't captured), then ALL PASSED
three times running; the same one-off as in the mountain rivers stage, probably the real pointer. Picture: `..\HexZoomWorld\preview-gorges.png`. Good
spots, level 4: 1842-020 (plateau to sea), 2721-451 (below a lake), 1550-015.

### Plains and plateaus (approved, before that)

The owner: "make sure there are plains and plateaus similar to real life ... the current level is still quite flat ... I am not
looking for extremes". The real Earth, cut into our hexes, showed what was wrong: our heights were about right overall, but all our high
ground was steep (above 3.5 km the relief round a hex was 2,500 m, against Tibet's 665 m), so thin ranges stood straight up out of
land that was the same lumps everywhere. Earth has broad high country, and dead flat lowlands between.

- New last step of the land phase, `LevelLand` / `_level_land`, right after the sea is poured in (section 5, step 4). Three causes: old crust
  wears flat or stays hilly, crust thickened by a collision spreads into a tableland behind the range, and the mantle lifts
  whole countries. Debris makes plains at the foot of ranges. Ranges are worn a little (900 per thousand), so peaks are calmer.
- It only touches ground above the sea, and leaves hollows below it alone. **Keep that:** raising hollows moved the middles
  `PlaceZones` finds and swapped the wet and dry continents on the owner's map. As it is, coasts and all climate zones stay put on
  the six seeds tried.
- `hexzoom compare` now counts plains, plateaus, hills and mountains. Averages of six seeds, before -> after (Earth): plains
  25 -> 32 % (33), plateaus 17 -> 12 % (11), of those over 1000 m 1.7 -> 3.5 % (3.4), hilly 22 -> 28 % (30), half the land below 410 -> 372 m (364).
  Forest, hills and highland came out closer to the Earth too. Still off: Mountain 6-11 % of the land (5), a little more than before.
- Rivers went up by about a point to 18-22 %. The owner doesn't want more; raise `SourceFlow` if they mind.

Verified: `dotnet test` 40/40, `parity.py` all hexes match on 7 worlds, `drive.gd` ALL PASSED. Pictures: `..\HexZoomWorld\preview-plateaus.png`
(the game, before and after) and `preview-heights-earth.png` (height maps beside the Earth's). Good spots in the approved map: 1425-21 and
2349-53 (lifted plateaus), 486-53 (tableland behind a range), 515-45 (plain).

### Rivers from the mountains (approved, before that)

The owner asked why water mostly doesn't flow from the tops of mountains. A river needed 12,000 mm of rain from upstream, about 14
hexes' worth, and nothing drains into a summit, so none of 353 summits had one and rivers typically began at 244 m.

- The first try started a stream on any steep hex and wherever ice ended. The owner: "way too many". They were right: 46 % of the
  land over 1500 m had one.
- So the real Earth was measured: Natural Earth's 1:50 million rivers on our hexes, now in `earth.py` and `hexzoom compare`. 14 % of
  the land that isn't ice has a river, and 16 % of it over 1500 m. An atlas shows few rivers but follows each up to its source, and
  `RunRivers` now does the same (section 5, step 8). Six seeds give 17-20 % overall and 13-22 % over 1500 m, a little over the
  Earth. The owner approved this amount: **don't add streams back**. If it ever needs fewer, raise `SteepFlow` or `SourceFlow`.
- Most single peaks have no stream of their own, and the owner was told. They chose that ice has no rivers, only where it ends.
- River sizes moved up one to make room for thin, pale streams (size 0); the old biggest size hardly ever occurred.
- Level 3 heights, lakes and land types didn't change. About 1 % of level 4 hexes did, as a stream smooths the ground under it.

Verified: `dotnet test` 40/40, `parity.py` all hexes match on 7 worlds, `drive.gd` ALL PASSED. Two oddities, each seen once and never
again: `drive.gd` failed 4 mouse checks (probably the real pointer), and headless Godot crashed starting `parity.py` (exit
3228369023). Run them again before looking for a bug. Picture, first try on the left: `..\HexZoomWorld\preview-mountain-streams.png`.

### Hover families (approved, before that)

Hovering a hex also lights its cousins (same grandparent) more faintly than its siblings, and outlines the level 2 hex it's in
(violet) and the level 1 hex (orange-red). `outline()` and `FAMILY` (the colours) in `hex_map.gdshader`. Picture:
`..\HexZoomWorld\preview-borders.png`.

### The 3D map (approved, before that)

The owner asked how altitude worked, then to "see this altitude on a 3 dimensional map". Every hex stands up from the ball as a
column to its real height, with cliffs, cast shadows and rivers falling down the sides, and the view tilts and turns. How it
works is in section 3. Known and told to the owner: a painted peak is an honest tower (4.5 km, over 5 level 4 hexes tall) when
only one small hex is painted, and painting while tilted hits a new tower's side, so hexes behind it can't be reached until the
view is turned or `T` is pressed. Level 1 looks nearly smooth, because its heights are averages of what's inside.

Verified: `dotnet test` 40/40, `parity.py` all hexes match on 7 worlds, `drive.gd` ALL PASSED (it now tilts, turns and checks
the screen maths at each). At 1280x800 frames take 2-6 ms on the owner's RX 9070 XT, at 2560x1400 2-23 ms. Not tried on any
weaker graphics card. Picture: `..\HexZoomWorld\preview-3d.png`.

### Clean oceans (approved, before that)

The owner: the islands fix "created
small patches of shallow water that stand out". Every world had 100-145 patches of lighter water in open ocean, in dashed
lines along the plate edges. Two causes, both fixed in the land phase (section 5, step 3):

- Mid-ocean ridges were narrow rough walls capped 1 km down. Now they are smooth swells about 2.5-3 km down that sink away
  over 8 hexes, as the real ones do. The cap (`RidgeTop`) is gone.
- Island arc volcanoes were sprinkled singly, most too low to surface. Now they stand only along stretches where molten rock
  wells up (`MagmaSalt` noise over `ArcQuiet`), tall enough to make island groups; the rest of the arc lies deep.

Now 3-6 patches per world, and fewer 1-2 hex islands than before. `hexzoom compare` counts them. The Earth has 135, mostly lone
seamounts, so this is cleaner than the Earth **on purpose**: don't tune it back. Continents and climate zones stayed put on the
six radius 30 seeds tried; on the owner's radius 20 world the wet and dry continents swapped (a near tie in `PlaceZones`).
Picture: `..\HexZoomWorld\preview-oceans.png`. Not touched: the mix of turquoise and blue hexes along coasts, where the shelf
is a patchwork; the Earth's is a turquoise band with a thin blue rim.

Verified: `dotnet test` 39/39, `parity.py` all hexes match on 7 worlds, `drive.gd` ALL PASSED.

### Bigger worlds and climate zones (approved, before that)

The owner asked for a bigger world so zones aren't next to each
other, zones made of 7 level 1 hexes (one and the 6 round it) at the middle of each landmass, realistic deserts instead of
deserts everywhere, and to **always compare with the real Earth**.

- New worlds have radius 30 (2,791 level 1 hexes, 2.2 times as many as before). Section 5, step 6 says how zones work. Their
  middles are 8 or more level 1 hexes apart on the seeds tried.
- This replaced `e333ebe`'s three climate areas (hot pool, cold pool, wet area).
- `hexzoom compare` and `dotnet/earth/earth.py` are new (section 2). What comparing showed, each fixed at its cause:
  hollows below sea level got no rain and silted up into dunes, which put desert specks in jungles; land was 1.7 times too
  wet and 6 C too cold; cold air carried as much water as warm, so cold lands were buried in ice; the land rules made
  Siberia an ice sheet.
- The owner then asked for one dry, one cold and one wet zone and the rest normal. So worlds have less desert (4-8 % of the
  land on six seeds, against 12) and often less ice than the Earth **on purpose**: don't tune that away to match `compare`.
  Mild zones can still have a smaller rain-shadow desert; seed 7 has the most noticeable one.
- Still unlike the Earth: about twice the grassland, too few hills and swamps.
- The owner liked it, but saw "a giant canyon" of sea cutting continents in half: **rifts**. The rift profile sank the whole
  plate edge ~1 km in a straight trench 4 hexes wide, so the sea ran in from end to end. Now (`RiftLift`) a rift is a broad
  bulge with a narrow valley that wanders up to 3 hexes off the plate edge, deep in some stretches, like East Africa's. Its
  floor isn't silted up, so it holds small lakes. Other edge kinds and the dice are unchanged. Zone
  middles were made steadier at the same time (section 5, step 6).
- **The owner's world file is untouched** (radius 20), but it's drawn differently since. Its three named places are
  in the sea at either size, as they were before.
- Pictures beside it, all made by Claude: `preview-zones.png` (the approved map), `preview-rift.png` (the sea canyon before
  and after). `preview-compare.png` is out of date, from before the rift and zone changes.

Verified: `dotnet test` 39/39, `parity.py` all hexes match on 7 worlds including radius 30, `drive.gd` ALL PASSED.

**The stage before (on `main`):** Natural islands, approved. The owner pointed at ocean hexes holding "just a couple dots of land due to
the tectonic plates". Each world had 60-90 land patches of 1-5 level 3 hexes: tips of one-hex-wide plate-edge
profiles (island arcs, mid-ocean ridges) and hotspot cones, and noise bumps just off coasts.

- A first fix (`f6a5a99`, reverted in `30235ae`) grew tall specks into stamped 19-hex islands and sank low ones. The
  owner: "that looks terrible and very forced". Lesson: shape the ground and let the sea decide; never stamp results.
- What's built (`1ce4d3d`), as the owner asked, in two phases: **land first, then water**, with no extra stages:
  - Land: hotspots build chains of broad overlapping volcanic domes that get lower with age (a big ragged island,
    smaller ones, seamounts); island arcs are a broad underwater ridge with volcanoes here and there on the crest;
    mid-ocean ridges stay at least 1 km down. Section 5, steps 3-4.
  - Water: after river erosion, waves wear down low land that sticks out to sea, more slowly on volcanic rock
    (`WearCoasts`). Section 5, step 7.
  - Rivers on dead-flat ground used to zigzag (the drain queue was last in, first out); it is now first in, first out.
- Result: 6-11 islands of 1-2 level 3 hexes per world (tall volcano tips) instead of about 50; no near-shore specks.
  (The lighter-blue dashes this left in open ocean were cleaned up later, see the top.)
- **Every world changed, including the owner's**; its names and edits are kept.

Verified: `dotnet test` 36/36, `py godot/tests/parity.py` all hexes match on 5 worlds, `tests/drive.gd` ALL PASSED;
the owner looked in the game and approved.

**Earlier stage (on `main` before this):** worlds made the way a real one is, rock first, then water (section 5).

## 1. The project in one paragraph

A hex planet where every hex opens into 7 smaller ones, 4 levels deep. Every hex is an identical hexagon: the map is a
hexagon with opposite edges joined, only drawn as a ball. A world file holds only a seed, a radius and hand edits.
Continents, seas, islands, lakes, biomes and mountains come from a generator (after the owner's 2D map generator in
`..\2d-map-generator`) on the level 3 hexes; level 4 adds detail and levels 1-2 sum up. New worlds have radius 30 (2,791 hexes on level
1, 957,313 on level 4). There are three versions: `Assets/` (old Unity proof of concept, untouched, the owner's
original design), `dotnet/` (library, `hexzoom` command, tests) and `godot/` (the playable game). The .NET and Godot
versions must produce identical worlds.

## 2. How to run

```sh
cd /c/Users/danie/Desktop/Gamemaker/HexZoom
dotnet build dotnet/HexZoom.Net.sln -c Release          # parity.py runs this build: rebuild after Core changes
dotnet test dotnet/HexZoom.Net.sln                       # 42 tests, ~50 s
HZ=dotnet/HexZoom.Cli/bin/Release/net9.0/hexzoom.exe
$HZ new --seed 42 --world w.json                         # radius 30 unless --radius is given
$HZ info --world w.json                                  # sea share, heights, weather, lakes, rivers, lands, resources, plates
$HZ render --out map.png --level 2 --world w.json        # best overview of the generated map
$HZ render --out t.png --level 2 --show warmth --world w.json   # also --show rain (or height)
$HZ compare --world w.json                               # its figures beside the real Earth's: do this for several seeds
py dotnet/earth/earth.py FOLDER                          # the Earth in our hexes and colours, FOLDER/earth.png (downloads 130 MB once)
$HZ find Peak --level 2 --near 94 --world w.json         # where the mountains are

py godot/tests/parity.py                                 # Godot vs hexzoom, 7 worlds, ~2 min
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

**Screenshots for checking the look:** `godot/tests/shot.gd` saves the real game from chosen places and times the frames:

```sh
$G --path godot -s tests/shot.gd -- --world COPY.json --out FOLDER peaks:206-030:3:40:1.1:0.9   # name:hex:level:hex px:tilt:turn. --hover hovers the middle hex
```

Good spots in the approved map (`preview-radius30.json`): 206-030 (a range by the sea, the best for heights), and the zone middles
332 (jungle), 2070 (desert and mountains), 1459 (ice) and 2545 (mild, snowy ranges).

**The owner's world:** `..\HexZoomWorld\world.json` (`Play.cmd` opens it). Named places Greenhollow 4-000, Eastmark
1-000, Old Watch 0-250. Never run the drive test on it (it paints and renames): copy it first.

## 3. Controls and drawing (Godot, `main.gd` + `hex_map.gdshader`)

- **E / Q** change `level` (1-4). Nothing else moves. **Wheel** zooms (`zoom_by`, eased, anchored under the mouse),
  from "whole planet fits" (`_whole_planet_px`) to deepest hexes ~320 px. **Drag / WASD** roll the planet. **Right-drag, R / F
  or the arrow keys** tilt and turn it (`orbit`), **T** looks straight down with north up and back, **- / +** make it flatter
  or taller (`relief`, not saved). Click inspects, Ctrl+Z undoes, Esc clears. The game starts on level 1 with the whole planet
  showing and slowly spinning.
- **Space** is in level 1 hexes from the ball's centre: +z comes out through `cam`, +y is away from us when tilted, +x right.
  The flat map is laid round the ball from `cam` outward (azimuthal equidistant): `spot_of` / `_over`. The camera is
  orthographic. `leaning()` is the real tilt: at most 0.45 radians with the whole planet showing (there it would only roll it, and
  the map stretches badly past the horizon), 1.2 close up. The screen's middle is the ball's centre from far away and its
  surface at `cam` close up (`pivot` = `_nearness()`).
- **Columns, traced per pixel** (`follow` in the shader): each line of sight starts above the tallest top and goes from each
  hex straight to the next one it crosses, until it's under one's top: above the top at the way in means it hit the top,
  otherwise the side. Over level 2 hexes it's well above (`roofs`: the highest top in and around each) it skips a whole
  one at a time. A second line towards the sun makes the shadows. `pick()` in `main.gd` does the same for the mouse (without
  the skipping) and gives east, north and height; `bring()` puts something picked at a screen point, exactly; `to_screen()`
  is the way back. Change these together; `drive.gd` checks they agree.
- **Height scale:** `LIFT` x `ball` per metre, the same on every level, so mountains don't move when the level changes. An 8 km
  peak sticks out 4 % of the ball's radius, about 35 times the real Earth's.
- **Smooth edges:** 4 looks per pixel (`samples`); `_process` halves that if frames stay over 20 ms for 2 s.
- **Drawing a hit:** `draw_top` (art, `draw_shore`'s sand and surf, borders, river, resource, hover) or `draw_wall` (layers of rock at the same heights all
  over the planet, the land's colour hanging over the edge, a waterfall where a river crosses that side).
- **Textures per level** (hex n at `(n % 2048, n / 2048)`): `landN` (R8, the land, re-sent after every edit),
  `extraN` (RGB8: river byte, resource and shore bits, flow; sent only when the generated world changes, `_sent_map`) and `heightN` (RGBA8: the
  bytes of the surface height in metres, straight from a PackedInt32Array; re-sent after edits). Plus `roofs`. 14 samplers
  with the art; the compatibility renderer allows 16.
- **Rivers and resources:** a river byte is bits 0-5 for the sides it crosses and bits 6-7 for its size (stream, river,
  big, great). Streams are drawn paler, or they don't show on dark rock, and fade out sooner from far away. How they're drawn: `river_at`. Resource icons only on levels 3-4 (levels 1-2 store
  the best resource inside, which would be on nearly every hex).

## 4. Architecture

```
dotnet/HexZoom.Core/            netstandard2.1, C# 9, no packages (must still drop into Unity)
  Hex.cs                        axial hex maths, petals, spiral numbering
  Planet.cs                     wrapping, positions, NumberOf(cell), NeighbourTables(deepest) (same as planet.gd's)
  WorldMap.cs                   the generator (section 5): Lands/Heights/Surfaces/Waters/Temperatures/Rains/Rivers/
                                Resources for levels 1-4, Plates, Downstream; LandAt/GroundAt for any level
  HexWorld.cs                   TerrainAt (edits over the map), GroundAt, LandsOn(level), BiomeAt, Vote (smoothing)
  Terrain.cs                    Biome/Land/Resource/WaterKind enums, Ground, BiomeOf/AltitudeOf, Overview and Weights
  Pathfinder.cs                 paths over TerrainAt
dotnet/HexZoom.Cli/             hexzoom command; list/find/render read whole levels through LandsOn
godot/
  planet.gd                     number-based, stores nothing per hex; neighbour_tables(deepest) for every level
  world_map.gd                  line-for-line copy of WorldMap.cs
  hex_world.gd                  edits over the map, level by level, into packed arrays; ground(hex); _smooth/_vote
  hex_map.gdshader              the whole map, per pixel (see section 3)
  main.gd                       view, input, UI; uploads land, river/resource and height textures
  art/*.png                     PixelLab set, 4 per land; art/icons the resources (made by art-source/make_art.py)
  tests/drive.gd                plays the real game: zoom, levels, hover, select, name, paint, undo, drag, reload
  tests/dump.gd, parity.py      every hex on every level, Godot vs hexzoom
```

**Hex numbers:** a level 1 hex's number is its spiral index, and hex n's children are 7n to 7n + 6 in petal order.
`9-364` is ((9*7+3)*7+6)*7+4. Petal digits don't change when a hex is slid by a whole period, so only the level 1 hex
is wrapped. **Neighbour table** (`Planet.neighbours_on`): a hex's neighbour in direction d is either a sibling or child
q of its parent's neighbour in direction e, from a 7×6 table worked out with `Hex.parent`/`Hex.petal`; only level 1
needs real wrapping.

## 5. How a world is made

### The generator, `WorldMap` / `world_map.gd`
All on the level 3 hexes (136,759 at radius 30), all whole numbers, in this order. Sequential choices use one SplitMix64
dice stream seeded `Mix(Mix(Mix(seed) ^ 0x6E0106) ^ 0xD1CE)`; per-hex randomness uses `Hash(Salt(k), n)` so it doesn't
depend on order. Smooth noise (`Noise`) adds random values level by level from level 1 down, blurring twice at each.
1. **Plates** (`GrowPlates`): `clamp(isqrt(n)/16, 4, 24)` seeds, shared breadth-first queue, each its own growth chance;
   each drifts on one of 12 headings at speed 1-5.
2. **Continents** (`GrowContinents`): 2-8 spread-out middles grown through one queue along fertility noise to 40-47 %
   of the planet, ignoring plates.
3. **Height** (`Raise`): continents -150 m at the shore rising 100 m a step to 350 m, ocean floor -2000/-3300/-4200 m
   by distance from a continent, plus noise. Each plate-edge hex takes the neighbour across it that presses hardest;
   every hex feels the nearest edge of its own plate (up to 8 steps) through a height profile per edge kind
   (`Profiles`: collision, Andes-type coastal range, trench, island arc, rift, ridge, passive), scaled by how hard
   the plates press and, if up, by ruggedness noise (but not mid-ocean ridges, which are smooth swells staying 2.5-3 km
   down). The island arc profile is a broad, deep underwater ridge. Then
   **volcanoes** (`Dome`, round parabolic domes measured by true distance, overlapping by max): 1 + plates/5 hotspots,
   each a chain of 5 volcanoes 3 hexes apart trailing behind its plate, the youngest 4500-7500 m over the floor and
   each older one a fifth lower (so the chain goes island, smaller islands, seamounts); each volcano is 2-4 domes of
   radius 3-4, the extra vents 1-2 hexes off and 60-100 % as high. Along island arc crests (edge distance 1), where
   `magma` noise is over `ArcQuiet`, up to 35 % of hexes get a dome of radius 3-4, 3400-5700 m. Hexes under any dome are `_volcanic` (hard rock).
4. **Sea level** (`FillWithWater`): 66-72 % of hexes end up below it; that level becomes 0.
   That ends the **land phase**; everything after is the **water phase** working on it (the owner's rule: build the
   land first, then the water; don't add stages in between). Islands come only from the land's shape: there is no
   step that stamps or removes them. (Before this, 1-hex profile peaks and hotspot cones left 60-90 specks per world;
   a stamped 19-hex island fix was tried and rejected as "forced".)
   **Plains and plateaus** (`LevelLand`), the land phase's last step, on land above the sea only: `broad` is the height blurred 4 times,
   and each hex's bumps over it are scaled by `rough` (worn-crust noise, 100-1900 per thousand; 300 at most beside a range, 700 in one,
   900 at rifts, 1000 on volcanoes), then the whole by `kept` (flat land has worn lower). Where swell noise is over `SwellFrom` the
   ground is lifted 350-1150 m. Near collisions and Andes-type edges (`_squeeze`, up to `SpreadReach` hexes in) the ground is
   raised to at least a tableland 1400-3600 m high (less where the plates press less), as wide as the spread noise says. Both lifts fade over the last 3 hexes to the sea.
5. **Resources** (`PlaceResources`) by the rock's story, as listed in the README; salt on dry lake beds comes in step 8.
6. **Weather** (`MakeWeather`): the wind's direction is rolled first. Then **climate zones** (`PlaceZones`, the owner's
   design): the level 1 hex with the most of each continent's land in and round it (land counted per level 1 hex, blurred 8
   times) is the middle of a zone; the zone is that and the 6 round it. It used to be the spot furthest from the sea, but then
   closing one channel sent climates to other continents. A middle within ~7 level 1 hexes of an earlier continent's is
   skipped. The dice pick one zone to be cold; of the two furthest from it one is dry and one wet; **all the rest are mild** (the owner's choice: exactly one each of cold, dry and wet).
   `Away` gives true squared distances on level 2, the short way round.
   - Warmth at sea level is every zone's `ZoneWarmth` averaged by 1 / squared distance, plus noise; 6.5 C colder per km up.
   - A dry zone's air sinks and blows outwards, so sea air can't get in and little rain falls; a wet one's rises and draws air
     in. That bends the world's prevailing wind out to about 7 level 1 hexes (`ZoneReach`). A mild zone gets storm
     fronts (`Fronts`), a little water whichever way the wind blows, so there are no big rain-shadow deserts there.
   - On level 2, 48 rounds of wind carrying water: sea adds water (more when warm), up to what air of that warmth can hold
     (`holds`), land rains 12 % plus more the more the air climbs, giving back 75 %. The year's rain is blurred twice, then goes
     down to level 3, more where the ground climbs into the wind. Land below sea level gets rain too (it silts up later).
   So each world has one big desert, plus small ones in the rain shadow of ranges. `hexzoom info` lists the zones.
7. **Erosion**, 6 passes (`Drain`, `Gather`, `Erode`): priority flood from the ocean with a bucket queue (first in,
   first out within a height, which both versions must keep: last in, first out made rivers zigzag across flat silted
   basins), add up rain downstream, lower each hex towards its
   downstream neighbour by `sqrt(flow) * 12 / 100` per thousand (doubled under ice), implicitly from the sea up, never
   below sea level or its outlet; then silt fills every hollow half way (`Silting = 50`).
   **Waves** (`MakeWaves`): for each of the 6 directions, waves start at 0 on a shore and grow towards 1000 over ~24 hexes of open sea,
   less over shallows, times how near that way is to the wind (`Blown`), spread a little to the sides. `_swell` keeps all 6, `Waves` the strongest.
   **Cutting** (`WearCoasts`), 6 passes: each land hex adds up the waves beating on its open sides, half as much again for each side past 3, and over
   `CalmWaves` loses rock from its foot (`_worn`), by hardness (noise, at least 1.5 for volcanoes and ranges). Its height stays, as a cliff, until it's all
   gone and leaves a -15 m shelf, which weakens the next waves. **Sand** (`DriftSand`): 80 % of that, plus what rivers bring (the last
   erosion pass), moves 12 rounds along the shore the way the waves push; storms and steep floors lose some. It raises the floor, and
   calm sandy shallows become land 4 m high. Level 4 (`ShapeShores`): strong waves drown the low ground between and keep the edge up to 260 m high;
   sandy shores are low; plenty of sand makes a strip of Sand hexes, under the cliff if there is one.
   About 8 islands of 1-2 level 3 hexes are left per world (tall volcano peaks).
8. **Lakes and rivers** (`SettleWater`): hollows under 25 m deep fill with mud. Each deeper one compares the water
   flowing in with what evaporates off it (600 + 6 per tenth of a degree, per hex): enough, and it's full and
   overflows; not, and it's a salt lake filled in proportion, or a dry salt flat if under 8 m. Rain is added up again,
   losing what lakes dry up. Then `RunRivers`: a river starts where a hex gathers 12,000 (mm x hexes), or less
   where the ground drops over 500 m to the next hex (by the square of the slope, how real channels start, down to 2,500), and
   runs on to the sea or a lake that keeps its water. Then each is followed up to its source, always up the branch with the most
   water, until 600 is left or it comes to ice. The other streams aren't shown: that's what keeps the number like an atlas's.
   Inside lake basins nothing shows but a full lake's outlet. Sizes: stream below 12,000, then river, big
   river (6x) and great river (40x).
9. **Land** (`Classify`): see the code; ruggedness is the biggest drop to a neighbour's surface, scaled per level.
10. **Level 4** (`AddDetail`): each hex is 5/7 its level 3 hex's height and 2/7 the neighbour it faces, plus bumps as
    big as the ground is rough; water is decided from the height before the bumps so shores are clean. A level 3 river
    from a to b runs a's middle -> a's petal facing b -> b's petal facing a -> b's middle (those are always
    neighbours), which become the valley floor, cut down to the river's bed (`RiverBeds`: from the sea up, at most `GorgeSlope / sqrt(flow)`
    metres higher per level 3 hex, but at most `GorgeCut / 100 * sqrt(flow)` and `GorgeMost` deep). Under a stream they only lose their bumps. A deposit sits under one of the 7.
11. **Levels 1-2** (`SumUp`): commonest land (earlier on a tie), average heights and weather, best resource, and rivers
    crossing between them of size 2+ (level 2) or 3 (level 1).

### Edits, `HexWorld.RawTerrainAt` / `hex_world._work_out`
- **Heights follow edits:** where an edit shows another land than the generator made, the ground is raised or lowered just enough
  to suit it (`TerrainRules.Reshape`, `hex_world._raise_all`, the table `Stands`/`STANDS`); water put on land is a lake at
  that height. Godot keeps the results in `tops`. `parity.py` checks them.
- Painted land wins. Otherwise generated land, unless a Biome/Altitude/HighLow edit applies: then biome and altitude
  start from the generated land's (`BiomeOf`, `AltitudeOf`), the edit overrides them, and land is rolled from the old
  `Terrain.cs` weights at level 4 (`Overview` above it). High/low is still rolled at level 3 for that.
- **Smoothing** (level 4, two passes, as before) now only changes rolled land inside those edits; generated and painted
  land is left alone but still votes. Smoothing generated land would wipe out single-hex peaks and river valleys.

## 6. Open items, in priority order

### 6.1 The 3D map, next steps

Not done: perspective (it's orthographic, so far hexes are as big as near ones), trees or other models standing on tiles, water
that sits a little below its shore, the sea floor seen through water, saving the tilt and relief, and a touch or on-screen control.

### 6.2 The rest

1. **Tuning** (none of it configurable yet): sea share (66-72 %), plate and continent counts, profiles, erosion (12)
   and silting (50), lake depth (25 m), evaporation, wind, the Classify thresholds, river size thresholds. Seeds 7,
   42, 99, 1234, 5 and 2024 at radius 30 were looked at; `hexzoom info` and `compare` show the balance. Swamps are rare.
2. **Generator ideas not done:** wind varies only a little (no real wind belts, as there are no poles); deltas are just silted up
   shallows; resources from water (fish, clay) not done; lakes have no level 4 rivers inside; level 1-2
   rivers are just links between hexes a big river crosses.
   Rivers crossing dead-flat silted basins run side by side as parallel lines instead of joining up.
   Islands, if the owner wants more: coral
   reefs and atolls round old warm volcanoes; barrier islands along low sandy coasts; shelf islands cut off a coast.
3. **Territory names** (the 2D project has name lists in `assets/names`). Territories no longer exist; plates or
   river basins could carry names instead.
4. **More art:** use the settings of the sheets in the map art stage (64 px, hex_pointy, top-down, outline_mode segmentation). The first set,
   `633a0a8c-f95a-4a84-8e21-fb819038d246`, was louder and is no longer used.
5. **Load time:** ~11 s for a radius 30 world in Godot: neighbour tables 0.8 s, level 4 detail 1.6 s, weather 1.2 s, the
   rest of the generator ~4 s, edits and smoothing ~1.5 s. The worlds could be cached, or the level 4 pass made lazier.
6. **Size limits:** .NET radius up to 40; Godot shows 4 levels only up to radius 30 (`MAX_HEXES = 1000000`); above that
   `world_map.gd` skips level 4 (`deepest`).

## 7. Rules that must not be broken

1. **Godot and .NET must match exactly.** Change both, rebuild Release, run `py godot/tests/parity.py`.
2. **Every hex is an identical hexagon with 6 neighbours.** No pentagons (the owner insists).
3. **Pictures turn with their hex**: every level is the one above turned 19.1°, pictures and all, as in the Unity
   original. Never turn the art back to north-up.
4. **`HexZoom.Core` stays netstandard2.1 / C# 9 / no packages.**
5. Changing `WorldMap`, `TerrainAt`, smoothing, the tables, the hashing or the numbering **changes every existing
   world**, including the owner's. Say so before doing it. The generator uses only whole numbers so both versions
   agree: no floating point in it, and integer division truncates the same way in C# and GDScript.
6. Enums are stored by name in world files and by number in Godot: **only append** new Biome/Land values.
7. Keep growth breadth first through one shared queue, so no plate or continent runs away.

## 8. Gotchas

- **Shader mistakes don't stop the game:** Godot prints SHADER ERROR and draws nothing or white. Look at a `shot.gd` picture
  after every shader change; `drive.gd` only checks the GDScript half.
- **Floats in the 3D maths are 32-bit** in the shader and in Vector3: work from the surface at `cam` outwards, and never
  take `acos` of nearly 1 (`atan` of the small sideways part is exact).
- **Stale Release build:** `dotnet test` builds Debug, but parity.py runs the Release `hexzoom.exe`.
- **The bucket queue in `Drain`** pops the earliest pushed hex of the lowest height first (`Queue` keeps a tail per
  height). Both versions must keep that, or rivers and lakes come out different.
- **Don't call `TerrainAt` for a whole level** in .NET: it walks the address and the edits each time. Use
  `LandsOn(level)`, or `world.Map` for generated values.
- **GDScript packed arrays** are shared when assigned or passed (checked in 4.6: writing to a local copy taken from an
  `Array[PackedByteArray]` writes to the original), so `world_map.gd` fills them in place. `not flags & EDITED` means
  `not (flags & EDITED)`. Integer overflow wraps, which SplitMix relies on; `_shift` (a masked `>>`) and `_remainder`
  stand in for unsigned maths. `HexWorld._mix` is written out with masks rather than `_shift` calls: it runs ~2 million
  times per load and calls are slow. `pass` is a keyword and `floor`/`hash` are built-ins: don't name variables so.
- **The art is squashed:** each PixelLab tile fills its whole 64×64 square, so the shader stretches y by 0.866.
- **Hover follows the real pointer:** `_mouse_over` comes from mouse_entered/exited, so a test window on the owner's
  desktop loses hover if the real pointer is outside it. drive.gd sets `_mouse_over = true` before the hover check.
- **Drive test:** needs a real display. It paints and renames, so give it a copy of a world.
- **`hexzoom map`** with no `--level` shows level 1 when level 2 has over 5,000 hexes; `find` and `list` search up
  to 1,000,000 hexes.
- **Files without `Radius`** are read as radius 5; `hexzoom new` and the game's new worlds use 30.
- `user://world.json` (Godot's app data) is a radius 5 world the game made when launched without `--world`.
