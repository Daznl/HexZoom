class_name WorldMap
## Makes a world the way a real one is made, on the level 3 hexes: plates of rock, a sea filled to a level, wind and rain,
## rivers cutting valleys, lakes, and land types from all of that. Level 4 adds detail, levels 1 and 2 sum up level 3.
## A line-for-line copy of dotnet/HexZoom.Core/WorldMap.cs, where every step is explained. It must use the dice and the
## arithmetic in exactly the same order, so change both together and run tests/parity.py. Every number is whole.

const SIM_LEVEL := 3
const DEEPEST := 4
const RIVER_FLOW := 12000
const RIVER_SIZES: Array[int] = [12000, 72000, 480000, 3000000]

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
const CHAIN_LENGTH := 5 # a hotspot leaves a chain of this many volcanoes, each 3 hexes behind the last
const ARC_VENTS := 120 # the chance, per thousand, of a volcano on each hex along an island arc's crest
const RIDGE_TOP := -1000 # mid-ocean ridges stay at least this deep, unless a volcano stands on them
const PROFILES: Array = [
	[],
	[4200, 4000, 3300, 2400, 1600, 900, 400, 150],
	[2000, 3800, 2900, 1600, 700, 250],
	[-2800, -1000, -250],
	[1000, 2200, 2000, 1300, 500],
	[-1000, -350, 350, 200],
	[2200, 1300, 550, 150],
	[1000, 450, 100]]
const SIDE_X: Array[int] = [100, 50, -50, -100, -50, 50]
const SIDE_Y: Array[int] = [0, 87, 87, 0, -87, -87]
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
const BEACH_SALT := 20
const VOLCANO_SALT := 21
const ARC_SALT := 22
const CLIMATE_SALT := 23

# The climate areas, at their middles (fading out to their edges).
const WARM_POOL := 80 # how much warmer the sea and land are, in tenths of a degree
const COLD_POOL := -100
const WINDS_MEET := 250 # how much more of the air's water falls, per thousand, as the air is pushed up
const RECYCLED := 300 # how much more of the rain the forests breathe back into the air, per thousand
const POOL_REACH := 12 # the warm and cold pools lie at sea within this many level 3 hexes of a coast

const EROSION_PASSES := 6
const EROSION := 12
const SILTING := 50
# Waves: see WorldMap.WearCoasts.
const WAVE_PASSES := 6
const WAVE_CUT := 60
const WAVE_FLOOR := -30
const HARDNESS := 2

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
var resources: Array[PackedByteArray] = []
## One per plate: {"id", "heading", "speed", "grow", "size", "continental"}
var plates: Array[Dictionary] = []
var water_share := 0
var wind := 0
## The middles of the hot, cold and wet areas (level 3 hexes, in that order): a warm pool of sea, cold water welling up
## off a coast, and a place where the winds meet.
var climate_areas := PackedInt32Array([-1, -1, -1])
var open_lakes := 0
var salt_lakes := 0
var downstream := PackedInt32Array() # for each level 3 hex, where its river goes, or -1

var _n := 0
var _nb := PackedInt32Array()
var _seed_mix := 0
var _state := 0
var _plate := PackedInt32Array()
var _continental := PackedByteArray()
var _from_sea := PackedInt32Array()
var _tectonic := PackedInt32Array()
var _from_edge := PackedInt32Array()
var _hotspot := PackedByteArray()
var _volcanic := PackedByteArray() # under a volcano: hard rock the waves wear slowly
var _warmth := PackedInt32Array()
var _rain := PackedInt32Array()
var _ocean := PackedByteArray()
var _flow := PackedInt64Array()
var _down_side := PackedInt32Array()
var _group := PackedInt32Array()


func _init(world_seed: int, planet: Planet) -> void:
	seed = world_seed
	radius = planet.radius
	deepest = DEEPEST if planet.levels >= DEEPEST else SIM_LEVEL
	neighbours = planet.neighbour_tables(deepest)
	_n = planet.count(SIM_LEVEL)
	_nb = neighbours[SIM_LEVEL]
	_seed_mix = HexWorld._mix(HexWorld._mix(world_seed) ^ 0x6E0106)
	_state = HexWorld._mix(_seed_mix ^ 0xD1CE)
	for list: Array in [lands, heights, surfaces, waters, temperatures, rains, rivers, resources]: list.clear()
	for level in deepest + 1:
		var size := planet.count(level) if level > 0 else 0
		var bytes := PackedByteArray()
		bytes.resize(size)
		var ints := PackedInt32Array()
		ints.resize(size)
		for list: Array in [lands, waters, rivers, resources]: list.append(bytes.duplicate())
		for list: Array in [heights, surfaces, temperatures, rains]: list.append(ints.duplicate())
	for packed in [_plate, _from_sea, _tectonic, _from_edge, _warmth, _rain, downstream, _down_side, _group]:
		packed.resize(_n)
	_continental.resize(_n)
	_hotspot.resize(_n)
	_volcanic.resize(_n)
	_ocean.resize(_n)
	_flow.resize(_n)

	# The land: plates, continents, the rock's height and its volcanoes, then the sea poured in, and what lies in the
	# rock.
	_grow_plates()
	_grow_continents()
	var height := _raise()
	height = _fill_with_water(height)
	_place_resources(height)
	# The water, working on that land: weather, rivers wearing it down, waves wearing the coasts, lakes, then land types
	# from it all.
	_make_weather(height)
	_find_ocean(height)
	for i in EROSION_PASSES: height = _erode(height)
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

	var crust := PackedInt32Array()
	crust.resize(_n)
	crust.fill(-1)
	var budgets: Array[int] = []
	var sizes: Array[int] = []
	var queue := PackedInt32Array()
	for i in continents:
		budgets.append(maxi(1, target * weights[i] / total))
		crust[middles[i]] = i
		sizes.append(1)
		queue.append(middles[i])
	var head := 0
	while head < queue.size():
		var cell := queue[head]
		head += 1
		var i := crust[cell]
		if sizes[i] >= budgets[i]: continue
		var open := false
		for d in 6:
			var next := _nb[cell * 6 + d]
			if crust[next] >= 0: continue
			if sizes[i] < budgets[i] and _below(100) < fertile[next]:
				crust[next] = i
				sizes[i] += 1
				queue.append(next)
			else: open = true
		if open and sizes[i] < budgets[i]: queue.append(cell)
	for c in _n:
		_continental[c] = 1 if crust[c] >= 0 else 0
		if crust[c] >= 0: plates[_plate[c]]["continental"] += 1


func _raise() -> PackedInt32Array:
	var ocean_floor := PackedByteArray()
	ocean_floor.resize(_n)
	for c in _n: ocean_floor[c] = 1 - _continental[c]
	var from_sea := _distances(ocean_floor, 1 << 30)
	var from_land := _distances(_continental, 1 << 30)
	for c in _n: _from_sea[c] = 99 if from_sea[c] < 0 else from_sea[c]
	var noise := _noise(HEIGHT_SALT, [1800, 1100, 500])
	var rugged := _noise(RUGGED_SALT, [0, 1400, 1600])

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
		if _from_edge[cell] + 1 >= REACH: continue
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
		if s >= 0:
			var kind := _edge_kind(press[s], _continental[s] == 1, _continental[across[s]] == 1, _plate[s] < _plate[across[s]])
			_tectonic[c] = kind
			var profile: Array = PROFILES[kind]
			var k := _from_edge[c]
			if k < profile.size():
				lift = profile[k] * mini(absi(press[s]), 500) / 450
				if lift > 0: lift = lift * clampi(1000 + rugged[c], 250, 1600) / 1000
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
		if _tectonic[c] != ARC or _from_edge[c] != 1: continue
		var key := HexWorld._mix(arc_salt ^ c)
		var more := HexWorld._mix(key)
		if HexWorld._shift(key, 1) % 1000 < ARC_VENTS:
			_dome(volcano, c, 2 + HexWorld._shift(more, 1) % 2, 1500 + HexWorld._shift(HexWorld._mix(more), 1) % 2001, false)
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
	water_share = 62 + _below(9)
	var sorted := height.duplicate()
	sorted.sort()
	var sea := sorted[_n * water_share / 100]
	for c in _n: height[c] -= sea
	# Mid-ocean ridges stay deep under the sea, unless a volcano stands on one.
	var ridge_reach: int = PROFILES[RIDGE].size()
	for c in _n:
		if _tectonic[c] == RIDGE and not _continental[c] and not _volcanic[c] and _from_edge[c] < ridge_reach:
			height[c] = mini(height[c], RIDGE_TOP)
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


func _make_weather(height: PackedInt32Array) -> void:
	wind = _below(6)
	var areas := _place_climate_areas(height)
	var hot: PackedInt32Array = areas[0]
	var cold: PackedInt32Array = areas[1]
	var meet: PackedInt32Array = areas[2]
	var warmth := _noise(WARMTH_SALT, [2200, 900, 0])
	for c in _n: _warmth[c] = 145 + warmth[c] * 2 / 11 + (WARM_POOL * hot[c] + COLD_POOL * cold[c]) / 1000

	var nb2 := neighbours[2]
	var n2 := _n / 7
	var high := PackedInt32Array()
	high.resize(n2)
	var heat := PackedInt32Array()
	heat.resize(n2)
	var sea := PackedByteArray()
	sea.resize(n2)
	var meeting := PackedInt32Array()
	meeting.resize(n2)
	for x in n2:
		var total := 0
		var warm := 0
		var wet := 0
		var met := 0
		for p in 7:
			var c := x * 7 + p
			met += meet[c]
			total += height[c]
			warm += _temperature(_warmth[c], height[c])
			if height[c] <= 0: wet += 1
		high[x] = total / 7
		heat[x] = warm / 7
		sea[x] = 1 if wet >= 4 else 0
		meeting[x] = met / 7
	var bend := _noise(WIND_SALT, [1000, 400])
	var winds := PackedInt32Array()
	winds.resize(n2)
	for x in n2: winds[x] = (wind + (5 if bend[x] < -60 else 1 if bend[x] > 60 else 0)) % 6

	var water := PackedInt32Array()
	water.resize(n2)
	var fallen := PackedInt32Array()
	fallen.resize(n2)
	var next := PackedInt32Array()
	next.resize(n2)
	for round in 48:
		for x in n2:
			var w := winds[x]
			var up := nb2[x * 6 + (w + 3) % 6]
			var inflow := (2 * water[up] + water[nb2[x * 6 + (w + 2) % 6]] + water[nb2[x * 6 + (w + 4) % 6]]) / 4
			if sea[x]:
				next[x] = mini(6000, inflow + 300 + 3 * maxi(heat[x], 0))
				fallen[x] = 0
				continue
			var climb := maxi(0, high[x] - maxi(high[up], 0))
			var share := mini(900, 120 + climb * 1000 / 2500 + (80 if heat[x] < 0 else 0) + WINDS_MEET * meeting[x] / 1000)
			var rain := inflow * share / 1000
			next[x] = inflow - rain + rain * (350 + RECYCLED * meeting[x] / 1000) / 1000
			fallen[x] = rain
		var swap := water
		water = next
		next = swap

	for c in _n: _rain[c] = fallen[c / 7] * 2
	var smooth := _blur(_rain, _nb)
	for c in _n:
		var up := _nb[c * 6 + (winds[c / 7] + 3) % 6]
		var climb := maxi(0, height[c] - maxi(height[up], 0))
		_rain[c] = smooth[c] * (1000 + mini(climb, 2000) * 400 / 1000) / 1000 if height[c] > 0 else 0


## Three areas with their own climate, spread well apart, each covering about a tenth of the planet and fading out towards
## a ragged edge: a warm pool of sea, cold water welling up along a coast, and a place over land where the winds meet.
## Returns how strongly each level 3 hex feels each area, per thousand. As in WorldMap.PlaceClimateAreas.
func _place_climate_areas(height: PackedInt32Array) -> Array:
	var land := PackedByteArray()
	land.resize(_n)
	var sea := PackedByteArray()
	sea.resize(_n)
	for c in _n:
		land[c] = 1 if height[c] > 0 else 0
		sea[c] = 1 - land[c]
	var to_land := _distances(land, POOL_REACH)
	var to_sea := _distances(sea, 1 << 30)
	var coastal := PackedByteArray()
	coastal.resize(_n)
	var inland := PackedByteArray()
	inland.resize(_n)
	for c in _n:
		coastal[c] = 1 if sea[c] and to_land[c] > 0 else 0
		inland[c] = 1 if land[c] and to_sea[c] >= 6 else 0
	var chosen := PackedByteArray()
	chosen.resize(_n)
	var edge := _noise(CLIMATE_SALT, [0, 900, 300])
	var reach := _isqrt(_n * 10 / 314)
	var areas := []
	for i in 3:
		var middle := _pick(coastal if i < 2 else inland, sea if i < 2 else land, chosen)
		chosen[middle] = 1
		climate_areas[i] = middle
		areas.append(_patch(middle, reach, edge))
	return areas


## A hex among the wanted ones (or the fallback ones, or anywhere), as far as the dice allow from the chosen ones.
func _pick(wanted: PackedByteArray, fallback: PackedByteArray, chosen: PackedByteArray) -> int:
	var count := wanted.count(1)
	if count == 0:
		wanted = fallback
		count = wanted.count(1)
	if count == 0:
		wanted = PackedByteArray()
		wanted.resize(_n)
		wanted.fill(1)
	var apart := _distances(chosen, 1 << 30)
	var furthest := -1
	for c in _n:
		if wanted[c]: furthest = maxi(furthest, apart[c])
	var far := PackedInt32Array()
	for c in _n:
		if wanted[c] and (furthest < 0 or apart[c] * 4 >= furthest * 3): far.append(c)
	return far[_below(far.size())]


## How strongly each hex feels an area round centre, per thousand: nearly all of it over most of the area, fading smoothly
## to nothing about radius hexes out, further or nearer where edge (per thousand) says.
func _patch(centre: int, radius: int, edge: PackedInt32Array) -> PackedInt32Array:
	var strength := PackedInt32Array()
	strength.resize(_n)
	var reach := radius * radius * 10000
	var most := radius * 3 / 2 + 1
	var cells := PackedInt32Array([centre])
	var xs := PackedInt32Array([0])
	var ys := PackedInt32Array([0])
	var steps := PackedInt32Array([0])
	var seen := PackedByteArray()
	seen.resize(_n)
	seen[centre] = 1
	var i := 0
	while i < cells.size():
		var cell := cells[i]
		var away := xs[i] * xs[i] + ys[i] * ys[i]
		var here := reach * (1000 + clampi(edge[cell], -500, 500)) / 1000
		if away < here:
			var t := away * 1000 / here
			strength[cell] = 1000 - t * t / 1000
		if steps[i] < most:
			for d in 6:
				var next := _nb[cell * 6 + d]
				if seen[next]: continue
				seen[next] = 1
				cells.append(next)
				xs.append(xs[i] + SIDE_X[d])
				ys.append(ys[i] + SIDE_Y[d])
				steps.append(steps[i] + 1)
		i += 1
	return strength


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


## See WorldMap.WearCoasts.
@warning_ignore("integer_division")
func _wear_coasts(height: PackedInt32Array) -> PackedInt32Array:
	var cut := PackedInt32Array()
	cut.resize(_n)
	for wave in WAVE_PASSES:
		if wave > 0: _find_ocean(height)
		for c in _n:
			cut[c] = 0
			if height[c] <= 0: continue
			var open := 0
			for d in 6:
				if _ocean[_nb[c * 6 + d]]: open += 1
			if open <= 3: continue
			cut[c] = WAVE_CUT * (open - 3) / (HARDNESS if _volcanic[c] else 1)
		for c in _n:
			if cut[c] > 0: height[c] = height[c] - cut[c] if height[c] > cut[c] else WAVE_FLOOR
	_find_ocean(height)
	return height


func _gather(down: PackedInt32Array, order: PackedInt32Array) -> PackedInt64Array:
	var flow := PackedInt64Array()
	flow.resize(_n)
	for c in _n: flow[c] = 0 if _ocean[c] else _rain[c]
	for i in range(_n - 1, -1, -1):
		var cell := order[i]
		if down[cell] >= 0: flow[down[cell]] += flow[cell]
	return flow


func _erode(height: PackedInt32Array) -> PackedInt32Array:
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
		height[cell] = lowered
	for c in _n:
		if not _ocean[c] and filled[c] > height[c]: height[c] += (filled[c] - height[c]) * SILTING / 100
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

	for c in _n:
		downstream[c] = -1
		var g := _group[c]
		if _ocean[c] or down[c] < 0 or _flow[c] < RIVER_FLOW: continue
		if g >= 0 and not (is_outlet[c] and surface[g] == rims[g]): continue
		downstream[c] = down[c]
		for d in 6:
			if _nb[c * 6 + d] == down[c]: _down_side[c] = d
	return height


## Marks a river running out of one hex through side d into the next, keeping the bigger size on each.
static func _link(sides: PackedByteArray, from: int, d: int, to: int, size: int) -> void:
	sides[from] = maxi(sides[from] >> 6, size) << 6 | (sides[from] & 63) | 1 << d
	sides[to] = maxi(sides[to] >> 6, size) << 6 | (sides[to] & 63) | 1 << (d + 3) % 6


static func _river_size(flow: int) -> int:
	var size := 0
	while size < 3 and flow >= RIVER_SIZES[size + 1]: size += 1
	return size


# ---- Land ----

static func _classify(height: int, water: int, surface: int, temperature: int, rain: int, rugged: int, flow: int,
		coast: bool, summit: bool, scale: int, key: int) -> int:
	if water == OCEAN: return SHALLOW_WATER if height > -150 else WATER if height > -1800 else DEEP_WATER
	if water == LAKE: return SHALLOW_WATER if surface - height < 60 else WATER
	if water == DRY_LAKE: return SAND
	var steep := rugged * 1000 / scale
	if (temperature < -60 and rain >= 150) or temperature < -120: return ICE_CAP
	if height >= 4400 or (height >= 3000 and summit): return PEAK
	if height >= 2200 or (height >= 1300 and steep >= 900): return MOUNTAIN
	if temperature < -20: return TUNDRA
	if height >= 1000: return HILL if steep >= 500 else HIGH_LAND
	if steep >= 400 or (height >= 700 and steep >= 200): return HILL

	var dryness := 350 + 4 * maxi(temperature, 0)
	var wet := rain * 100 / dryness
	if flow >= RIVER_SIZES[2]: return SWAMP if wet >= 120 and height < 100 else LOW_LAND
	if wet < 25: return DUNES if steep < 150 and not coast and flow < RIVER_FLOW else SAND
	var beach := coast and temperature >= 120 and height < 80 and HexWorld._shift(key, 1) % 3 == 0
	if wet < 50: return SAND if beach else LAND
	if height < 120 and steep < 80 and wet >= 110: return SWAMP
	if temperature >= 200 and wet >= 120: return JUNGLE
	if wet >= 90: return FOREST
	if beach: return SAND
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
	var warm := temperatures[SIM_LEVEL]
	var top := surfaces[SIM_LEVEL]
	var water := waters[SIM_LEVEL]
	for c in _n:
		warm[c] = _temperature(_warmth[c], top[c])
		if downstream[c] >= 0: _link(sides, c, _down_side[c], downstream[c], _river_size(_flow[c]))
	rivers[SIM_LEVEL] = sides
	temperatures[SIM_LEVEL] = warm
	rains[SIM_LEVEL] = _rain
	var out := lands[SIM_LEVEL]
	var beach := _salt(BEACH_SALT + SIM_LEVEL)
	for c in _n:
		var around := _around(c, top, water, _nb)
		out[c] = _classify(height[c], water[c], top[c], warm[c], _rain[c], around.x, _flow[c] if downstream[c] >= 0 else 0,
			around.z == 1, around.y == 1, 1000, HexWorld._mix(beach ^ c))
	lands[SIM_LEVEL] = out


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
		var mid := (h3[a] + h3[b]) / 2
		height[a * 7] = h3[a]
		smooth[a * 7] = h3[a]
		height[a * 7 + side + 1] = mid
		smooth[a * 7 + side + 1] = mid
		height[b * 7 + back + 1] = mid
		smooth[b * 7 + back + 1] = mid
		height[b * 7] = h3[b]
		smooth[b * 7] = h3[b]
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

	for a in _n:
		var b := downstream[a]
		if b < 0: continue
		var side := _down_side[a]
		var size_class := _river_size(_flow[a])
		var outer := a * 7 + side + 1
		var inner := b * 7 + (side + 3) % 6 + 1
		for pair in [[a * 7, outer], [outer, inner], [inner, b * 7]]:
			var from: int = pair[0]
			var to: int = pair[1]
			for d in 6:
				if nb4[from * 6 + d] != to: continue
				_link(sides, from, d, to, size_class)
				flow[from] = maxi(flow[from], _flow[a])
				flow[to] = maxi(flow[to], _flow[a])
				break

	var found := resources[l]
	var deposit := _salt(DEPOSIT_SALT)
	var found3 := resources[SIM_LEVEL]
	for a in _n:
		if found3[a] != 0: found[a * 7 + HexWorld._shift(HexWorld._mix(deposit ^ a), 1) % 7] = found3[a]

	var out := lands[l]
	var beach := _salt(BEACH_SALT + l)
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
		if kind == DRY_LAKE:
			out[c] = SAND
			continue
		var own := surface[c]
		var rugged := 0
		var summit := true
		var coast := false
		var at := c * 6
		for d in 6:
			var next := nb4[at + d]
			var other := surface[next]
			rugged = maxi(rugged, absi(own - other))
			if other > own: summit = false
			if water[next] == OCEAN: coast = true
		out[c] = _classify(h, kind, own, warm[c], wet[c], rugged, flow[c], coast, summit, 450, HexWorld._mix(beach ^ c))
	heights[l] = height
	surfaces[l] = surface
	waters[l] = water
	temperatures[l] = warm
	rains[l] = wet
	rivers[l] = sides
	resources[l] = found
	lands[l] = out


@warning_ignore("integer_division")
func _sum_up(level: int) -> void:
	var span := 1
	for l in range(level, SIM_LEVEL): span *= 7
	var size := _n / span
	var least := SIM_LEVEL - level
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
		var best := 0
		for c in range(x * span, (x + 1) * span):
			counts[land3[c]] += 1
			h += height3[c]
			s += surface3[c]
			t += warm3[c]
			r += rain3[c]
			if water3[c] == LAKE: lake += 1
			if water3[c] == OCEAN: ocean += 1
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
	var nb := neighbours[level]
	var sides := rivers[level]
	for a in _n:
		var b := downstream[a]
		if b < 0 or _river_size(_flow[a]) < least: continue
		var from := a / span
		var to := b / span
		if from == to: continue
		for d in 6:
			if nb[from * 6 + d] == to:
				_link(sides, from, d, to, _river_size(_flow[a]))
				break
	lands[level] = out
	heights[level] = height
	surfaces[level] = surface
	waters[level] = water
	temperatures[level] = warm
	rains[level] = wet
	resources[level] = found
	rivers[level] = sides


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
