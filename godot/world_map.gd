class_name WorldMap
## Makes a world the way a real one is made, on the level 3 hexes: plates of rock, a sea filled to a level, wind and rain,
## rivers cutting valleys, lakes, and land types from all of that. Level 4 adds detail, levels 1 and 2 sum up level 3.
## A line-for-line copy of dotnet/HexZoom.Core/WorldMap.cs, where every step is explained. It must use the dice and the
## arithmetic in exactly the same order, so change both together and run tests/parity.py. Every number is whole.

const SIM_LEVEL := 3
const DEEPEST := 4
const RIVER_FLOW := 12000
const RIVER_SIZES: Array[int] = [0, 12000, 72000, 480000]
const STEEP_SLOPE := 500
const STEEP_FLOW := 2500
const SOURCE_FLOW := 600

# Water kinds, as in the WaterKind enum
const OCEAN := 1
const LAKE := 2
const DRY_LAKE := 3
# Land numbers, as in HexWorld.LANDS
const DEEP_WATER := 0
const WATER := 1
const SHALLOW_WATER := 2
const SAND := 3
const DUNES := 4
const LOW_LAND := 5
const LAND := 6
const HILL := 7
const HIGH_LAND := 8
const MOUNTAIN := 9
const PEAK := 10
const ICE_CAP := 11
const FOREST := 12
const SWAMP := 13
const JUNGLE := 14
const TUNDRA := 15
const LAND_COUNT := 16
# Resources, as in HexWorld.RESOURCES
const MARBLE := 1
const SALT := 2
const COAL := 3
const IRON := 4
const TIN := 5
const COPPER := 6
const OIL := 7
const SILVER := 8
const GOLD := 9
const GEMS := 10

# What a plate edge did to a hex
const NO_EDGE := 0
const COLLISION := 1
const ANDES := 2
const TRENCH := 3
const ARC := 4
const RIFT := 5
const RIDGE := 6
const PASSIVE := 7
const REACH := 8
const SPREAD_REACH := 12 # how far in the crust that a collision thickens can spread
const CHAIN_LENGTH := 5 # a hotspot leaves a chain of this many volcanoes, each 3 hexes behind the last
# An island arc's volcanoes stand along the stretches of its crest where molten rock wells up (where smooth noise is over
# ARC_QUIET), more and taller towards the middle of a stretch. The rest of the arc stays deep under the sea.
const ARC_QUIET := 250
const ARC_FULL := 250
const ARC_VENTS := 350 # the chance, per thousand, of a volcano on each hex of the crest where the most rock wells up
const PROFILES: Array = [
	[],
	[4200, 4000, 3300, 2400, 1600, 900, 400, 150],
	[2000, 3800, 2900, 1600, 700, 250],
	[-2800, -1000, -250],
	[500, 1000, 1000, 700, 350],
	[], # a continent pulled apart: see _rift_lift
	[1300, 1200, 1050, 850, 650, 450, 250, 100],
	[1000, 450, 100]]
# A rift: see WorldMap.RiftLift.
const RIFT_SWELL: Array[int] = [900, 900, 800, 650, 450, 250, 100, 0]
const RIFT_DROP := 900
const RIFT_WIDTH := 1500 # thousandths of a hex from the valley's middle to its side
const RIFT_WANDER := 3000 # how far the valley strays from the plate edge, in thousandths of a hex
# Plains and plateaus: see WorldMap.LevelLand.
const SPREAD_TOP := 3600
const SPREAD_LOW := 1400
const SPREAD_WIDE := 4500
const RIM_WIDTH := 2000
const SWELL_FROM := 120
const SWELL_OVER := 170
const SWELL_TOP := 750
const SWELL_VARIES := 400
const SIDE_X: Array[int] = [100, 50, -50, -100, -50, 50]
const SIDE_Y: Array[int] = [0, 87, 87, 0, -87, -87]
const STEP_X: Array[int] = [2, 1, -1, -2, -1, 1] # in half hexes and rows
const STEP_Y: Array[int] = [0, 1, 1, 0, -1, -1]
const HEAD_X: Array[int] = [100, 87, 50, 0, -50, -87, -100, -87, -50, 0, 50, 87]
const HEAD_Y: Array[int] = [0, 50, 87, 100, 87, 50, 0, -50, -87, -100, -87, -50]

const FERTILE_SALT := 1
const HEIGHT_SALT := 4
const RUGGED_SALT := 7
const WARMTH_SALT := 10
const WIND_SALT := 13
const RESOURCE_SALT := 16
const DRY_SALT := 17
const DETAIL_SALT := 18
const DEPOSIT_SALT := 19
const VOLCANO_SALT := 21
const ARC_SALT := 22
const ZONE_SALT := 23
const RIFT_SALT := 26
const MAGMA_SALT := 29
const WORN_SALT := 32
const SPREAD_SALT := 34
const SWELL_SALT := 37
const TABLE_SALT := 39
const HARD_SALT := 40

# What the air over a zone does, as in the Climate enum.
const COLD := 0
const MILD := 1
const DRY := 2
const WET := 3
const CLIMATES: Array[String] = ["Cold", "Mild", "Dry", "Wet"]
# The climate zones. Distances are squared, in level 2 hexes: 7 of them is one level 1 hex.
const ZONE_WARMTH: Array[int] = [-250, 140, 350, 320] # sea level warmth each climate pulls towards, in tenths of a degree
const ZONE_CORE := 16 # the 7 level 1 hexes of a zone, where it's at full strength
const ZONE_REACH := 330 # where a zone's air stops pushing the winds about: 7 level 1 hexes out
const ZONE_BLURS := 8 # how widely land counts towards a zone's middle: mostly within 3 or 4 level 1 hexes
const ZONES_APART := 350 # middles closer than this share one zone
const OPEN_WARMTH := 160 # far from every zone it's mild, as if one were always OPEN_DISTANCE off
const OPEN_DISTANCE := 2500
const RAIN_SCALE := 160 # millimetres a year for every 100 of water fallen
const PUSH := 170 # how hard a zone's air blows out or in, when the prevailing wind is 100
const SINKING_RAIN := 200 # how much of the usual rain falls where air sinks, per thousand
const FRONTS := 90 # water that storm fronts bring each round where it's mild, whichever way the wind blows
const RISING_RAIN := 200 # how much more of the air's water falls where it rises, per thousand
const BREATHED := 750 # how much of the rain plants and lakes give back to the air, per thousand
const RISING_BREATHED := 100

const EROSION_PASSES := 6
const EROSION := 12
const SILTING := 50
# Gorges: see WorldMap.RiverBeds.
const GORGE_SLOPE := 22000
const GORGE_CUT := 240
const GORGE_MOST := 1200
# The coasts: see MakeWaves, WearCoasts, DriftSand and ShapeShores in WorldMap.cs.
const BLOWN: Array[int] = [100, 70, 40, 30, 40, 70]
const FETCH := 24
const WAVE_PASSES := 6
const WAVE_CUT := 28
const CALM_WAVES := 600
const SHELF_DEPTH := -15
const ROCK_SAND := 80
const RIVER_SAND := 300
const DRIFT_ROUNDS := 12
const STORM_LOSS := 60
const SILT_WAVES := 600
const NEW_LAND := 4
const SOME_SAND := 8
const PLENTY_OF_SAND := 40
const CLIFF_WAVES := 450
const CLIFF_LOW := 40
const CLIFF_MOST := 260

var seed: int
var radius: int
var deepest: int # 4, or 3 if the planet is shown with fewer levels
## On level L, hex n's neighbour in direction d is neighbours[L][6n + d]. Index 0 is unused, as in all of these.
var neighbours: Array[PackedInt32Array] = []
var lands: Array[PackedByteArray] = []
var heights: Array[PackedInt32Array] = []
var surfaces: Array[PackedInt32Array] = []
var waters: Array[PackedByteArray] = []
var temperatures: Array[PackedInt32Array] = []
var rains: Array[PackedInt32Array] = []
var rivers: Array[PackedByteArray] = [] # bits 0-5: the sides a river runs through; bits 6-7: how big it is
var flows: Array[PackedByteArray] = [] # how much water that river carries: see _flow_code. 0 if there's none
var resources: Array[PackedByteArray] = []
## What the waves do. Bits 0-1: how much sand lies on the shore; bits 2-3: how strong the waves are; bit 4: a
## cliff. See WorldMap.Shores.
var shores: Array[PackedByteArray] = []
var waves := PackedInt32Array() # for each level 3 sea hex, how strong the waves are, from 0 to 1000
## One per plate: {"id", "heading", "speed", "grow", "size", "continental"}
var plates: Array[Dictionary] = []
var water_share := 0
var wind := 0
## The climate zones, one at the middle of each landmass big enough to have one: {"climate", "middle"}, the middle being a
## level 1 hex. The zone is that hex and the 6 round it.
var zones: Array[Dictionary] = []
var open_lakes := 0
var salt_lakes := 0
var downstream := PackedInt32Array() # for each level 3 hex, where its river goes, or -1

var _n := 0
var _nb := PackedInt32Array()
var _seed_mix := 0
var _state := 0
var _plate := PackedInt32Array()
var _crust := PackedInt32Array() # which continent, or -1
var _continental := PackedByteArray()
var _from_sea := PackedInt32Array()
var _tectonic := PackedInt32Array()
var _from_edge := PackedInt32Array()
var _hotspot := PackedByteArray()
var _sinking := PackedByteArray() # a rift valley's floor, which sinks as fast as mud fills it
var _squeeze := PackedInt32Array() # how hard two plates crumple the crust here, per thousand, or 0
var _volcanic := PackedByteArray() # under a volcano: hard rock the waves wear slowly
var _warmth := PackedInt32Array()
var _rain := PackedInt32Array()
var _ocean := PackedByteArray()
var _flow := PackedInt64Array()
var _down_side := PackedInt32Array()
var _group := PackedInt32Array()
var _winds := PackedInt32Array() # which way the wind blows over each level 2 hex
var _swell := PackedInt32Array() # how strong the waves travelling each way are: direction d at 6n + d
var _sand := PackedInt32Array() # how much lies on the shore, in each sea hex beside land
var _worn := PackedInt32Array() # how many metres of rock the waves have cut from the foot of each land hex


func _init(world_seed: int, planet: Planet) -> void:
	seed = world_seed
	radius = planet.radius
	deepest = DEEPEST if planet.levels >= DEEPEST else SIM_LEVEL
	neighbours = planet.neighbour_tables(deepest)
	_n = planet.count(SIM_LEVEL)
	_nb = neighbours[SIM_LEVEL]
	_seed_mix = HexWorld._mix(HexWorld._mix(world_seed) ^ 0x6E0106)
	_state = HexWorld._mix(_seed_mix ^ 0xD1CE)
	for list: Array in [lands, heights, surfaces, waters, temperatures, rains, rivers, flows, resources, shores]: list.clear()
	for level in deepest + 1:
		var size := planet.count(level) if level > 0 else 0
		var bytes := PackedByteArray()
		bytes.resize(size)
		var ints := PackedInt32Array()
		ints.resize(size)
		for list: Array in [lands, waters, rivers, flows, resources, shores]: list.append(bytes.duplicate())
		for list: Array in [heights, surfaces, temperatures, rains]: list.append(ints.duplicate())
	for packed in [_plate, _from_sea, _tectonic, _from_edge, _warmth, _rain, downstream, _down_side, _group, _sand, _worn]:
		packed.resize(_n)
	_continental.resize(_n)
	_hotspot.resize(_n)
	_volcanic.resize(_n)
	_squeeze.resize(_n)
	_sinking.resize(_n)
	_ocean.resize(_n)
	_flow.resize(_n)

	# The land: plates, continents, the rock's height and its volcanoes, then the sea poured in, the plains and plateaus,
	# and what lies in the rock.
	_grow_plates()
	_grow_continents()
	var height := _raise()
	height = _fill_with_water(height)
	height = _level_land(height)
	_place_resources(height)
	# The water, working on that land: weather, rivers wearing it down, waves cutting cliffs and spreading the sand, lakes,
	# then land types from it all.
	_make_weather(height)
	_find_ocean(height)
	for i in EROSION_PASSES: height = _erode(height, i == EROSION_PASSES - 1)
	height = _wear_coasts(height)
	height = _settle_water(height)
	_finish_level_3(height)
	if deepest >= DEEPEST: _add_detail()
	for level in range(SIM_LEVEL - 1, 0, -1): _sum_up(level)


# ---- The rock ----

func _grow_plates() -> void:
	var count := clampi(_isqrt(_n) / 16, 4, 24)
	_plate.fill(-1)
	var queue := PackedInt32Array()
	for p in count:
		var cell := _below(_n)
		while _plate[cell] >= 0: cell = _below(_n)
		_plate[cell] = p
		queue.append(cell)
		var grow := 25 + _below(60)
		var heading := _below(12)
		plates.append({"id": p, "heading": heading, "speed": 1 + _below(5), "grow": grow, "size": 0, "continental": 0})
	var head := 0
	while head < queue.size():
		var cell := queue[head]
		head += 1
		var p := _plate[cell]
		var grow: int = plates[p]["grow"]
		var open := false
		for d in 6:
			var next := _nb[cell * 6 + d]
			if _plate[next] >= 0: continue
			if _below(100) < grow:
				_plate[next] = p
				queue.append(next)
			else: open = true
		if open: queue.append(cell)
	for c in _n: plates[_plate[c]]["size"] += 1


func _grow_continents() -> void:
	var fertile := _noise(FERTILE_SALT, [1000, 600, 300])
	for c in _n: fertile[c] = clampi(50 + fertile[c] / 3, 5, 95)
	var continents := clampi(plates.size() / 3 + _below(2), 2, 8)
	var target := _n * (40 + _below(8)) / 100

	var middles: Array[int] = [_below(_n)]
	var is_middle := PackedByteArray()
	is_middle.resize(_n)
	is_middle[middles[0]] = 1
	while middles.size() < continents:
		var apart := _distances(is_middle, 1 << 30)
		var furthest := _max(apart)
		var far := PackedInt32Array()
		for c in _n:
			if apart[c] * 4 >= furthest * 3: far.append(c)
		var middle := far[_below(far.size())]
		middles.append(middle)
		is_middle[middle] = 1
	var weights: Array[int] = []
	var total := 0
	for i in continents:
		weights.append(1 + _below(4))
		total += weights[i]

	_crust.resize(_n)
	_crust.fill(-1)
	var budgets: Array[int] = []
	var sizes: Array[int] = []
	var queue := PackedInt32Array()
	for i in continents:
		budgets.append(maxi(1, target * weights[i] / total))
		_crust[middles[i]] = i
		sizes.append(1)
		queue.append(middles[i])
	var head := 0
	while head < queue.size():
		var cell := queue[head]
		head += 1
		var i := _crust[cell]
		if sizes[i] >= budgets[i]: continue
		var open := false
		for d in 6:
			var next := _nb[cell * 6 + d]
			if _crust[next] >= 0: continue
			if sizes[i] < budgets[i] and _below(100) < fertile[next]:
				_crust[next] = i
				sizes[i] += 1
				queue.append(next)
			else: open = true
		if open and sizes[i] < budgets[i]: queue.append(cell)
	for c in _n:
		_continental[c] = 1 if _crust[c] >= 0 else 0
		if _crust[c] >= 0: plates[_plate[c]]["continental"] += 1


func _raise() -> PackedInt32Array:
	var ocean_floor := PackedByteArray()
	ocean_floor.resize(_n)
	for c in _n: ocean_floor[c] = 1 - _continental[c]
	var from_sea := _distances(ocean_floor, 1 << 30)
	var from_land := _distances(_continental, 1 << 30)
	for c in _n: _from_sea[c] = 99 if from_sea[c] < 0 else from_sea[c]
	var noise := _noise(HEIGHT_SALT, [1800, 1100, 500])
	var rugged := _noise(RUGGED_SALT, [0, 1400, 1600])
	var stray := _noise(RIFT_SALT, [0, 9000, 3000])
	var magma := _noise(MAGMA_SALT, [1000, 2000, 0])

	var press := PackedInt32Array()
	press.resize(_n)
	var across := PackedInt32Array()
	across.resize(_n)
	var source := PackedInt32Array()
	source.resize(_n)
	source.fill(-1)
	_from_edge.fill(-1)
	var queue := PackedInt32Array()
	for c in _n:
		var mine: Dictionary = plates[_plate[c]]
		var best := 0
		var other := -1
		for d in 6:
			var next := _nb[c * 6 + d]
			if _plate[next] == _plate[c]: continue
			var theirs: Dictionary = plates[_plate[next]]
			var dx: int = HEAD_X[mine["heading"]] * mine["speed"] - HEAD_X[theirs["heading"]] * theirs["speed"]
			var dy: int = HEAD_Y[mine["heading"]] * mine["speed"] - HEAD_Y[theirs["heading"]] * theirs["speed"]
			var toward := (dx * SIDE_X[d] + dy * SIDE_Y[d]) / 100
			if other < 0 or absi(toward) > absi(best):
				best = toward
				other = next
		if other < 0: continue
		press[c] = best
		across[c] = other
		source[c] = c
		_from_edge[c] = 0
		queue.append(c)
	var head := 0
	while head < queue.size():
		var cell := queue[head]
		head += 1
		if _from_edge[cell] + 1 >= SPREAD_REACH: continue
		for d in 6:
			var next := _nb[cell * 6 + d]
			if _from_edge[next] >= 0 or _plate[next] != _plate[cell]: continue
			_from_edge[next] = _from_edge[cell] + 1
			source[next] = source[cell]
			queue.append(next)

	var height := PackedInt32Array()
	height.resize(_n)
	for c in _n:
		var ground: int
		if _continental[c]: ground = -150 + 100 * mini(_from_sea[c], 5)
		elif from_land[c] == 1: ground = -2000
		elif from_land[c] == 2: ground = -3300
		else: ground = -4200
		var lift := 0
		_tectonic[c] = NO_EDGE
		var s := source[c]
		var kind := NO_EDGE
		if s >= 0: kind = _edge_kind(press[s], _continental[s] == 1, _continental[across[s]] == 1, _plate[s] < _plate[across[s]])
		if kind == COLLISION or kind == ANDES: _squeeze[c] = mini(absi(press[s]), 500) * 1000 / 450
		if s >= 0 and _from_edge[c] < REACH:
			_tectonic[c] = kind
			var profile: Array = PROFILES[kind]
			var k := _from_edge[c]
			if kind == RIFT:
				# The valley runs along the plate edge, but wanders to one side or the other of it.
				var side := 1 if _plate[s] < _plate[across[s]] else -1
				var wander := clampi(stray[c], -RIFT_WANDER, RIFT_WANDER) * (REACH - k) / REACH
				var far := absi(side * (k * 1000 + 500) - wander)
				lift = _rift_lift(far, rugged[c]) * mini(absi(press[s]), 500) / 450
				_sinking[c] = 1 if far < RIFT_WIDTH else 0
			elif k < profile.size():
				lift = profile[k] * mini(absi(press[s]), 500) / 450
				if lift > 0 and kind != RIDGE: lift = lift * clampi(1000 + rugged[c], 250, 1600) / 1000
		height[c] = ground + noise[c] + lift

	# Volcanoes: see WorldMap.Raise.
	var volcano := PackedInt32Array()
	volcano.resize(_n)
	var hotspots := 1 + plates.size() / 5
	var volcano_salt := _salt(VOLCANO_SALT)
	for i in hotspots:
		var at := _below(_n)
		var rise := 4500 + _below(3000)
		var plate: Dictionary = plates[_plate[at]]
		var behind: int = ((plate["heading"] + 6) % 12 + 1) / 2 % 6
		for step in CHAIN_LENGTH:
			var top := rise * (CHAIN_LENGTH - step) / CHAIN_LENGTH
			var vents := 2 + HexWorld._shift(HexWorld._mix(volcano_salt ^ (i * 64 + step * 8)), 1) % 3
			for v in vents:
				var vent := HexWorld._mix(volcano_salt ^ (i * 64 + step * 8 + v + 1))
				var more := HexWorld._mix(vent)
				var most := HexWorld._mix(more)
				var centre := at
				var side := HexWorld._shift(vent, 1) % 6
				var far := 0 if v == 0 else 1 + HexWorld._shift(more, 1) % 2
				for s in far: centre = _nb[centre * 6 + side]
				var high := top if v == 0 else top * (60 + HexWorld._shift(HexWorld._mix(most), 1) % 41) / 100
				_dome(volcano, centre, 3 + HexWorld._shift(most, 1) % 2, high, true)
			for s in 3: at = _nb[at * 6 + behind]
	var arc_salt := _salt(ARC_SALT)
	for c in _n:
		if _tectonic[c] != ARC or _from_edge[c] != 1 or magma[c] <= ARC_QUIET: continue
		var flow := mini(magma[c] - ARC_QUIET, ARC_FULL) * 1000 / ARC_FULL
		var key := HexWorld._mix(arc_salt ^ c)
		var more := HexWorld._mix(key)
		if HexWorld._shift(key, 1) % 1000 < ARC_VENTS * flow / 1000:
			var top := 3400 + 800 * flow / 1000 + HexWorld._shift(HexWorld._mix(more), 1) % 1501
			_dome(volcano, c, 3 + HexWorld._shift(more, 1) % 2, top, false)
	for c in _n:
		height[c] += volcano[c]
		_volcanic[c] = 1 if volcano[c] > 0 else 0
	return height


## See WorldMap.Dome.
@warning_ignore("integer_division")
func _dome(volcano: PackedInt32Array, centre: int, radius: int, top: int, hotspot: bool) -> void:
	var reach := radius * radius * 10000
	var cells := PackedInt32Array([centre])
	var xs := PackedInt32Array([0])
	var ys := PackedInt32Array([0])
	var steps := PackedInt32Array([0])
	var seen := {centre: true}
	var i := 0
	while i < cells.size():
		var away := xs[i] * xs[i] + ys[i] * ys[i]
		if away < reach:
			var lift := top * (reach - away) / reach
			var cell := cells[i]
			if lift > volcano[cell]: volcano[cell] = lift
			if hotspot and lift * 2 >= top: _hotspot[cell] = 1
		if steps[i] <= radius:
			for d in 6:
				var next := _nb[cells[i] * 6 + d]
				if seen.has(next): continue
				seen[next] = true
				cells.append(next)
				xs.append(xs[i] + SIDE_X[d])
				ys.append(ys[i] + SIDE_Y[d])
				steps.append(steps[i] + 1)
		i += 1


## How much a continent pulled apart rises or sinks, so far (thousandths of a hex) from the rift: see WorldMap.RiftLift.
static func _rift_lift(far: int, rugged: int) -> int:
	var k := far / 1000
	if k >= RIFT_SWELL.size() - 1: return 0
	var swell := RIFT_SWELL[k] + (RIFT_SWELL[k + 1] - RIFT_SWELL[k]) * (far - k * 1000) / 1000
	if far >= RIFT_WIDTH: return swell
	return swell - RIFT_DROP * clampi(700 + rugged, 200, 1300) / 1000 * (RIFT_WIDTH - far) / RIFT_WIDTH


static func _edge_kind(press: int, mine: bool, theirs: bool, overrides: bool) -> int:
	if absi(press) < 40: return NO_EDGE
	if press > 0:
		if mine and theirs: return COLLISION
		if mine: return ANDES
		if theirs: return TRENCH
		return ARC if overrides else TRENCH
	if mine and theirs: return RIFT
	if not mine and not theirs: return RIDGE
	return NO_EDGE if mine else PASSIVE


func _fill_with_water(height: PackedInt32Array) -> PackedInt32Array:
	water_share = 66 + _below(7)
	var sorted := height.duplicate()
	sorted.sort()
	var sea := sorted[_n * water_share / 100]
	for c in _n: height[c] -= sea
	return height


## Gives the land its plains and plateaus: see WorldMap.LevelLand.
@warning_ignore("integer_division")
func _level_land(height: PackedInt32Array) -> PackedInt32Array:
	_find_ocean(height)
	var from_sea := _distances(_ocean, 3)
	var broad := PackedInt32Array()
	broad.resize(_n)
	for c in _n: broad[c] = 0 if _ocean[c] else maxi(height[c], 0)
	for i in 4: broad = _blur(broad, _nb)
	var worn := _noise(WORN_SALT, [2000, 600])
	var spread := _noise(SPREAD_SALT, [10000, 5000, 3000])
	var swell := _noise(SWELL_SALT, [1600, 350])
	var table := _noise(TABLE_SALT, [1500])
	for c in _n:
		if height[c] <= 0: continue # sea, or a hollow that mud will fill
		var near := 3 if from_sea[c] < 0 else from_sea[c]
		var k := _from_edge[c]
		var bumps := height[c] - broad[c]

		var rough := clampi(700 + worn[c / 7] * 3, 100, 1900)
		var kept := 1000
		if _volcanic[c]: rough = 1000
		elif _squeeze[c] > 0 and k < 5:
			rough = 700
			kept = 900
		elif _tectonic[c] != NO_EDGE and k < 5: rough = 900
		else:
			if _squeeze[c] > 0: rough = mini(rough, 300)
			kept = 350 + mini(rough, 1250) * 500 / 1250
		var top := (broad[c] + bumps * rough / 1000) * kept / 1000

		var lift := SWELL_TOP + SWELL_VARIES * clampi(table[c / 49], -400, 400) / 400
		top += lift * clampi((swell[c / 7] - SWELL_FROM) * 1000 / SWELL_OVER, 0, 1000) / 1000 * near / 3

		if _squeeze[c] > 0:
			var wide := SPREAD_WIDE + spread[c]
			var plateau := clampi(SPREAD_LOW + (wide - 4000) * (SPREAD_TOP - SPREAD_LOW) / 5000, SPREAD_LOW, SPREAD_TOP)
			plateau = plateau * mini(_squeeze[c] + 250, 1000) / 1000 * clampi((wide - k * 1000) * 1000 / RIM_WIDTH, 0, 1000) / 1000
			top = maxi(top, plateau * near / 3 + bumps * 300 / 1000)
		height[c] = maxi(top, 1)
	return height


func _place_resources(height: PackedInt32Array) -> void:
	var found_at := resources[SIM_LEVEL]
	var salt := _salt(RESOURCE_SALT)
	for c in _n:
		var key := HexWorld._mix(salt ^ c)
		var roll := HexWorld._shift(key, 1) % 1000
		var pick := HexWorld._shift(HexWorld._mix(key), 1) % 100
		var kind := _tectonic[c]
		var k := _from_edge[c]
		var found := 0
		if _hotspot[c] or (kind == ANDES and k <= 2) or (kind == ARC and k <= 1):
			if roll < 60: found = COPPER if pick < 40 else GOLD if pick < 65 else SILVER
		elif kind == COLLISION and k <= 4:
			if roll < 50: found = IRON if pick < 30 else TIN if pick < 50 else GEMS if pick < 75 else MARBLE
		elif kind == RIFT and k <= 2:
			if roll < 60: found = SALT if pick < 55 else COPPER if pick < 85 else GEMS
		elif _continental[c] and kind == NO_EDGE and height[c] < 400:
			if roll < 40: found = OIL if height[c] <= 0 or pick >= 55 else COAL
		elif _continental[c] and kind == NO_EDGE and _from_sea[c] >= 4:
			if roll < 30: found = IRON if pick < 50 else GOLD if pick < 75 else GEMS
		elif height[c] > 0 and roll < 5: found = IRON if pick < 50 else COPPER if pick < 80 else MARBLE
		found_at[c] = found
	resources[SIM_LEVEL] = found_at


# ---- The weather ----

static func _temperature(warmth: int, height: int) -> int:
	return warmth - 65 * maxi(height, 0) / 1000


## See WorldMap.MakeWeather: the zones decide where it's warm and where the air sinks or rises, and the wind does the rest.
func _make_weather(height: PackedInt32Array) -> void:
	wind = _below(6)
	_place_zones(height)
	var nb2 := neighbours[2]
	var n2 := _n / 7
	var pull := PackedInt64Array() # all the zones' weights, and the warmth they add up to
	pull.resize(n2)
	var warmest := PackedInt64Array()
	warmest.resize(n2)
	var sinking := PackedInt32Array()
	sinking.resize(n2)
	var rising := PackedInt32Array()
	rising.resize(n2)
	var mild := PackedInt32Array()
	mild.resize(n2)
	var blow_x := PackedInt32Array()
	blow_x.resize(n2)
	var blow_y := PackedInt32Array()
	blow_y.resize(n2)
	var open := 1000000000 / OPEN_DISTANCE
	pull.fill(open)
	warmest.fill(open * OPEN_WARMTH)
	var ragged := _noise(ZONE_SALT, [0, 900])
	for zone in zones:
		var found := _away(zone["middle"] * 7)
		var away: PackedInt32Array = found[0]
		var xs: PackedInt32Array = found[1]
		var ys: PackedInt32Array = found[2]
		var climate: int = zone["climate"]
		var warmth_here := ZONE_WARMTH[climate]
		var dry := climate == DRY
		var wet_zone := climate == WET
		var way := PUSH if dry else -PUSH
		for x in n2:
			var weight := 1000000000 / (ZONE_CORE * 3 + away[x])
			pull[x] += weight
			warmest[x] += weight * warmth_here
			if climate == COLD: continue
			var far := away[x] * (1000 + clampi(ragged[x], -400, 400)) / 1000
			if far >= ZONE_REACH: continue
			var felt := 1000 if far <= ZONE_CORE else 1000 * (ZONE_REACH - far) / (ZONE_REACH - ZONE_CORE)
			if dry: sinking[x] = maxi(sinking[x], felt)
			elif wet_zone: rising[x] = maxi(rising[x], felt)
			else: mild[x] = maxi(mild[x], felt)
			if away[x] == 0 or not (dry or wet_zone): continue
			var length := maxi(1, _isqrt(away[x] * 100)) # in tenths of a hex
			blow_x[x] += way * felt / 1000 * xs[x] * 5 / length
			blow_y[x] += way * felt / 1000 * ys[x] * 87 / 10 / length
	var warmth := _noise(WARMTH_SALT, [2200, 900, 0])
	for c in _n: _warmth[c] = warmest[c / 7] / pull[c / 7]
	var smoothed := _blur(_warmth, _nb)
	for c in _n: _warmth[c] = smoothed[c] + warmth[c] / 14

	var high := PackedInt32Array()
	high.resize(n2)
	var heat := PackedInt32Array()
	heat.resize(n2)
	var sea := PackedByteArray()
	sea.resize(n2)
	for x in n2:
		var total := 0
		var warm := 0
		var wet := 0
		for p in 7:
			var c := x * 7 + p
			total += height[c]
			warm += _temperature(_warmth[c], height[c])
			if height[c] <= 0: wet += 1
		high[x] = total / 7
		heat[x] = warm / 7
		sea[x] = 1 if wet >= 4 else 0
	var bend := _noise(WIND_SALT, [1000, 400])
	# What doesn't change from round to round: where each hex's air comes from, how much water it can hold, and how much of
	# it falls and is breathed back, per thousand.
	var winds := PackedInt32Array()
	var up1 := PackedInt32Array()
	var up2 := PackedInt32Array()
	var up3 := PackedInt32Array()
	var holds := PackedInt32Array()
	var shares := PackedInt32Array()
	var breathed := PackedInt32Array()
	for list: PackedInt32Array in [winds, up1, up2, up3, holds, shares, breathed]: list.resize(n2)
	for x in n2:
		var w := (wind + (5 if bend[x] < -60 else 1 if bend[x] > 60 else 0)) % 6
		var wx := SIDE_X[w] + blow_x[x]
		var wy := SIDE_Y[w] + blow_y[x]
		var most := -(1 << 40)
		for d in 6:
			var along := wx * SIDE_X[d] + wy * SIDE_Y[d]
			if along <= most: continue
			most = along
			w = d
		winds[x] = w
		up1[x] = nb2[x * 6 + (w + 3) % 6]
		up2[x] = nb2[x * 6 + (w + 2) % 6]
		up3[x] = nb2[x * 6 + (w + 4) % 6]
		holds[x] = clampi(2000 + 15 * heat[x], 500, 6000)
		var climb := maxi(0, high[x] - maxi(high[up1[x]], 0))
		var share := mini(500, 120 + climb * 1000 / 2500 + (80 if heat[x] < 0 else 0) + RISING_RAIN * rising[x] / 1000)
		shares[x] = share * (1000 - (1000 - SINKING_RAIN) * sinking[x] / 1000) / 1000
		breathed[x] = BREATHED + RISING_BREATHED * rising[x] / 1000

	_winds = winds
	var water := PackedInt32Array()
	water.resize(n2)
	var fallen := PackedInt32Array()
	fallen.resize(n2)
	var next := PackedInt32Array()
	next.resize(n2)
	for round in 48:
		for x in n2:
			var inflow := mini((2 * water[up1[x]] + water[up2[x]] + water[up3[x]]) / 4, holds[x])
			var rain := inflow * shares[x] / 1000
			fallen[x] = rain
			if sea[x]: next[x] = mini(holds[x], inflow + 300 + 3 * maxi(heat[x], 0))
			else: next[x] = inflow - rain + rain * breathed[x] / 1000 + FRONTS * mild[x] / 1000
		var swap := water
		water = next
		next = swap

	fallen = _blur(_blur(fallen, nb2), nb2)
	for c in _n: _rain[c] = fallen[c / 7] * RAIN_SCALE / 100
	var smooth := _blur(_rain, _nb)
	for c in _n:
		var up := _nb[c * 6 + (winds[c / 7] + 3) % 6]
		var climb := maxi(0, height[c] - maxi(height[up], 0))
		_rain[c] = smooth[c] * (1000 + mini(climb, 2000) * 400 / 1000) / 1000


## Puts a zone at the middle of each continent's land: see WorldMap.PlaceZones.
func _place_zones(height: PackedInt32Array) -> void:
	var continents := 0
	for c in _n: continents = maxi(continents, _crust[c] + 1)
	var nb1 := neighbours[1]
	var lands1: Array[PackedInt32Array] = [] # how much of each continent's land is in each level 1 hex
	for i in continents:
		var none := PackedInt32Array()
		none.resize(_n / 49)
		lands1.append(none)
	for c in _n:
		if _crust[c] >= 0 and height[c] > 0: lands1[_crust[c]][c / 49] += 10000
	var chosen: Array[int] = []
	var aways := {}
	for i in continents:
		var land := lands1[i]
		for b in ZONE_BLURS: land = _blur(land, nb1)
		var middle := 0
		for x in land.size():
			if land[x] > land[middle]: middle = x
		if land[middle] == 0: continue
		var room := true
		for other in chosen:
			if aways[other][middle * 7] < ZONES_APART: room = false
		if not room: continue
		chosen.append(middle)
		aways[middle] = _away(middle * 7)[0]
	if chosen.is_empty(): return

	var from_cold: PackedInt32Array = aways[chosen[_below(chosen.size())]]
	chosen.sort_custom(func(a: int, b: int) -> bool:
		return from_cold[a * 7] < from_cold[b * 7] if from_cold[a * 7] != from_cold[b * 7] else a < b)
	var count := chosen.size()
	var last := count - 1
	var dry := last - 1 + _below(2)
	for i in count:
		var climate := MILD if last == 0 else COLD if i == 0 else DRY if i == dry else WET if i >= last - 1 else MILD
		zones.append({"climate": climate, "middle": chosen[i]})


## Returns [squared, x, y]: how far every level 2 hex is from one of them, and which way. See WorldMap.Away.
func _away(centre: int) -> Array:
	var nb := neighbours[2]
	var size := nb.size() / 6
	var squared := PackedInt32Array()
	squared.resize(size)
	squared.fill(0x7FFFFFFF)
	var xs := PackedInt32Array()
	xs.resize(size)
	var ys := PackedInt32Array()
	ys.resize(size)
	squared[centre] = 0
	var queue := PackedInt32Array([centre])
	var head := 0
	while head < queue.size():
		var cell := queue[head]
		head += 1
		for d in 6:
			var next := nb[cell * 6 + d]
			var x := xs[cell] + STEP_X[d]
			var y := ys[cell] + STEP_Y[d]
			var far := (x * x + 3 * y * y) / 4
			if far >= squared[next]: continue
			squared[next] = far
			xs[next] = x
			ys[next] = y
			queue.append(next)
	return [squared, xs, ys]


# ---- The water ----

func _find_ocean(height: PackedInt32Array) -> void:
	var group := PackedInt32Array()
	group.resize(_n)
	group.fill(-1)
	var sizes := PackedInt32Array()
	var queue := PackedInt32Array()
	for start in _n:
		if height[start] > 0 or group[start] >= 0: continue
		var id := sizes.size()
		var size := 0
		group[start] = id
		queue.clear()
		queue.append(start)
		var head := 0
		while head < queue.size():
			var cell := queue[head]
			head += 1
			size += 1
			for d in 6:
				var next := _nb[cell * 6 + d]
				if height[next] > 0 or group[next] >= 0: continue
				group[next] = id
				queue.append(next)
		sizes.append(size)
	var biggest := 0
	for i in range(1, sizes.size()):
		if sizes[i] > sizes[biggest]: biggest = i
	for c in _n:
		_ocean[c] = 1 if group[c] >= 0 and (group[c] == biggest or sizes[group[c]] * 50 >= _n) else 0


## Returns [filled, down, order]: see WorldMap.Drain.
func _drain(height: PackedInt32Array) -> Array:
	var top := 0
	for c in _n: top = maxi(top, height[c])
	var first := PackedInt32Array()
	first.resize(top + 1)
	first.fill(-1)
	var last := PackedInt32Array()
	last.resize(top + 1)
	var next := PackedInt32Array()
	next.resize(_n)
	var reached := PackedByteArray()
	reached.resize(_n)
	var filled := PackedInt32Array()
	filled.resize(_n)
	var down := PackedInt32Array()
	down.resize(_n)
	var order := PackedInt32Array()
	order.resize(_n)
	for c in _n:
		if not _ocean[c]: continue
		reached[c] = 1
		filled[c] = 0
		down[c] = -1
		# Hexes at the same height come out first in, first out: see WorldMap.Queue.
		next[c] = -1
		if first[0] < 0: first[0] = c
		else: next[last[0]] = c
		last[0] = c
	var at := 0
	for i in _n:
		while first[at] < 0: at += 1
		var cell := first[at]
		first[at] = next[cell]
		order[i] = cell
		var here := filled[cell]
		for d in 6:
			var other := _nb[cell * 6 + d]
			if reached[other]: continue
			reached[other] = 1
			var level := maxi(height[other], here)
			filled[other] = level
			down[other] = cell
			next[other] = -1
			if first[level] < 0: first[level] = other
			else: next[last[level]] = other
			last[level] = other
	return [filled, down, order]


# ---- The coasts ----

## The waves, travelling in each of the 6 directions: see WorldMap.MakeWaves.
@warning_ignore("integer_division")
func _make_waves(height: PackedInt32Array) -> void:
	var nb := _nb
	var ocean := _ocean
	var grown := PackedInt32Array()
	grown.resize(_n * 6)
	grown.fill(1000)
	for c in _n:
		if not ocean[c]: continue
		for d in 6:
			if ocean[nb[c * 6 + (d + 3) % 6]]: continue
			var strong := 0
			var at := c
			for run in FETCH:
				if not ocean[at]: break
				strong += (1000 - strong) / 6
				if height[at] > -60: strong -= strong / 6
				grown[at * 6 + d] = strong
				at = nb[at * 6 + d]
	var swell := PackedInt32Array()
	swell.resize(_n * 6)
	var waves_now := PackedInt32Array()
	waves_now.resize(_n)
	for c in _n:
		if not ocean[c]: continue
		var at := c * 6
		var blows := 6 - _winds[c / 7]
		var most := 0
		for d in 6:
			var left := nb[at + (d + 2) % 6]
			var right := nb[at + (d + 4) % 6]
			var spread := 2 * grown[at + d] + (grown[left * 6 + d] if ocean[left] else 0) + (grown[right * 6 + d] if ocean[right] else 0)
			var here := spread * BLOWN[(d + blows) % 6] / 400
			swell[at + d] = here
			if here > most: most = here
		waves_now[c] = most
	_swell = swell
	waves = waves_now


## How hard the waves in a sea hex beat on the hex in direction d from it, from 0 to 1000.
@warning_ignore("integer_division")
func _beat(sea: int, d: int) -> int:
	return (2 * _swell[sea * 6 + d] + _swell[sea * 6 + (d + 1) % 6] + _swell[sea * 6 + (d + 5) % 6]) / 4


## Waves cut cliffs and shelves into the coasts, and what they wear away becomes sand: see WorldMap.WearCoasts.
@warning_ignore("integer_division")
func _wear_coasts(height: PackedInt32Array) -> PackedInt32Array:
	_find_ocean(height)
	_make_waves(height)
	var rock := _noise(HARD_SALT, [0, 1500, 1500])
	var shelf := PackedByteArray()
	shelf.resize(_n)
	for wave in WAVE_PASSES:
		var gone := PackedInt32Array()
		for c in _n:
			if _ocean[c] or height[c] <= 0: continue
			var beaten := 0
			var open := 0
			for d in 6:
				var sea := _nb[c * 6 + d]
				if not _ocean[sea]: continue
				open += 1
				beaten += 200 if shelf[sea] else _beat(sea, (d + 3) % 6)
			if open > 3: beaten += beaten * (open - 3) / 2
			if beaten <= CALM_WAVES: continue
			var hard := clampi(1000 + rock[c] * 2, 400, 2500)
			if _volcanic[c] or _squeeze[c] > 0: hard = maxi(hard, 1500)
			var cut := mini(WAVE_CUT * (beaten - CALM_WAVES) / hard, height[c] - _worn[c])
			_worn[c] += cut
			for d in 6:
				var sea := _nb[c * 6 + d]
				if _ocean[sea]: _sand[sea] += cut * ROCK_SAND / 100 / open
			if _worn[c] >= height[c]: gone.append(c)
		for c in gone:
			height[c] = SHELF_DEPTH
			_ocean[c] = 1
			shelf[c] = 1
	_find_ocean(height)
	_make_waves(height)
	return _drift_sand(height)


## The waves carry sand along the shore to calmer water: see WorldMap.DriftSand.
@warning_ignore("integer_division")
func _drift_sand(height: PackedInt32Array) -> PackedInt32Array:
	var shore := PackedByteArray()
	shore.resize(_n)
	var coast := PackedInt32Array()
	for c in _n:
		if not _ocean[c]: continue
		for d in 6:
			if _ocean[_nb[c * 6 + d]]: continue
			shore[c] = 1
			coast.append(c)
			break
	var size := coast.size()
	var to := PackedInt32Array()
	to.resize(size)
	to.fill(-1)
	var share := PackedInt32Array()
	share.resize(size)
	var lost := PackedInt32Array()
	lost.resize(size)
	for i in size:
		var c := coast[i]
		var x := 0
		var y := 0
		for d in 6:
			x += _swell[c * 6 + d] * SIDE_X[d] / 100
			y += _swell[c * 6 + d] * SIDE_Y[d] / 100
		for d in 6:
			var next := _nb[c * 6 + d]
			var along := (x * SIDE_X[d] + y * SIDE_Y[d]) / 100
			if not shore[next] or along <= share[i]: continue
			to[i] = next
			share[i] = along
		share[i] = mini(share[i], 800)
		lost[i] = waves[c] * waves[c] / 1000 * STORM_LOSS / 1000 + (100 if height[c] < -1000 else 0)
	for c in _n:
		if not shore[c]: _sand[c] = 0
	var moved := PackedInt32Array()
	moved.resize(_n)
	for round in DRIFT_ROUNDS:
		for i in size:
			var c := coast[i]
			_sand[c] -= _sand[c] * lost[i] / 1000
			if to[i] < 0: continue
			var carried := _sand[c] * share[i] / 1000
			moved[c] -= carried
			moved[to[i]] += carried
		for c in coast:
			_sand[c] += moved[c]
			moved[c] = 0
	for c in coast:
		var built := height[c] + _sand[c]
		if built > -8 and waves[c] < SILT_WAVES:
			height[c] = NEW_LAND
			for d in 6:
				var next := _nb[c * 6 + d]
				if _ocean[next] and not shore[next]: _sand[next] = maxi(_sand[next], _sand[c] / 2)
		else: height[c] = maxi(height[c], mini(built, -8))
	_find_ocean(height)
	for c in _n:
		if not _ocean[c]:
			waves[c] = 0
			_sand[c] = 0
	return height


## The ground on each side of the line between the land and the sea: see WorldMap.ShapeShores. Returns [height, smooth].
@warning_ignore("integer_division")
func _shape_shores(height: PackedInt32Array, smooth: PackedInt32Array) -> Array:
	var h3 := heights[SIM_LEVEL]
	var w3 := waters[SIM_LEVEL]
	for a in _n:
		if w3[a] != 0: continue
		for d in 6:
			var o := _nb[a * 6 + d]
			if w3[o] != OCEAN or downstream[a] == o: continue
			var inner := a * 7 + d + 1
			var outer := o * 7 + (d + 3) % 6 + 1
			var strong := _beat(o, (d + 3) % 6) >= CLIFF_WAVES
			var sandy := _sand[o] >= SOME_SAND
			var buried := _sand[o] >= PLENTY_OF_SAND and h3[o] > -120
			if buried:
				smooth[outer] = 3
				height[outer] = 3
			elif strong or sandy:
				smooth[outer] = mini(smooth[outer], -8)
				height[outer] = smooth[outer]
			if sandy and h3[a] < CLIFF_MOST / 2:
				smooth[inner] = 8 if buried else 5
				height[inner] = smooth[inner]
			elif strong and _worn[a] * 2 >= h3[a]:
				smooth[inner] = -8
				height[inner] = -8
			elif strong and smooth[inner] > 0:
				var top := mini(h3[a], CLIFF_MOST)
				height[inner] = maxi(height[inner], top)
				smooth[inner] = maxi(smooth[inner], top)
	return [height, smooth]


## Notes the waves, sand and cliffs of the sea and the land beside it. wave and sand are the sea hexes'. See WorldMap.MarkShores.
@warning_ignore("integer_division")
func _mark_shores(level: int, wave: PackedInt32Array, sand: PackedInt32Array, water: PackedByteArray, surface: PackedInt32Array) -> void:
	var nb := neighbours[level]
	var out := shores[level]
	for c in out.size():
		var kind := water[c]
		if kind == LAKE: continue
		var strong := 0
		var most := 0
		var cliff := 0
		if kind == OCEAN:
			strong = wave[c]
			most = sand[c]
		else:
			var at := c * 6
			for d in 6:
				var next := nb[at + d]
				if water[next] != OCEAN: continue
				strong = maxi(strong, wave[next])
				most = maxi(most, sand[next])
			if strong >= CLIFF_WAVES and surface[c] >= CLIFF_LOW: cliff = 16
		out[c] = (2 if most >= PLENTY_OF_SAND else 1 if most >= SOME_SAND else 0) | mini(strong / 250, 3) << 2 | cliff
	shores[level] = out


func _gather(down: PackedInt32Array, order: PackedInt32Array) -> PackedInt64Array:
	var flow := PackedInt64Array()
	flow.resize(_n)
	for c in _n: flow[c] = 0 if _ocean[c] else _rain[c]
	for i in range(_n - 1, -1, -1):
		var cell := order[i]
		if down[cell] >= 0: flow[down[cell]] += flow[cell]
	return flow


func _erode(height: PackedInt32Array, last: bool) -> PackedInt32Array:
	var load := PackedInt64Array()
	if last: load.resize(_n)
	var drained := _drain(height)
	var filled: PackedInt32Array = drained[0]
	var down: PackedInt32Array = drained[1]
	var order: PackedInt32Array = drained[2]
	_flow = _gather(down, order)
	for i in _n:
		var cell := order[i]
		var to := down[cell]
		if to < 0 or _ocean[cell]: continue
		var base := 0 if _ocean[to] else height[to]
		if height[cell] <= base: continue
		var cut := _isqrt(_flow[cell]) * EROSION / 100
		if _temperature(_warmth[cell], height[cell]) < -40: cut *= 2
		var lowered := (height[cell] * 1000 + cut * base) / (1000 + cut)
		if height[cell] > 0: lowered = maxi(lowered, 1)
		if last: load[cell] = height[cell] - lowered
		height[cell] = lowered
	if last:
		for i in range(_n - 1, -1, -1):
			var cell := order[i]
			var to := down[cell]
			if to < 0 or _ocean[cell] or filled[cell] > height[cell]: continue
			if _ocean[to]: _sand[to] += load[cell] * RIVER_SAND / 100
			else: load[to] += load[cell]
	for c in _n:
		if not _ocean[c] and not _sinking[c] and filled[c] > height[c]: height[c] += (filled[c] - height[c]) * SILTING / 100
	return height


func _settle_water(height: PackedInt32Array) -> PackedInt32Array:
	var drained := _drain(height)
	var filled: PackedInt32Array = drained[0]
	var down: PackedInt32Array = drained[1]
	var order: PackedInt32Array = drained[2]
	var first := _gather(down, order)

	_group.fill(-1)
	var cells: Array[PackedInt32Array] = []
	var rims := PackedInt32Array()
	for start in _n:
		if _ocean[start] or filled[start] <= height[start] or _group[start] >= 0: continue
		var id := cells.size()
		var members := PackedInt32Array()
		_group[start] = id
		members.append(start)
		var head := 0
		while head < members.size(): # the members double as the queue
			var cell := members[head]
			head += 1
			for d in 6:
				var next := _nb[cell * 6 + d]
				if _group[next] >= 0 or _ocean[next] or filled[next] <= height[next] or filled[next] != filled[start]: continue
				_group[next] = id
				members.append(next)
		cells.append(members)
		rims.append(filled[start])

	var lakes := cells.size()
	var inflow := PackedInt64Array()
	inflow.resize(lakes)
	var drying := PackedInt64Array()
	drying.resize(lakes)
	var surface := PackedInt64Array()
	surface.resize(lakes)
	var is_outlet := PackedByteArray()
	is_outlet.resize(_n)
	for g in lakes:
		var bottom := rims[g]
		for cell in cells[g]: bottom = mini(bottom, height[cell])
		if rims[g] - bottom < 25:
			for cell in cells[g]:
				height[cell] = rims[g]
				_group[cell] = -1
			surface[g] = -(1 << 31)
			continue
		for cell in cells[g]:
			drying[g] += 600 + 6 * maxi(_temperature(_warmth[cell], rims[g]), 0)
			if _group[down[cell]] != g:
				is_outlet[cell] = 1
				inflow[g] += first[cell]
		if inflow[g] >= drying[g]:
			surface[g] = rims[g]
			open_lakes += 1
		else:
			surface[g] = bottom + (rims[g] - bottom) * (inflow[g] * 1000 / drying[g]) / 1000
			if surface[g] - bottom < 8: surface[g] = bottom # too little to stand: a dry salt flat
			salt_lakes += 1

	for c in _n: _flow[c] = 0 if _ocean[c] else _rain[c]
	for i in range(_n - 1, -1, -1):
		var cell := order[i]
		if is_outlet[cell] and _group[cell] >= 0:
			var g := _group[cell]
			_flow[cell] = 0 if inflow[g] == 0 else _flow[cell] * maxi(0, inflow[g] - drying[g]) / inflow[g]
		if down[cell] >= 0: _flow[down[cell]] += _flow[cell]

	var water := waters[SIM_LEVEL]
	var top := surfaces[SIM_LEVEL]
	var found := resources[SIM_LEVEL]
	var dry_salt := _salt(DRY_SALT)
	for c in _n:
		var g := _group[c]
		if _ocean[c]:
			water[c] = OCEAN
			top[c] = 0
		elif g >= 0 and height[c] < surface[g]:
			water[c] = LAKE
			top[c] = surface[g]
		elif g >= 0:
			water[c] = DRY_LAKE
			top[c] = height[c]
			if found[c] == 0 and HexWorld._shift(HexWorld._mix(dry_salt ^ c), 1) % 100 < 15: found[c] = SALT
		else:
			water[c] = 0
			top[c] = height[c]
	waters[SIM_LEVEL] = water
	surfaces[SIM_LEVEL] = top
	resources[SIM_LEVEL] = found

	var through := PackedByteArray()
	through.resize(_n)
	for c in _n:
		var g := _group[c]
		if g >= 0: through[c] = DEAD_END if surface[g] < rims[g] else OPEN if is_outlet[c] else HIDDEN
	_run_rivers(height, down, order, through)
	return height


const OPEN := 0
const HIDDEN := 1
const DEAD_END := 2

## About as many rivers as an atlas shows: those with enough water (less on steep ground), each followed up to its source.
func _run_rivers(height: PackedInt32Array, down: PackedInt32Array, order: PackedInt32Array, through: PackedByteArray) -> void:
	var fed := PackedByteArray()
	fed.resize(_n)
	var top := surfaces[SIM_LEVEL]
	downstream.fill(-1)
	for i in range(_n - 1, -1, -1):
		var c := order[i]
		var to := down[c]
		if _ocean[c] or to < 0 or through[c] == DEAD_END or _flow[c] <= 0: continue
		if not fed[c]:
			var slope := height[c] - maxi(height[to], 0)
			var need := RIVER_FLOW if slope <= STEEP_SLOPE \
				else maxi(RIVER_FLOW * STEEP_SLOPE * STEEP_SLOPE / (slope * slope), STEEP_FLOW)
			if _flow[c] < need or _icy(_temperature(_warmth[c], top[c]), _rain[c]): continue
		_run(c, down, fed, through)
	for i in _n:
		var at := order[i]
		if downstream[at] < 0: continue
		while not fed[at]:
			var best := -1
			for d in 6:
				var up := _nb[at * 6 + d]
				if down[up] == at and not _ocean[up] and (best < 0 or _flow[up] > _flow[best]): best = up
			if best < 0 or through[best] != OPEN or _flow[best] < SOURCE_FLOW \
				or _icy(_temperature(_warmth[best], top[best]), _rain[best]): break
			_run(best, down, fed, through)
			at = best


func _run(c: int, down: PackedInt32Array, fed: PackedByteArray, through: PackedByteArray) -> void:
	fed[down[c]] = 1
	if through[c] == HIDDEN: return
	downstream[c] = down[c]
	for d in 6:
		if _nb[c * 6 + d] == down[c]: _down_side[c] = d


## Marks a river running out of one hex through side d into the next, keeping the bigger size and flow on each.
static func _link(sides: PackedByteArray, carried: PackedByteArray, from: int, d: int, to: int, flow: int) -> void:
	var size := _river_size(flow)
	var code := _flow_code(flow)
	carried[from] = maxi(carried[from], code)
	carried[to] = maxi(carried[to], code)
	sides[from] = maxi(sides[from] >> 6, size) << 6 | (sides[from] & 63) | 1 << d
	sides[to] = maxi(sides[to] >> 6, size) << 6 | (sides[to] & 63) | 1 << (d + 3) % 6


## A flow squeezed into a byte: 16 steps for every doubling, so it's about 2 ^ (8 + code / 16). See WorldMap.FlowCode.
static func _flow_code(flow: int) -> int:
	var doublings := 0
	while flow >> (doublings + 1) > 0: doublings += 1
	return clampi((doublings - 8) * 16 + (((flow << 4) >> doublings) & 15), 1, 255)


static func _river_size(flow: int) -> int:
	var size := 0
	while size < 3 and flow >= RIVER_SIZES[size + 1]: size += 1
	return size


# ---- Land ----

static func _icy(temperature: int, rain: int) -> bool:
	return temperature < -150 or (temperature < -20 and rain >= 700 + 3 * (temperature + 150))


static func _classify(height: int, water: int, surface: int, temperature: int, rain: int, rugged: int, flow: int,
		coast: bool, beach: bool, summit: bool, scale: int) -> int:
	if water == OCEAN: return SHALLOW_WATER if height > -150 else WATER if height > -1800 else DEEP_WATER
	if water == LAKE: return SHALLOW_WATER if surface - height < 60 else WATER
	if water == DRY_LAKE and temperature >= 0: return SAND
	var steep := rugged * 1000 / scale
	if _icy(temperature, rain): return ICE_CAP
	if height >= 4400 or (height >= 3000 and summit): return PEAK
	if height >= 2200 or (height >= 1300 and steep >= 900): return MOUNTAIN
	if temperature < -60: return TUNDRA
	var dryness := 350 + 4 * maxi(temperature, 0)
	var wet := rain * 100 / dryness
	var desert := wet < 25 and temperature >= 80 # its hills are bare rock
	if height >= 1000: return HILL if steep >= 500 and not desert else HIGH_LAND
	if steep >= 400 or (height >= 700 and steep >= 200): return HIGH_LAND if desert else HILL

	if beach: return SAND
	if flow >= RIVER_SIZES[3]: return SWAMP if wet >= 120 and height < 100 else LOW_LAND
	if wet < 25: return LAND if not desert else DUNES if steep < 150 and not coast and flow < RIVER_FLOW else SAND
	if wet < 50: return LAND
	if height < 120 and steep < 80 and wet >= 110: return SWAMP
	if temperature >= 200 and wet >= 120: return JUNGLE
	if wet >= 90: return FOREST
	return LOW_LAND if height < 250 else LAND


## Vector3i(the biggest drop to a neighbour, 1 if none is higher, 1 if by the sea). Heights are of the surface.
static func _around(cell: int, surface: PackedInt32Array, water: PackedByteArray, nb: PackedInt32Array) -> Vector3i:
	var rugged := 0
	var summit := 1
	var coast := 0
	var own := surface[cell]
	for d in 6:
		var next := nb[cell * 6 + d]
		var other := surface[next]
		rugged = maxi(rugged, absi(own - other))
		if other > own: summit = 0
		if water[next] == OCEAN: coast = 1
	return Vector3i(rugged, summit, coast)


func _finish_level_3(height: PackedInt32Array) -> void:
	heights[SIM_LEVEL] = height
	var sides := rivers[SIM_LEVEL]
	var carried := flows[SIM_LEVEL]
	var warm := temperatures[SIM_LEVEL]
	var top := surfaces[SIM_LEVEL]
	var water := waters[SIM_LEVEL]
	for c in _n:
		warm[c] = _temperature(_warmth[c], top[c])
		if downstream[c] >= 0: _link(sides, carried, c, _down_side[c], downstream[c], _flow[c])
	rivers[SIM_LEVEL] = sides
	flows[SIM_LEVEL] = carried
	temperatures[SIM_LEVEL] = warm
	rains[SIM_LEVEL] = _rain
	var out := lands[SIM_LEVEL]
	_mark_shores(SIM_LEVEL, waves, _sand, water, top)
	var shore := shores[SIM_LEVEL]
	for c in _n:
		var around := _around(c, top, water, _nb)
		out[c] = _classify(height[c], water[c], top[c], warm[c], _rain[c], around.x, _flow[c] if downstream[c] >= 0 else 0,
			around.z == 1, shore[c] & 3 == 2 and water[c] != OCEAN and top[c] < CLIFF_LOW, around.y == 1, 1000)
	lands[SIM_LEVEL] = out


## How high each river's bed is in the middle of each level 3 hex: see WorldMap.RiverBeds.
@warning_ignore("integer_division")
func _river_beds() -> PackedInt32Array:
	var h3 := heights[SIM_LEVEL]
	var s3 := surfaces[SIM_LEVEL]
	var w3 := waters[SIM_LEVEL]
	var bed := PackedInt32Array()
	bed.resize(_n)
	var done := PackedByteArray()
	done.resize(_n)
	var waiting := PackedInt32Array()
	for start in _n:
		waiting.clear()
		var at := start
		while at >= 0 and not done[at]:
			done[at] = 1
			waiting.append(at)
			at = downstream[at]
		for i in range(waiting.size() - 1, -1, -1):
			var c := waiting[i]
			var to := downstream[c]
			bed[c] = h3[c] if w3[c] == 0 else s3[c]
			if w3[c] != 0 or to < 0 or _river_size(_flow[c]) == 0: continue
			var root := _isqrt(_flow[c])
			var lowest := h3[c] - mini(root * GORGE_CUT / 100, GORGE_MOST)
			bed[c] = mini(h3[c], maxi(maxi(bed[to] + GORGE_SLOPE / root, lowest), bed[to]))
	return bed


@warning_ignore("integer_division")
func _add_detail() -> void:
	var l := DEEPEST
	var h3 := heights[SIM_LEVEL]
	var s3 := surfaces[SIM_LEVEL]
	var w3 := waters[SIM_LEVEL]
	var nb4 := neighbours[l]
	var height := heights[l]
	var surface := surfaces[l]
	var water := waters[l]
	var warm := temperatures[l]
	var wet := rains[l]
	var size := _n * 7
	var flow := PackedInt64Array()
	flow.resize(size)
	var sides := rivers[l]
	var carried := flows[l]
	var detail := _salt(DETAIL_SALT)
	var smooth := PackedInt32Array()
	smooth.resize(size)
	for a in _n:
		var rugged := _around(a, s3, w3, _nb).x
		var bump := rugged / 5 + 15
		for p in 7:
			var c := a * 7 + p
			smooth[c] = h3[a] if p == 0 else (5 * h3[a] + 2 * h3[_nb[a * 6 + p - 1]]) / 7
			height[c] = smooth[c] + ((HexWorld._mix(detail ^ c) >> 1 & 0x7FFFFFFFFFFFFFFF) % 2001 - 1000) * bump / 1000
	for a in _n:
		var b := downstream[a]
		if b < 0: continue
		var side := _down_side[a]
		var back := (side + 3) % 6
		if _river_size(_flow[a]) == 0: # too small to have made a valley
			for c: int in [a * 7, a * 7 + side + 1, b * 7 + back + 1, b * 7]: height[c] = smooth[c]
			continue
		var mid := (h3[a] + h3[b]) / 2
		height[a * 7] = h3[a]
		smooth[a * 7] = h3[a]
		height[a * 7 + side + 1] = mid
		smooth[a * 7 + side + 1] = mid
		height[b * 7 + back + 1] = mid
		smooth[b * 7 + back + 1] = mid
		height[b * 7] = h3[b]
		smooth[b * 7] = h3[b]
	var shaped := _shape_shores(height, smooth)
	height = shaped[0]
	smooth = shaped[1]
	for a in _n:
		var kind := w3[a]
		for p in 7:
			var c := a * 7 + p
			var here := 0
			if kind == OCEAN: here = OCEAN if smooth[c] <= 0 else 0
			elif kind == LAKE: here = LAKE if smooth[c] < s3[a] else 0
			elif kind == DRY_LAKE: here = DRY_LAKE
			elif smooth[c] <= 0 and p > 0 and w3[_nb[a * 6 + p - 1]] == OCEAN: here = OCEAN
			water[c] = here
			if here == OCEAN: height[c] = mini(height[c], -1)
			elif here == LAKE: height[c] = mini(height[c], s3[a] - 1)
			else: height[c] = maxi(height[c], 1)
			surface[c] = 0 if here == OCEAN else s3[a] if here == LAKE else height[c]
			warm[c] = _temperature(_warmth[a], surface[c])
			wet[c] = _rain[a]

	# The gorges. Land types still go by the ground as it was (uncut). Shores are raised to the rivers that cross them.
	var uncut := surface.duplicate()
	var bed := _river_beds()
	for a in _n:
		var b := downstream[a]
		if b < 0: continue
		var drop := bed[a] - bed[b]
		var stream := _river_size(_flow[a]) == 0
		for step in 3:
			var c := a * 7 if step == 0 else a * 7 + _down_side[a] + 1 if step == 1 else b * 7 + (_down_side[a] + 3) % 6 + 1
			if water[c] != 0: continue
			var to := bed[a] if stream else bed[a] - drop * step / 3
			if height[c] < bed[b]: uncut[c] = maxi(bed[b], 1)
			height[c] = maxi(maxi(mini(height[c], to), bed[b]), 1)
			surface[c] = height[c]
			warm[c] = _temperature(_warmth[c / 7], surface[c])

	for a in _n:
		var b := downstream[a]
		if b < 0: continue
		var side := _down_side[a]
		var outer := a * 7 + side + 1
		var inner := b * 7 + (side + 3) % 6 + 1
		for pair in [[a * 7, outer], [outer, inner], [inner, b * 7]]:
			var from: int = pair[0]
			var to: int = pair[1]
			for d in 6:
				if nb4[from * 6 + d] != to: continue
				_link(sides, carried, from, d, to, _flow[a])
				flow[from] = maxi(flow[from], _flow[a])
				flow[to] = maxi(flow[to], _flow[a])
				break

	var found := resources[l]
	var deposit := _salt(DEPOSIT_SALT)
	var found3 := resources[SIM_LEVEL]
	for a in _n:
		if found3[a] != 0: found[a * 7 + HexWorld._shift(HexWorld._mix(deposit ^ a), 1) % 7] = found3[a]

	var wave := PackedInt32Array()
	wave.resize(size)
	var sand := PackedInt32Array()
	sand.resize(size)
	for c in size:
		if water[c] != OCEAN: continue
		var o := c / 7
		if w3[o] != OCEAN: o = _nb[o * 6 + c % 7 - 1] # cut into the land: like the sea in front of it
		wave[c] = waves[o]
		sand[c] = _sand[o]
	_mark_shores(l, wave, sand, water, surface)
	var shore := shores[l]

	var out := lands[l]
	for c in size:
		# The water is most of the planet, so it's done here rather than in _classify, which gives the same answers.
		var kind := water[c]
		var h := height[c]
		if kind == OCEAN:
			out[c] = SHALLOW_WATER if h > -150 else WATER if h > -1800 else DEEP_WATER
			continue
		if kind == LAKE:
			out[c] = SHALLOW_WATER if surface[c] - h < 60 else WATER
			continue
		var own := uncut[c]
		var rugged := 0
		var summit := true
		var coast := false
		var at := c * 6
		for d in 6:
			var next := nb4[at + d]
			var other := uncut[next]
			rugged = maxi(rugged, absi(own - other))
			if other > own: summit = false
			if water[next] == OCEAN: coast = true
		out[c] = _classify(h, kind, surface[c], warm[c], wet[c], rugged, flow[c], coast,
			shore[c] & 3 == 2 and surface[c] < CLIFF_LOW, summit, 450)
	heights[l] = height
	surfaces[l] = surface
	waters[l] = water
	temperatures[l] = warm
	rains[l] = wet
	rivers[l] = sides
	flows[l] = carried
	resources[l] = found
	lands[l] = out


@warning_ignore("integer_division")
func _sum_up(level: int) -> void:
	var span := 1
	for l in range(level, SIM_LEVEL): span *= 7
	var size := _n / span
	var least := SIM_LEVEL - level + 1
	var land3 := lands[SIM_LEVEL]
	var height3 := heights[SIM_LEVEL]
	var surface3 := surfaces[SIM_LEVEL]
	var warm3 := temperatures[SIM_LEVEL]
	var rain3 := rains[SIM_LEVEL]
	var water3 := waters[SIM_LEVEL]
	var found3 := resources[SIM_LEVEL]
	var out := lands[level]
	var height := heights[level]
	var surface := surfaces[level]
	var water := waters[level]
	var warm := temperatures[level]
	var wet := rains[level]
	var found := resources[level]
	var shore := shores[level]
	var few := 4 if level == 1 else 2
	var counts := PackedInt32Array()
	counts.resize(LAND_COUNT)
	for x in size:
		counts.fill(0)
		var h := 0
		var wet_h := 0
		var s := 0
		var t := 0
		var r := 0
		var lake := 0
		var ocean := 0
		var sandy := 0
		var buried := 0
		var wave := 0
		var best := 0
		for c in range(x * span, (x + 1) * span):
			counts[land3[c]] += 1
			h += height3[c]
			s += surface3[c]
			t += warm3[c]
			r += rain3[c]
			if water3[c] == LAKE: lake += 1
			if water3[c] == OCEAN:
				ocean += 1
				wave += waves[c]
				if _sand[c] >= SOME_SAND: sandy += 1
				if _sand[c] >= PLENTY_OF_SAND: buried += 1
			if water3[c] == LAKE or water3[c] == OCEAN: wet_h += height3[c]
			if found3[c] > best: best = found3[c]
		var most := 0
		for i in range(1, LAND_COUNT):
			if counts[i] > counts[most]: most = i
		out[x] = most
		height[x] = wet_h / (lake + ocean) if most <= SHALLOW_WATER and lake + ocean > 0 else h / span
		water[x] = 0 if most > SHALLOW_WATER else LAKE if lake > ocean else OCEAN
		surface[x] = 0 if water[x] == OCEAN else maxi(s / span, 1)
		warm[x] = t / span
		wet[x] = r / span
		found[x] = best
		if water[x] == OCEAN: shore[x] = (2 if buried >= few else 1 if sandy >= few else 0) | mini(wave / ocean / 250, 3) << 2
	var nb := neighbours[level]
	var sides := rivers[level]
	var carried := flows[level]
	for a in _n:
		var b := downstream[a]
		if b < 0 or _river_size(_flow[a]) < least: continue
		var from := a / span
		var to := b / span
		if from == to: continue
		for d in 6:
			if nb[from * 6 + d] == to:
				_link(sides, carried, from, d, to, _flow[a])
				break
	lands[level] = out
	heights[level] = height
	surfaces[level] = surface
	waters[level] = water
	temperatures[level] = warm
	rains[level] = wet
	resources[level] = found
	shores[level] = shore
	rivers[level] = sides
	flows[level] = carried


# ---- Noise and other helpers ----

func _salt(salt: int) -> int:
	return HexWorld._mix(_seed_mix ^ salt)


## Smooth random values on level amps.size() (2 or 3). See WorldMap.Noise.
@warning_ignore("integer_division")
func _noise(salt: int, amps: Array) -> PackedInt32Array:
	var values := PackedInt32Array()
	for level in range(1, amps.size() + 1):
		var nb := neighbours[level]
		var size := nb.size() / 6
		var key := _salt(salt + level - 1)
		var amp: int = amps[level - 1]
		var next := PackedInt32Array()
		next.resize(size)
		for n in size:
			next[n] = (values[n / 7] if level > 1 else 0) + ((HexWorld._mix(key ^ n) >> 1 & 0x7FFFFFFFFFFFFFFF) % 2001 - 1000) * amp / 1000
		values = _blur(_blur(next, nb), nb)
	return values


static func _blur(values: PackedInt32Array, nb: PackedInt32Array) -> PackedInt32Array:
	var size := values.size()
	var blurred := PackedInt32Array()
	blurred.resize(size)
	for c in size:
		var at := c * 6
		blurred[c] = (values[c] * 2 + values[nb[at]] + values[nb[at + 1]] + values[nb[at + 2]] + values[nb[at + 3]]
			+ values[nb[at + 4]] + values[nb[at + 5]]) / 8
	return blurred


## Steps from the nearest source (where sources is 1), stopping at limit. -1 if out of reach.
func _distances(sources: PackedByteArray, limit: int) -> PackedInt32Array:
	var distance := PackedInt32Array()
	distance.resize(_n)
	distance.fill(-1)
	var queue := PackedInt32Array()
	for c in _n:
		if sources[c]:
			distance[c] = 0
			queue.append(c)
	var head := 0
	while head < queue.size():
		var cell := queue[head]
		head += 1
		if distance[cell] >= limit: continue
		for d in 6:
			var next := _nb[cell * 6 + d]
			if distance[next] >= 0: continue
			distance[next] = distance[cell] + 1
			queue.append(next)
	return distance


## The dice: SplitMix64, as in WorldMap.Dice.
func _below(n: int) -> int:
	var value := HexWorld._mix(_state)
	_state += -7046029254386353131 # 0x9E3779B97F4A7C15
	return HexWorld._remainder(value, n)


static func _max(values: PackedInt32Array) -> int:
	var best := 0
	for v in values: best = maxi(best, v)
	return best


static func _isqrt(x: int) -> int:
	var r := int(sqrt(float(x)))
	while r * r > x: r -= 1
	while (r + 1) * (r + 1) <= x: r += 1
	return r
