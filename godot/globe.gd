class_name Globe
## The hex grid wrapped round a sphere. Mirrors dotnet/HexZoom.Core/Globe.cs, where the reasoning is explained.
## Hexes are numbered from 0 on each level. Vector2i(number, level) means one hex, and level 0 means none.

const FACES: Array = [
	[0, 1, 2], [0, 2, 3], [0, 3, 4], [0, 4, 5], [0, 5, 1],
	[1, 6, 2], [2, 7, 3], [3, 8, 4], [4, 9, 5], [5, 10, 1],
	[6, 7, 2], [7, 8, 3], [8, 9, 4], [9, 10, 5], [10, 6, 1],
	[11, 7, 6], [11, 8, 7], [11, 9, 8], [11, 10, 9], [11, 6, 10]]
const MARGIN := 3 # how many hexes past a face's edge its part of the texture goes

var size: int
var levels: int
var corners := PackedVector3Array()
var middles := PackedVector3Array() # which way each face points
var edges: Array[Vector2i] = [] # how far each level's grid runs along a face's edge

# One entry per level, then one per hex.
var addresses: Array[PackedStringArray] = []
var positions: Array[PackedVector3Array] = []
var parents: Array[PackedInt32Array] = []
var children: Array = []

# How each level's hexes are laid out in a texture: the 20 faces one above another.
var slots: Array[PackedInt32Array] = [] # the hex number at each texel, or -1
var origins: Array[Vector2i] = []
var widths: Array[int] = []

var _keys: Array = []
var _numbers: Array[Dictionary] = []
var _across: Array = []
var _by_address := {}


static func count_at(of_size: int, level: int) -> int:
	return 10 * of_size * of_size * int(pow(7, level - 1)) + 2


## Angles in radians. North and east are positive. Y is up, longitude 0 faces +Z.
static func direction(latitude: float, longitude: float) -> Vector3:
	return Vector3(cos(latitude) * sin(longitude), sin(latitude), cos(latitude) * cos(longitude))


func _init(of_size: int, of_levels: int) -> void:
	size = of_size
	levels = of_levels
	for i in 12:
		if i == 0 or i == 11: corners.append(Vector3.UP if i == 0 else Vector3.DOWN)
		elif i <= 5: corners.append(direction(atan(0.5), deg_to_rad((i - 1) * 72)))
		else: corners.append(direction(-atan(0.5), deg_to_rad((i - 6) * 72 + 36)))
	for face: Array in FACES:
		middles.append((corners[face[0]] + corners[face[1]] + corners[face[2]]).normalized())
		_across.append(range(3).map(func(k: int) -> int: return _face_with([face[(k + 1) % 3], face[(k + 2) % 3]], face)))

	_start_level(Vector2i(size, 0))
	for face in 20:
		for r in size + 1:
			for q in size - r + 1:
				var key := _key(1, face, Vector2i(q, r))
				if not _numbers[0].has(key): _add(1, key, str(_numbers[0].size()), -1)
	for level in range(1, levels):
		_start_level(Hex.child(edges[-1], 0))
		for number in addresses[level - 1].size():
			var at: int = _keys[level - 1][number]
			var base := addresses[level - 1][number] + ("-" if level == 1 else "")
			for petal in 7:
				var key := _key(level + 1, _face(at), Hex.child(_hex(at), petal))
				if not _numbers[level].has(key): _add(level + 1, key, base + str(petal), number)
	for level in levels: _lay_out(level)


func _start_level(edge: Vector2i) -> void:
	edges.append(edge)
	addresses.append(PackedStringArray())
	positions.append(PackedVector3Array())
	parents.append(PackedInt32Array())
	children.append([])
	_keys.append([])
	_numbers.append({})


func _add(level: int, key: int, address: String, parent: int) -> void:
	var i := level - 1
	var number := addresses[i].size()
	_numbers[i][key] = number
	_keys[i].append(key)
	_by_address[address] = Vector2i(number, level)
	addresses[i].append(address)
	parents[i].append(parent)
	children[i].append(PackedInt32Array())
	if parent >= 0: children[i - 1][parent].append(number)
	var w := _weights(level, _hex(key))
	var face: Array = FACES[_face(key)]
	positions[i].append((corners[face[0]] * w[0] + corners[face[1]] * w[1] + corners[face[2]] * w[2]).normalized())


func _lay_out(i: int) -> void:
	var edge := edges[i]
	var other := Vector2i(-edge.y, edge.x + edge.y)
	var low := Vector2i(mini(0, mini(edge.x, other.x)), mini(0, mini(edge.y, other.y))) - Vector2i.ONE * MARGIN
	var high := Vector2i(maxi(0, maxi(edge.x, other.x)), maxi(0, maxi(edge.y, other.y))) + Vector2i.ONE * MARGIN
	var width := maxi(high.x - low.x, high.y - low.y) + 1
	var outside := -int((MARGIN + 0.5) * Hex.position(edge).length())
	var level_slots := PackedInt32Array()
	level_slots.resize(width * width * 20)
	level_slots.fill(-1)
	for r in width:
		for q in width:
			var h := low + Vector2i(q, r)
			var w := _weights(i + 1, h)
			if mini(w[0], mini(w[1], w[2])) < outside: continue
			for face in 20: level_slots[(face * width + r) * width + q] = _numbers[i][_key(i + 1, face, h)]
	slots.append(level_slots)
	origins.append(low)
	widths.append(width)


# ---- Looking things up ----

func find(address: String) -> Vector2i:
	return _by_address.get(address, Vector2i.ZERO)


func address_of(hex: Vector2i) -> String:
	return addresses[hex.y - 1][hex.x]


func position_of(hex: Vector2i) -> Vector3:
	return positions[hex.y - 1][hex.x]


func parent_of(hex: Vector2i) -> Vector2i:
	return Vector2i(parents[hex.y - 1][hex.x], hex.y - 1) if hex.y > 1 else Vector2i.ZERO


## The hex in a direction from the middle of the sphere.
func at(level: int, towards: Vector3) -> Vector2i:
	var face := 0
	for f in 20:
		if towards.dot(middles[f]) > towards.dot(middles[face]): face = f
	var a := corners[FACES[face][0]]
	var b := corners[FACES[face][1]]
	var c := corners[FACES[face][2]]
	var wa := towards.dot(b.cross(c))
	var wb := towards.dot(c.cross(a))
	var wc := towards.dot(a.cross(b))
	var p := Vector2(wb + wc * 0.5, wc * Hex.ROW) / (wa + wb + wc)
	var edge := Hex.position(edges[level - 1])
	var h := Hex.at(Vector2(p.x * edge.x - p.y * edge.y, p.x * edge.y + p.y * edge.x))
	return Vector2i(_numbers[level - 1][_key(level, face, h)], level)


# ---- The joins between faces ----

static func _face(key: int) -> int: return key >> 40
static func _hex(key: int) -> Vector2i: return Vector2i(((key >> 20) & 0xFFFFF) - 0x80000, (key & 0xFFFFF) - 0x80000)


static func _face_with(wanted: Array, except: Array) -> int:
	for f in 20:
		if FACES[f] != except and wanted.all(func(c: int) -> bool: return c in FACES[f]): return f
	return -1


## How strongly a hex is pulled to each of its face's corners, in exact whole numbers. Negative means outside.
func _weights(level: int, h: Vector2i) -> Array[int]:
	var edge := edges[level - 1]
	var q := edge.x + edge.y
	var r := -edge.y
	var s := h.x * q - h.y * r
	var t := h.x * r + h.y * q + h.y * r
	return [edge.x * edge.x + edge.x * edge.y + edge.y * edge.y - s - t, s, t]


## A number for the one true cell, even for a hex that's off the edge of the face.
@warning_ignore("integer_division")
func _key(level: int, face: int, h: Vector2i) -> int:
	var w := _weights(level, h)
	var start := face
	while true:
		var k := (0 if w[0] < w[2] else 2) if w[0] < w[1] else (1 if w[1] < w[2] else 2)
		if w[k] >= 0: break
		var outside := w[k]
		var next: int = _across[face][k]
		var folded: Array[int] = []
		for corner: int in FACES[next]:
			var i: int = FACES[face].find(corner)
			folded.append(w[i] + outside if i >= 0 else -outside)
		w = folded
		face = next
	if w[0] == 0 or w[1] == 0 or w[2] == 0:
		var touching: Array = range(3).filter(func(i: int) -> bool: return w[i] > 0).map(func(i: int) -> int: return FACES[face][i])
		var lowest := _face_with(touching, [])
		var moved: Array[int] = []
		for corner: int in FACES[lowest]:
			var i: int = FACES[face].find(corner)
			moved.append(w[i] if i >= 0 else 0)
		w = moved
		face = lowest
	if face != start or w[0] == 0 or w[1] == 0 or w[2] == 0:
		var edge := edges[level - 1]
		var total := edge.x * edge.x + edge.x * edge.y + edge.y * edge.y
		h = Vector2i((w[1] * edge.x - w[2] * edge.y) / total, (w[1] * edge.y + w[2] * edge.x + w[2] * edge.y) / total)
	return (face << 40) | ((h.x + 0x80000) << 20) | (h.y + 0x80000)
