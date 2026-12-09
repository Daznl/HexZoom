class_name WorldMap
## Continents, seas, islands, lakes and mountain ranges on the level 2 hexes.
## A line-for-line copy of dotnet/HexZoom.Core/WorldMap.cs, where the steps are explained. It must roll the dice in
## exactly the same order, so change both together and run tests/parity.py.

const SEA := -1
const LAND_KIND := 0
const SEA_KIND := 1
const LAKE_KIND := 2
# Biome numbers, as in HexWorld.BIOMES
const MOUNTAIN := 0
const PLAINS := 1
const DESERT := 2
const WATER := 3
const FOREST := 4
const SWAMP := 5
const LOW := 0
const MIDDLE := 1
const HIGH := 2

## Which side of its level 2 hex a level 3 hex is nearest, by petal, or -1 for the middle.
const FACING_AT_3: Array[int] = [-1, 0, 1, 2, 3, 4, 5]
## The same for a level 4 hex, by 7 * level 3 petal + level 4 petal, but -1 unless it's near the edge.
const FACING_AT_4: Array[int] = [
	-1, -1, -1, -1, -1, -1, -1, -1, 0, 0, -1, -1, -1, 5, -1, 0, 1, 1, -1, -1, -1, -1, -1, 1, 2, 2, -1,
	-1, -1, -1, -1, 2, 3, 3, -1, -1, -1, -1, -1, 3, 4, 4, -1, 5, -1, -1, -1, 4, 5]

var seed: int
var radius: int
var count: int
var neighbours := PackedInt32Array() # neighbour d of hex n is at 6n + d
var owner := PackedInt32Array()
var biomes := PackedByteArray()
var altitudes := PackedByteArray()
var lakes := PackedByteArray()
var summary_biomes := PackedByteArray() # for each level 1 hex
var summary_altitudes := PackedByteArray()
## One per territory: {"id", "biome", "island", "size", "peaks"}
var territories: Array[Dictionary] = []

var _kind := PackedByteArray()
var _fertile := PackedInt32Array()
var _state := 0
var _queue := PackedInt32Array() # for growing territories


func _init(world_seed: int, planet: Planet) -> void:
	seed = world_seed
	radius = planet.radius
	count = planet.count(2)
	neighbours.resize(count * 6)
	for n in count:
		var hex := Hex.child(Hex.from_spiral_index(n / 7), n % 7)
		for d in 6: neighbours[n * 6 + d] = planet.number_of(2, hex + Hex.PETALS[d + 1])
	owner.resize(count)
	biomes.resize(count)
	altitudes.resize(count)
	lakes.resize(count)
	_kind.resize(count)
	_fertile.resize(count)
	_state = HexWorld._mix(HexWorld._mix(world_seed) ^ 0xC0FFEE)

	_grow_continents()
	_grow_islands()
	for i in 2: _smooth()
	_find_seas_and_lakes()
	_add_inland_lakes()
	_choose_biomes()
	_paint(_raise_mountains())
	_summarise()


# ---- Land ----

func _make_fertility() -> void:
	for c in count: _fertile[c] = _below(100)
	for i in 3:
		var before := _fertile.duplicate()
		for c in count:
			var total := before[c] * 2
			for d in 6: total += before[neighbours[c * 6 + d]]
			_fertile[c] = total / 8
	for c in count: _fertile[c] = clampi(5 + (_fertile[c] - 38) * 4, 3, 95)


func _grow_continents() -> void:
	_make_fertility()
	owner.fill(SEA)
	var how_many := clampi((count + 400) / 800, 3, 40)
	var continents := maxi(2, (how_many + 2) / 4)
	var land_target := count * 38 / 100

	var middles: Array[int] = [_below(count)]
	var continent_weights: Array[int] = [1 + _below(4)]
	while middles.size() < continents:
		var apart := _distances(_mask_of(middles), PackedByteArray())
		var furthest := _max(apart)
		var candidates := PackedInt32Array()
		for c in count:
			if apart[c] * 4 >= furthest * 3: candidates.append(c)
		middles.append(_pick(candidates))
		continent_weights.append(1 + _below(4))

	var weights := PackedInt32Array()
	weights.resize(how_many)
	var total := 0
	for t in how_many:
		weights[t] = continent_weights[t % continents] * (2 + _below(4))
		total += weights[t]

	var continent_total := 0
	for w in continent_weights: continent_total += w
	_queue = PackedInt32Array()
	var budgets: Array[int] = []
	for t in how_many:
		var continent := t % continents
		var from_middle := _distances(_mask_of([middles[continent]]), PackedByteArray())
		var share := land_target * continent_weights[continent] / continent_total
		var spread := maxi(1, _isqrt(share) / 3)
		var candidates := PackedInt32Array()
		for c in count:
			if owner[c] == SEA and from_middle[c] <= spread: candidates.append(c)
		var start := _pick(candidates)
		if start < 0: start = _pick(_cells_where_owner(SEA))
		budgets.append(maxi(1, land_target * weights[t] / total))
		_claim(start, false)
	_grow(budgets, PackedInt32Array())


func _grow_islands() -> void:
	var islands := maxi(1, territories.size() / 3)
	var from_mainland := _distances(_land_mask(), PackedByteArray())
	_queue = PackedInt32Array()
	var budgets: Array[int] = []
	for territory in territories: budgets.append(0x7FFFFFFF) # already grown
	for i in islands:
		var from_land := _distances(_land_mask(), PackedByteArray())
		var far := _max(from_land)
		if far < 4: break
		var candidates := PackedInt32Array()
		for c in count:
			if from_land[c] * 3 >= far * 2 and from_mainland[c] >= 4: candidates.append(c)
		var start := _pick(candidates)
		if start < 0: break
		budgets.append(maxi(3, count * (3 + _below(6)) / 1000))
		_claim(start, true)
	_grow(budgets, from_mainland)


func _claim(cell: int, island: bool) -> void:
	var id := territories.size()
	territories.append({"id": id, "biome": PLAINS, "island": island, "size": 1, "peaks": 0})
	owner[cell] = id
	_queue.append(cell)


## Breadth first through one queue, so no territory gets ahead of the others.
## With from_mainland given, only hexes at least 3 from the mainland can be taken.
func _grow(budgets: Array[int], from_mainland: PackedInt32Array) -> void:
	var limited := not from_mainland.is_empty()
	var head := 0
	while head < _queue.size():
		var cell := _queue[head]
		head += 1
		var territory: Dictionary = territories[owner[cell]]
		var budget: int = budgets[territory["id"]]
		if territory["size"] >= budget: continue
		var open := false
		for d in 6:
			var next := neighbours[cell * 6 + d]
			if owner[next] != SEA or (limited and from_mainland[next] < 3): continue
			if territory["size"] < budget and _below(100) < _fertile[next]:
				owner[next] = territory["id"]
				territory["size"] += 1
				_queue.append(next)
			else: open = true
		if open and territory["size"] < budget: _queue.append(cell)


func _smooth() -> void:
	var before := owner.duplicate()
	for c in count:
		var land := 0
		var first := SEA
		for d in 6:
			var other := before[neighbours[c * 6 + d]]
			if other == SEA: continue
			land += 1
			if first == SEA: first = other
		if before[c] == SEA and land >= 4: owner[c] = first
		elif before[c] != SEA and land <= 1: owner[c] = SEA
	for territory in territories: territory["size"] = 0
	for c in count:
		if owner[c] != SEA: territories[owner[c]]["size"] += 1


# ---- Water ----

func _find_seas_and_lakes() -> void:
	for c in count: _kind[c] = SEA_KIND if owner[c] == SEA else LAND_KIND
	var group := PackedInt32Array()
	group.resize(count)
	group.fill(-1)
	var sizes := PackedInt32Array()
	for start in count:
		if _kind[start] != SEA_KIND or group[start] >= 0: continue
		var id := sizes.size()
		var queue := PackedInt32Array([start])
		group[start] = id
		var head := 0
		while head < queue.size():
			var cell := queue[head]
			head += 1
			for d in 6:
				var next := neighbours[cell * 6 + d]
				if _kind[next] == SEA_KIND and group[next] < 0:
					group[next] = id
					queue.append(next)
		sizes.append(queue.size())
	for c in count:
		if group[c] >= 0 and sizes[group[c]] * 50 <= count:
			_kind[c] = LAKE_KIND
			lakes[c] = 1
	for c in count:
		if _kind[c] != LAKE_KIND: continue
		for d in 6:
			var next := neighbours[c * 6 + d]
			if _kind[next] != LAND_KIND: continue
			owner[c] = owner[next]
			break


func _add_inland_lakes() -> void:
	var inland := _distances(_not_land_mask(), PackedByteArray())
	for territory in territories:
		if territory["island"] or territory["size"] < 40: continue
		var how_many := _below(3)
		for i in how_many:
			var candidates := PackedInt32Array()
			for c in count:
				if _kind[c] == LAND_KIND and owner[c] == territory["id"] and inland[c] >= 3: candidates.append(c)
			var start := _pick(candidates)
			if start < 0: break
			var size := 2 + _below(5)
			var queue := PackedInt32Array([start])
			var head := 0
			while head < queue.size() and size > 0:
				var cell := queue[head]
				head += 1
				if _kind[cell] != LAND_KIND: continue
				_kind[cell] = LAKE_KIND
				lakes[cell] = 1
				size -= 1
				for d in 6:
					var next := neighbours[cell * 6 + d]
					if _kind[next] == LAND_KIND and owner[next] == territory["id"] and inland[next] >= 2 and _below(100) < 60:
						queue.append(next)


# ---- Biomes and mountains ----

func _choose_biomes() -> void:
	var mountains := 0
	var continental := 0
	for territory in territories:
		if territory["island"]: territory["biome"] = _weighted([PLAINS, FOREST, DESERT], [40, 40, 20])
		else: territory["biome"] = _weighted([PLAINS, FOREST, DESERT, MOUNTAIN, SWAMP], [30, 25, 15, 12, 10])
		if not territory["island"]:
			continental += 1
			if territory["biome"] == MOUNTAIN: mountains += 1
	if mountains == 0 and continental >= 3: territories[_below(continental)]["biome"] = MOUNTAIN


func _raise_mountains() -> PackedInt32Array:
	var inland := _distances(_not_land_mask(), PackedByteArray())
	var height := PackedInt32Array()
	height.resize(count)
	for territory in territories:
		var peaks := 0
		match territory["biome"]:
			MOUNTAIN: peaks = 3 + _below(3)
			SWAMP: peaks = 0
			_:
				if territory["island"]: peaks = 1 if _below(3) == 0 else 0
				elif territory["biome"] == DESERT: peaks = _below(2)
				else: peaks = 1 if _below(3) == 0 else 0
		for i in peaks:
			var peak := _pick(_inland_cells(territory["id"], inland, 3))
			if peak < 0: peak = _pick(_inland_cells(territory["id"], inland, 2))
			if peak < 0: break
			territory["peaks"] += 1
			height[peak] = 4
			var direction := _below(6)
			var length := 3 + _below(6)
			var at := peak
			for step in length:
				var turn := _below(10)
				if turn < 2: direction = (direction + 5) % 6
				elif turn < 4: direction = (direction + 1) % 6
				var next := neighbours[at * 6 + direction]
				if _kind[next] != LAND_KIND or inland[next] < 2: break
				if height[next] < 3: height[next] = 3
				at = next
	var ridges := PackedByteArray()
	ridges.resize(count)
	var dry := PackedByteArray()
	dry.resize(count)
	for c in count:
		ridges[c] = 1 if height[c] >= 3 else 0
		dry[c] = 1 if _kind[c] == LAND_KIND else 0
	var from_ridge := _distances(ridges, dry)
	for c in count:
		if from_ridge[c] == 1: height[c] = 2 if _below(100) < 75 else 1
		elif from_ridge[c] == 2: height[c] = 1 if _below(100) < 60 else 0
	return height


func _paint(height: PackedInt32Array) -> void:
	var inland := _distances(_not_land_mask(), PackedByteArray())
	var offshore := _distances(_kind_mask(LAND_KIND), PackedByteArray())
	for c in count:
		if _kind[c] == LAKE_KIND:
			biomes[c] = WATER
			altitudes[c] = HIGH
		elif _kind[c] == SEA_KIND:
			biomes[c] = WATER
			if offshore[c] == 1: altitudes[c] = HIGH
			elif offshore[c] == 2: altitudes[c] = MIDDLE
			elif offshore[c] == 3: altitudes[c] = LOW if _below(100) < 40 else MIDDLE
			else: altitudes[c] = LOW
		else:
			var biome: int = territories[owner[c]]["biome"]
			if height[c] == 4:
				biomes[c] = MOUNTAIN
				altitudes[c] = HIGH
			elif height[c] == 3:
				biomes[c] = MOUNTAIN
				altitudes[c] = MIDDLE
			elif height[c] == 2 or biome == MOUNTAIN:
				biomes[c] = MOUNTAIN
				altitudes[c] = LOW
			elif height[c] == 1:
				biomes[c] = biome
				altitudes[c] = HIGH
			else:
				biomes[c] = biome
				var altitude := LOW if inland[c] == 1 else MIDDLE
				if _below(100) < 15:
					if altitude == LOW: altitude = MIDDLE
					else: altitude = LOW if _below(2) == 0 else HIGH
				altitudes[c] = altitude


func _summarise() -> void:
	var roots := count / 7
	summary_biomes.resize(roots)
	summary_altitudes.resize(roots)
	for root in roots:
		var counts := PackedInt32Array()
		counts.resize(18)
		var best := -1
		var best_count := 0
		for petal in 7:
			var c := root * 7 + petal
			var key := biomes[c] * 3 + altitudes[c]
			counts[key] += 1
			if counts[key] > best_count:
				best = key
				best_count = counts[key]
		summary_biomes[root] = best / 3
		summary_altitudes[root] = best % 3


# ---- Helpers ----

## Steps from the nearest source (where sources is 1), only through hexes where enter is 1 (or anywhere, if it's
## empty). -1 if out of reach.
func _distances(sources: PackedByteArray, enter: PackedByteArray) -> PackedInt32Array:
	var anywhere := enter.is_empty()
	var distance := PackedInt32Array()
	distance.resize(count)
	distance.fill(-1)
	var queue := PackedInt32Array()
	for c in count:
		if sources[c]:
			distance[c] = 0
			queue.append(c)
	var head := 0
	while head < queue.size():
		var cell := queue[head]
		head += 1
		for d in 6:
			var next := neighbours[cell * 6 + d]
			if distance[next] >= 0 or not (anywhere or enter[next]): continue
			distance[next] = distance[cell] + 1
			queue.append(next)
	return distance


func _mask_of(cells: Array[int]) -> PackedByteArray:
	var mask := PackedByteArray()
	mask.resize(count)
	for c in cells: mask[c] = 1
	return mask


func _land_mask() -> PackedByteArray: # land before seas and lakes are told apart
	var mask := PackedByteArray()
	mask.resize(count)
	for c in count: mask[c] = 1 if owner[c] != SEA else 0
	return mask


func _kind_mask(kind: int) -> PackedByteArray:
	var mask := PackedByteArray()
	mask.resize(count)
	for c in count: mask[c] = 1 if _kind[c] == kind else 0
	return mask


func _not_land_mask() -> PackedByteArray:
	var mask := PackedByteArray()
	mask.resize(count)
	for c in count: mask[c] = 1 if _kind[c] != LAND_KIND else 0
	return mask


func _cells_where_owner(who: int) -> PackedInt32Array:
	var cells := PackedInt32Array()
	for c in count:
		if owner[c] == who: cells.append(c)
	return cells


func _inland_cells(territory: int, inland: PackedInt32Array, at_least: int) -> PackedInt32Array:
	var cells := PackedInt32Array()
	for c in count:
		if _kind[c] == LAND_KIND and owner[c] == territory and inland[c] >= at_least: cells.append(c)
	return cells


func _pick(candidates: PackedInt32Array) -> int:
	return -1 if candidates.is_empty() else candidates[_below(candidates.size())]


func _weighted(options: Array[int], weights: Array[int]) -> int:
	var total := 0
	for w in weights: total += w
	var roll := _below(total)
	for i in options.size():
		roll -= weights[i]
		if roll < 0: return options[i]
	return options[0]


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
	var r := 0
	while (r + 1) * (r + 1) <= x: r += 1
	return r
