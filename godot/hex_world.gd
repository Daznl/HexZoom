class_name HexWorld
## A world file shared with the hexzoom command: a seed, a radius and a list of edits.
## Terrain must match dotnet/HexZoom.Core (HexWorld.cs, Terrain.cs and WorldMap.cs) exactly. tests/parity.py checks it.
## The land comes from the generated world (world_map.gd). Inside a biome, altitude or high/low edit, it's rolled from those
## the old way instead (ROLLS, OVERVIEW) and smoothed.

const BIOMES: Array[String] = ["Mountain", "Plains", "Desert", "Water", "Forest", "Swamp"]
const ALTITUDES: Array[String] = ["Low", "Middle", "High"]
const HIGH_LOW: Array[String] = ["Low", "High"]
const LANDS: Array[String] = ["DeepWater", "Water", "ShallowWater", "Sand", "Dunes", "LowLand", "Land", "Hill",
	"HighLand", "Mountain", "Peak", "IceCap", "Forest", "Swamp", "Jungle", "Tundra"]
const RESOURCES: Array[String] = ["None", "Marble", "Salt", "Coal", "Iron", "Tin", "Copper", "Oil", "Silver", "Gold", "Gems"]
const WATERS: Array[String] = ["None", "Ocean", "Lake", "DryLake"]
# The biome each land belongs to, for edits that start from generated land. The same as TerrainRules.BiomeOf.
const BIOME_OF: Array[int] = [3, 3, 3, 2, 2, 1, 1, 0, 0, 0, 0, 0, 4, 5, 4, 1]
const MAX_LEVELS := 4
const MAX_RADIUS := 40
const NEW_RADIUS := 30
const MAX_HEXES := 1000000 # on the deepest level. Fewer levels are shown if there would be more.

# [land, weight] choices, indexed by biome * 6 + altitude * 2 + high/low. The same as TerrainRules.Weights.
const ROLLS := [
	[[8, 80], [7, 20]], [[8, 70], [9, 30]], [[9, 70], [8, 30]], [[9, 80], [10, 20]], [[10, 70], [9, 30]], [[10, 50], [11, 50]],
	[[5, 70], [6, 30]], [[6, 60], [5, 40]], [[6, 80], [5, 10], [12, 10]], [[6, 75], [7, 15], [12, 10]], [[7, 60], [6, 40]], [[7, 80], [6, 15], [8, 5]],
	[[3, 90], [5, 10]], [[3, 70], [4, 30]], [[4, 50], [3, 50]], [[4, 80], [3, 20]], [[8, 60], [4, 40]], [[8, 80], [9, 20]],
	[[0, 95], [1, 5]], [[0, 80], [1, 20]], [[1, 90], [0, 10]], [[1, 80], [2, 20]], [[2, 85], [1, 15]], [[2, 95], [1, 5]],
	[[12, 70], [5, 20], [13, 10]], [[12, 80], [6, 20]], [[12, 85], [6, 15]], [[12, 90], [7, 10]], [[12, 60], [7, 40]], [[7, 60], [12, 40]],
	[[13, 70], [2, 15], [5, 15]], [[13, 80], [5, 20]], [[13, 60], [5, 40]], [[13, 50], [12, 30], [5, 20]], [[5, 60], [13, 40]], [[5, 50], [12, 30], [6, 20]]]

# How a hex above level 4 looks, by biome, then altitude + 1 (0 means no altitude). The same as TerrainRules.Overview.
const OVERVIEW := [[9, 8, 9, 10], [6, 5, 6, 7], [3, 3, 4, 8], [1, 0, 1, 2], [12, 12, 12, 7], [13, 13, 13, 5]]

# How high each land stands where the generator made something else, as in TerrainRules.Reshape: the lowest and highest, in
# metres. For water, how deep it is.
const STANDS := [[300, 300], [80, 80], [10, 10], [10, 1000], [40, 1000], [20, 500], [60, 1200], [500, 1800], [1000, 2500],
	[2200, 4400], [4500, 9000], [50, 9000], [60, 1800], [10, 300], [60, 1200], [50, 2000]]
const CHUNK := 2048

const EDITED := 1 # a biome, altitude or high/low edit applies, so the land is rolled from those
const SMOOTH_LEVEL := 4 # the level whose land is smoothed: see _vote

var path: String
var data: Dictionary
var planet: Planet
var map: WorldMap
var lands: Array[PackedByteArray] = [] # for each level, the land of every hex by number
var tops: Array[PackedInt32Array] = [] # and how many metres above the sea its surface is, where edits have changed it too
var tallest := PackedInt32Array() # each level's highest and lowest tops
var lowest := PackedInt32Array()
var roofs := PackedInt32Array() # the highest top in and around each level 2 hex, for the shader to skip empty air

# Everything decided about each hex so far, for each level, by number. -1 means not decided.
var _random: Array[PackedInt64Array] = []
var _biome: Array[PackedByteArray] = []
var _altitude: Array[PackedByteArray] = []
var _high_low: Array[PackedByteArray] = [] # 255 for none
var _rolled: Array[PackedByteArray] = [] # 255 for none
var _painted: Array[PackedByteArray] = [] # 255 for none
var _flags: Array[PackedByteArray] = []
var _edits: Array[Dictionary] = [] # for each level, number -> edit
var _unsmoothed := PackedByteArray() # level 4's land before smoothing
var _first := PackedByteArray() # level 4's land after the first smoothing pass
var _around := PackedInt32Array() # level 4's neighbours: see Planet.neighbours_on
var _digest := ""
var _peaks := PackedInt32Array() # each level's highest top before any edits


# ---- Loading and saving ----

## Reads the file again if it has changed. Returns true if it had.
func reload() -> bool:
	if not FileAccess.file_exists(path): return false
	var digest := FileAccess.get_md5(path)
	if digest == "" or digest == _digest: return false
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	if not parsed is Dictionary: return false
	var before: Dictionary = data.get("Edits", {}) if data else {}
	data = parsed
	var defaults := {"Seed": 0, "Radius": 5, "Levels": 4} # files without a radius are from when it was always 5
	for key in defaults: data[key] = int(data.get(key, defaults[key])) # JSON numbers arrive as decimals
	if not data.get("Edits") is Dictionary: data["Edits"] = {}
	_digest = digest
	var radius := clampi(data["Radius"], 1, MAX_RADIUS)
	var levels := clampi(data["Levels"], 1, MAX_LEVELS)
	while levels > 1 and Planet.count_at(radius, levels) > MAX_HEXES: levels -= 1

	if planet == null or planet.radius != radius or planet.levels != levels or map == null or map.seed != data["Seed"]:
		planet = Planet.new(radius, levels)
		map = WorldMap.new(data["Seed"], planet)
		_index_edits()
		_fill_all()
		_peaks.clear()
		lowest.clear()
		for level in range(1, levels + 1):
			var sorted: PackedInt32Array = map.surfaces[level].duplicate()
			sorted.sort()
			lowest.append(sorted[0])
			_peaks.append(sorted[-1])
		_find_roofs()
		_raise_all()
		return true
	# Same planet: only work out again what's inside edits that changed.
	_index_edits()
	var changed: Array[String] = []
	for address: String in before:
		if before[address] != data["Edits"].get(address): changed.append(address)
	for address: String in data["Edits"]:
		if not before.has(address): changed.append(address)
	if changed.size() > 50: _fill_all()
	else:
		for address in changed: _fill_inside(address)
	_raise_all()
	return true


func create(random_seed: int) -> bool:
	data = {"Seed": random_seed, "Radius": NEW_RADIUS, "Levels": 4, "Edits": {}}
	return save() and reload()


func save() -> bool:
	# Write then swap, so an interrupted save can't leave a half-written world.
	var temporary := path + ".tmp"
	var file := FileAccess.open(temporary, FileAccess.WRITE)
	if file == null: return false
	file.store_string(JSON.stringify(data, "  ", false))
	file.close()
	if DirAccess.rename_absolute(temporary, path) != OK: return false
	_digest = FileAccess.get_md5(path)
	return true


func edit_at(address: String) -> Dictionary:
	return data["Edits"].get(address, {})


## Replaces a hex's edit and saves. An empty edit removes it.
func set_edit(address: String, edit: Dictionary) -> bool:
	reload() # pick up anything hexzoom changed, so saving doesn't undo it
	if edit.is_empty(): data["Edits"].erase(address)
	else: data["Edits"][address] = edit
	_index_edits()
	_fill_inside(address)
	_raise_all()
	return save()


func _index_edits() -> void:
	_edits.clear()
	for level in planet.levels: _edits.append({})
	for address: String in data["Edits"]:
		var hex := planet.find(address)
		if hex.y > 0: _edits[hex.y - 1][hex.x] = data["Edits"][address]


# ---- Terrain ----

## [random, biome, altitude, high/low, rolled land, painted land, land] for a hex, with -1 for "not decided".
## Outside biome, altitude and high/low edits, the biome and altitude come from the generated land and there's no high/low.
func terrain(address: String) -> Array:
	var hex := planet.find(address)
	var i := hex.y - 1
	var n := hex.x
	var none := func(value: int) -> int: return -1 if value == 255 else value
	if not _flags[i][n] & EDITED:
		var made: int = map.lands[hex.y][n]
		return [_random[i][n], BIOME_OF[made], altitude_of(made, map.heights[hex.y][n]), -1, -1, none.call(_painted[i][n]),
			lands[i][n]]
	return [_random[i][n], _biome[i][n], _altitude[i][n], none.call(_high_low[i][n]), none.call(_rolled[i][n]),
		none.call(_painted[i][n]), lands[i][n]]


## What the generator worked out for a hex: {"height", "surface", "water", "temperature", "rain", "sides", "size",
## "resource", "shore"}. See the Ground struct in the .NET version. Edits only change the height and water, where they show another land.
func ground(hex: Vector2i) -> Dictionary:
	var l := hex.y
	var n := hex.x
	var river: int = map.rivers[l][n]
	var height: int = map.heights[l][n]
	var water: int = map.waters[l][n]
	var shown: int = lands[l - 1][n]
	if shown != map.lands[l][n] and (shown > 2 or map.lands[l][n] > 2):
		height = tops[l - 1][n] - (0 if shown > 2 else STANDS[shown][0])
		water = 0 if shown > 2 else WorldMap.LAKE
	return {"height": height, "surface": tops[l - 1][n], "water": water,
		"temperature": map.temperatures[l][n], "rain": map.rains[l][n], "sides": river & 63, "size": river >> 6,
		"resource": map.resources[l][n], "shore": map.shores[l][n]}


## A generated land's altitude: for water how deep, for land how high. The same as TerrainRules.AltitudeOf.
static func altitude_of(land: int, height: int) -> int:
	if land == 0: return 0
	if land == 1: return 1
	if land == 2: return 2
	return 0 if height < 300 else 1 if height < 1500 else 2


## Works out how high every hex stands: where the generator put it, or wherever suits the land an edit shows instead.
## Most of the world is the generator's, so it's copied whole and only the stretches with other land are gone through.
@warning_ignore("integer_division")
func _raise_all() -> void:
	tops.clear()
	tallest.clear()
	for i in planet.levels:
		var top: PackedInt32Array = map.surfaces[i + 1].duplicate()
		var most: int = _peaks[i]
		var made := map.lands[i + 1]
		var shown := lands[i]
		for start in range(0, top.size(), CHUNK):
			var end := mini(start + CHUNK, top.size())
			if made.slice(start, end) == shown.slice(start, end): continue
			for n in range(start, end):
				if made[n] == shown[n] or shown[n] <= 2: continue
				top[n] = clampi(top[n], STANDS[shown[n]][0], STANDS[shown[n]][1])
				most = maxi(most, top[n])
				if i >= 2: _lift_roof(n / (7 if i == 2 else 49), top[n])
		tops.append(top)
		tallest.append(most)


func _find_roofs() -> void:
	roofs.clear()
	if planet.levels < 3: return
	var highest := PackedInt32Array()
	highest.resize(planet.count(2))
	highest.fill(-32768)
	for level in range(3, planet.levels + 1):
		var top := map.surfaces[level]
		var span := 7 if level == 3 else 49
		for x in highest.size():
			var inside := top.slice(x * span, (x + 1) * span)
			inside.sort()
			highest[x] = maxi(highest[x], inside[-1])
	roofs = highest.duplicate()
	var around := map.neighbours[2]
	for x in roofs.size():
		for d in 6: roofs[x] = maxi(roofs[x], highest[around[x * 6 + d]])


## Makes room for a painted hex. It isn't lowered again when the paint goes: too high is only a little slower.
func _lift_roof(x: int, top: int) -> void:
	if top <= roofs[x]: return
	roofs[x] = top
	for d in 6: roofs[map.neighbours[2][x * 6 + d]] = maxi(roofs[map.neighbours[2][x * 6 + d]], top)


func _fill_all() -> void:
	for list: Array in [lands, _random, _biome, _altitude, _high_low, _rolled, _painted, _flags]: list.clear()
	for level in range(1, planet.levels + 1):
		var size := planet.count(level)
		var bytes := PackedByteArray()
		bytes.resize(size)
		for list: Array in [lands, _biome, _altitude, _high_low, _rolled, _painted, _flags]: list.append(bytes.duplicate())
		var randoms := PackedInt64Array()
		randoms.resize(size)
		_random.append(randoms)
		if level == SMOOTH_LEVEL:
			_unsmoothed = bytes.duplicate()
			_first = bytes.duplicate()
		_work_out(level, 0, size)
	if planet.levels >= SMOOTH_LEVEL:
		_around = map.neighbours[SMOOTH_LEVEL]
		var everything := PackedInt32Array(range(planet.count(SMOOTH_LEVEL)))
		_smooth(everything, everything)


func _fill_inside(address: String) -> void:
	var hex := planet.find(address)
	if hex.y == 0: return
	var span := 1
	for level in range(hex.y, planet.levels + 1):
		_work_out(level, hex.x * span, (hex.x + 1) * span)
		if level == SMOOTH_LEVEL:
			# The first pass can change one hex further out than what was worked out, and the second pass two.
			var one := _spread(PackedInt32Array(range(hex.x * span, (hex.x + 1) * span)))
			_smooth(one, _spread(one))
		span *= 7


## Works out hexes from to to - 1 on a level. Their parents must be worked out already.
## The same steps as HexWorld.RawTerrainAt in the .NET version.
@warning_ignore("integer_division")
func _work_out(level: int, from: int, to: int) -> void:
	var i := level - 1
	var seed_mix := _mix(data["Seed"])
	var edits := _edits[i]
	# Local copies are quicker to read. Packed arrays are shared, so writing to them writes to the originals.
	var randoms := _random[i]
	var biomes := _biome[i]
	var altitudes := _altitude[i]
	var high_lows := _high_low[i]
	var rolleds := _rolled[i]
	var painteds := _painted[i]
	var flagss := _flags[i]
	var out := _unsmoothed if level == SMOOTH_LEVEL else lands[i]
	var up_random := _random[i - 1] if level > 1 else PackedInt64Array()
	var up_biome := _biome[i - 1] if level > 1 else PackedByteArray()
	var up_altitude := _altitude[i - 1] if level > 1 else PackedByteArray()
	var up_high_low := _high_low[i - 1] if level > 1 else PackedByteArray()
	var up_painted := _painted[i - 1] if level > 1 else PackedByteArray()
	var up_flags := _flags[i - 1] if level > 1 else PackedByteArray()
	var made := map.lands[level]
	var made_height := map.heights[level]

	for n in range(from, to):
		var random: int
		var biome := 0
		var altitude := 0
		var high_low := 255
		var rolled := 255
		var painted := 255
		var flags := 0
		if level == 1:
			random = _mix(seed_mix ^ n)
		else:
			var up := n / 7
			random = _mix(up_random[up] ^ (48 + n % 7)) # 48 is "0": the .NET version mixes in the petal's character
			biome = up_biome[up]
			altitude = up_altitude[up]
			high_low = up_high_low[up]
			painted = up_painted[up]
			flags = up_flags[up]
		if level == 3 and high_low == 255: high_low = _shift(random, 20) % 2

		if edits.has(n):
			var edit: Dictionary = edits[n]
			if edit.has("Biome") or edit.has("Altitude") or edit.has("HighLow"):
				if not flags & EDITED:
					biome = BIOME_OF[made[n]]
					altitude = altitude_of(made[n], made_height[n])
				if edit.has("Biome"): biome = maxi(0, BIOMES.find(edit["Biome"]))
				if edit.has("Altitude"): altitude = maxi(0, ALTITUDES.find(edit["Altitude"]))
				if edit.has("HighLow"): high_low = maxi(0, HIGH_LOW.find(edit["HighLow"]))
				painted = 255
				flags |= EDITED
			if edit.has("Land") and LANDS.has(edit["Land"]): painted = LANDS.find(edit["Land"])
		if flags & EDITED and level == SMOOTH_LEVEL:
			rolled = _roll(biome, altitude, high_low if high_low != 255 else 0, random)

		randoms[n] = random
		biomes[n] = biome
		altitudes[n] = altitude
		high_lows[n] = high_low
		rolleds[n] = rolled
		painteds[n] = painted
		flagss[n] = flags
		if painted != 255: out[n] = painted
		elif not flags & EDITED: out[n] = made[n]
		else: out[n] = rolled if rolled != 255 else OVERVIEW[biome][altitude + 1]


## Smooths level 4 twice over: the first pass for the hexes in first, then the second for those in second.
## The same as HexWorld.LandsOn in the .NET version.
func _smooth(first: PackedInt32Array, second: PackedInt32Array) -> void:
	var i := SMOOTH_LEVEL - 1
	var painteds := _painted[i]
	var flagss := _flags[i]
	var once := _first
	for n in first: once[n] = _vote(n, _unsmoothed, painteds, flagss)
	_first = once
	var out := lands[i]
	for n in second: out[n] = _vote(n, _first, painteds, flagss)
	lands[i] = out


## One smoothing step for a level 4 hex. If at most one of its 6 neighbours has the same land, and at least 3 of them
## share another, it takes that one: the commonest, or the earlier land on a tie. Otherwise it keeps its own.
## Only land rolled inside a biome, altitude or high/low edit is smoothed: generated and painted land is left alone.
func _vote(n: int, from: PackedByteArray, painteds: PackedByteArray, flagss: PackedByteArray) -> int:
	var own := from[n]
	if painteds[n] != 255 or not flagss[n] & EDITED: return own
	var at := n * 6
	var same := 0
	for d in 6:
		if from[_around[at + d]] == own: same += 1
	if same > 1: return own
	var best := 255
	var most := 0
	for d in 6:
		var land := from[_around[at + d]]
		var times := 0
		for e in 6:
			if from[_around[at + e]] == land: times += 1
		if times > most or (times == most and land < best):
			best = land
			most = times
	return best if most >= 3 else own


## The hexes given and all their neighbours on level 4.
func _spread(hexes: PackedInt32Array) -> PackedInt32Array:
	var seen := {}
	for n in hexes:
		seen[n] = true
		for d in 6: seen[_around[n * 6 + d]] = true
	return PackedInt32Array(seen.keys())


func _roll(biome: int, altitude: int, high_low: int, random: int) -> int:
	var options: Array = ROLLS[biome * 6 + altitude * 2 + high_low]
	var total := 0
	for option in options: total += option[1]
	var roll := _remainder(random, total)
	for option in options:
		roll -= option[1]
		if roll < 0: return option[0]
	return options[0][0]


# ---- SplitMix64. GDScript has no unsigned numbers, so shifts and remainders need help with negatives. ----

static func _mix(x: int) -> int:
	# >> keeps the sign, so each shift is masked to the bits an unsigned shift would keep. Written out, not with _shift,
	# because this runs for every hex and calls are slow.
	x += -7046029254386353131
	x = (x ^ ((x >> 30) & 0x3FFFFFFFF)) * -4658895280553007687
	x = (x ^ ((x >> 27) & 0x1FFFFFFFFF)) * -7723592293110705685
	return x ^ ((x >> 31) & 0x1FFFFFFFF)


## x >> n as if x were unsigned.
static func _shift(x: int, n: int) -> int:
	return (x >> n) & ((1 << (64 - n)) - 1)


static func _remainder(x: int, m: int) -> int:
	return x % m if x >= 0 else ((_shift(x, 1) % m) * 2 + (x & 1)) % m
