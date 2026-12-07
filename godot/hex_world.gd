class_name HexWorld
## A world file shared with the hexzoom command: a seed plus a list of edits.
## Terrain must match dotnet/HexZoom.Core (HexWorld.cs and Terrain.cs) exactly. tests/parity.py checks it.

const BIOMES: Array[String] = ["Mountain", "Plains", "Desert", "Water"]
const ALTITUDES: Array[String] = ["Low", "Middle", "High"]
const HIGH_LOW: Array[String] = ["Low", "High"]
const LANDS: Array[String] = ["DeepWater", "Water", "ShallowWater", "Sand", "Dunes", "LowLand", "Land", "Hill",
	"HighLand", "Mountain", "Peak", "IceCap"]
const NOTHING := 255
const MAX_LEVELS := 4
const MAX_HEXES := 60000

# [land, weight] choices, indexed by biome * 6 + altitude * 2 + high/low.
const ROLLS := [
	[[8, 40]], [[8, 80]], [[9, 5], [8, 95]], [[9, 10], [8, 90]], [[9, 30], [8, 70]], [[10, 10], [9, 30], [8, 60]],
	[[6, 60], [5, 40]], [[6, 80], [5, 20]], [[7, 20], [6, 80]], [[6, 60], [7, 40]], [[7, 60], [6, 40]], [[7, 80], [6, 20]],
	[[3, 90]], [[4, 40], [3, 60]], [[3, 100]], [[3, 80]], [[4, 60], [3, 40]], [[4, 70], [3, 30]],
	[[0, 80], [1, 20]], [[1, 80], [0, 20]], [[2, 20], [1, 80]], [[2, 40], [1, 60]], [[2, 60], [1, 40]], [[2, 80], [1, 20]]]

# How a hex above level 4 looks, by biome, then altitude + 1 (0 means no altitude yet).
const OVERVIEW := [[10, 9, 10, 11], [6, 5, 6, 7], [3, 3, 4, 8], [1, 0, 1, 2]]

var path: String
var data: Dictionary
var radius := 3
var levels := 4
var half: Array[int] = []
var lands: Array[PackedByteArray] = []
var _digest := ""


func count_at(level: int) -> int:
	return (3 * radius * (radius + 1) + 1) * int(pow(7, level - 1))


func contains(h: Vector2i, level: int) -> bool:
	for i in level - 1: h = Hex.parent(h)
	return Hex.length(h) <= radius


# ---- Loading and saving ----

## Reads the file again if it has changed. Returns true if it had.
func reload() -> bool:
	if not FileAccess.file_exists(path): return false
	var digest := FileAccess.get_md5(path)
	if digest == "" or digest == _digest: return false
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	if not parsed is Dictionary: return false
	data = parsed
	for key in ["Seed", "Radius", "Levels"]: data[key] = int(data.get(key, 0)) # JSON numbers arrive as decimals
	if not data.get("Edits") is Dictionary: data["Edits"] = {}
	_digest = digest
	radius = data["Radius"]
	levels = clampi(data["Levels"], 1, MAX_LEVELS)
	while levels > 1 and count_at(levels) > MAX_HEXES: levels -= 1
	_fill_all()
	return true


func create(random_seed: int) -> bool:
	data = {"Seed": random_seed, "Radius": 3, "Levels": 4, "Edits": {}}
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
	_fill_inside(address)
	return save()


# ---- Terrain ----
# A state is [random, biome, altitude, high/low, rolled land, painted land, land], with -1 for "not decided yet".

func terrain(address: String) -> Array:
	var parts := address.split("-")
	var state := _start(int(parts[0]))
	var here := parts[0]
	if parts.size() == 2:
		for i in parts[1].length():
			here += ("-" if i == 0 else "") + parts[1][i]
			state = _step(state, int(parts[1][i]), here, i + 2)
	return state


func _start(root: int) -> Array:
	return _decide([_mix(_mix(data["Seed"]) ^ root), -1, -1, -1, -1, -1, -1], str(root), 1)


func _step(outer: Array, which: int, address: String, level: int) -> Array:
	var state := outer.duplicate()
	state[0] = _mix(outer[0] ^ (48 + which)) # 48 is "0": the .NET version mixes in the petal's character
	return _decide(state, address, level)


func _decide(s: Array, address: String, level: int) -> Array:
	if level == 1: s[1] = _remainder(s[0], 4)
	elif level == 2 and s[2] < 0: s[2] = _remainder(s[0], 3)
	elif level == 3 and s[3] < 0: s[3] = _remainder(s[0], 2)

	var changed := level == 4
	var edit: Dictionary = data["Edits"].get(address, {})
	if not edit.is_empty():
		if edit.has("Biome") or edit.has("Altitude") or edit.has("HighLow"):
			if edit.has("Biome"): s[1] = BIOMES.find(edit["Biome"])
			if edit.has("Altitude"): s[2] = ALTITUDES.find(edit["Altitude"])
			if edit.has("HighLow"): s[3] = HIGH_LOW.find(edit["HighLow"])
			s[5] = -1
			changed = changed or level > 4
		if edit.has("Land"): s[5] = LANDS.find(edit["Land"])
	if changed: s[4] = _roll(s)
	s[6] = s[5] if s[5] >= 0 else s[4] if s[4] >= 0 else OVERVIEW[s[1]][s[2] + 1]
	return s


func _roll(s: Array) -> int:
	var options: Array = ROLLS[s[1] * 6 + s[2] * 2 + s[3]]
	var total := 0
	for option in options: total += option[1]
	var roll := _remainder(s[0], total)
	for option in options:
		roll -= option[1]
		if roll < 0: return option[0]
	return options[0][0]


func _fill_all() -> void:
	half.clear()
	lands.clear()
	var reach := radius
	for level in levels:
		half.append(reach)
		var bytes := PackedByteArray()
		bytes.resize((2 * reach + 1) * (2 * reach + 1))
		bytes.fill(NOTHING)
		lands.append(bytes)
		reach = reach * 3 + 1
	for root in count_at(1):
		_fill(Hex.from_spiral_index(root), str(root), 1, _start(root))


func _fill_inside(address: String) -> void:
	var at := Hex.parse(address)
	if at.z > 0 and at.z <= levels: _fill(Vector2i(at.x, at.y), address, at.z, terrain(address))


func _fill(h: Vector2i, address: String, level: int, state: Array) -> void:
	var reach := half[level - 1]
	lands[level - 1][(h.y + reach) * (2 * reach + 1) + h.x + reach] = state[6]
	if level == levels: return
	for which in 7:
		var inner := address + ("-" if level == 1 else "") + str(which)
		_fill(Hex.child(h, which), inner, level + 1, _step(state, which, inner, level + 1))


# ---- SplitMix64. GDScript has no unsigned numbers, so shifts and remainders need help with negatives. ----

static func _mix(x: int) -> int:
	x += -7046029254386353131
	x = (x ^ _shift(x, 30)) * -4658895280553007687
	x = (x ^ _shift(x, 27)) * -7723592293110705685
	return x ^ _shift(x, 31)


static func _shift(x: int, n: int) -> int:
	return x >> n if x >= 0 else ((x & 0x7FFFFFFFFFFFFFFF) >> n) | (1 << (63 - n))


static func _remainder(x: int, m: int) -> int:
	return x % m if x >= 0 else ((_shift(x, 1) % m) * 2 + (x & 1)) % m
