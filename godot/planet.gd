class_name Planet
## A planet of identical hexagons: a hexagon-shaped map with its opposite edges joined, only ever shown on a ball.
## Mirrors dotnet/HexZoom.Core/Planet.cs, where the reasoning is explained.
## Hexes are numbered from 0 on each level. Vector2i(number, level) means one hex, and level 0 means none.
## Positions are how far east and north of the middle of hex 0 something is, in level 1 hexes.

var radius: int
var levels: int
var period: Vector2 # how far apart copies of the map are
var ball: float # how big a ball to show it on, so that you see half of it at a time

# One entry per level, then one per hex.
var addresses: Array[PackedStringArray] = []
var positions: Array[PackedVector2Array] = []
var parents: Array[PackedInt32Array] = []
var children: Array = []

# The hex number at each texel of a level's texture, or -1. It has the spot (0, 0) in the middle.
var slots: Array[PackedInt32Array] = []
var reach: Array[int] = [] # how far the texture goes from its middle

var _periods: Array[Vector2i] = []
var _hexes: Array = []
var _numbers: Array[Dictionary] = []
var _by_address := {}


static func count_at(of_radius: int, level: int) -> int:
	return (3 * of_radius * (of_radius + 1) + 1) * int(pow(7, level - 1))


func _init(of_radius: int, of_levels: int) -> void:
	radius = of_radius
	levels = of_levels
	for level in range(1, levels + 1):
		_periods.append(Vector2i(radius + 1, radius) if level == 1 else Hex.child(_periods[-1], 0))
		addresses.append(PackedStringArray())
		positions.append(PackedVector2Array())
		parents.append(PackedInt32Array())
		children.append([])
		_hexes.append([])
		_numbers.append({})
	period = Hex.position(_periods[0])
	ball = 0.2364 * period.length()

	for root in count_at(radius, 1): _add(1, Hex.from_spiral_index(root), str(root), -1)
	for i in levels - 1:
		for number in addresses[i].size():
			for petal in 7:
				_add(i + 2, Hex.child(_hexes[i][number], petal), addresses[i][number] + ("-" if i == 0 else "") + str(petal), number)
	for i in levels: _lay_out(i)


func _add(level: int, h: Vector2i, address: String, parent: int) -> void:
	var i := level - 1
	var number := addresses[i].size()
	_numbers[i][h] = number
	_hexes[i].append(h)
	_by_address[address] = Vector2i(number, level)
	addresses[i].append(address)
	positions[i].append(Hex.from_level(Hex.position(h), level))
	parents[i].append(parent)
	children[i].append(PackedInt32Array())
	if parent >= 0: children[i - 1][parent].append(number)


func _lay_out(i: int) -> void:
	# The shader slides everything to the nearest copy of the map, so this only has to go a little past half way to the next.
	var furthest := Hex.position(_periods[i]).length() / sqrt(3.0) + 3.0
	var across := ceili(furthest / Hex.ROW)
	var width := 2 * across + 1
	var level_slots := PackedInt32Array()
	level_slots.resize(width * width)
	level_slots.fill(-1)
	for r in range(-across, across + 1):
		for q in range(-across, across + 1):
			var h := Vector2i(q, r)
			if Hex.position(h).length() <= furthest: level_slots[(r + across) * width + q + across] = _number(i + 1, h)
	slots.append(level_slots)
	reach.append(across)


## The number of a hex, however far off the map it is.
func _number(level: int, h: Vector2i) -> int:
	var known: int = _numbers[level - 1].get(h, -1)
	if known >= 0: return known
	var root := h
	for i in level - 1: root = Hex.parent(root)
	var guess := Hex.at(Hex.divide(Hex.position(root), period))
	for step in Hex.PETALS:
		var copy := guess + step
		if Hex.length(root - Hex.times(copy, _periods[0])) <= radius:
			return _numbers[level - 1][h - Hex.times(copy, _periods[level - 1])]
	return -1


func find(address: String) -> Vector2i:
	return _by_address.get(address, Vector2i.ZERO)


func address_of(hex: Vector2i) -> String:
	return addresses[hex.y - 1][hex.x]


func position_of(hex: Vector2i) -> Vector2:
	return positions[hex.y - 1][hex.x]


func parent_of(hex: Vector2i) -> Vector2i:
	return Vector2i(parents[hex.y - 1][hex.x], hex.y - 1) if hex.y > 1 else Vector2i.ZERO


func at(level: int, spot: Vector2) -> Vector2i:
	return Vector2i(_number(level, Hex.at(Hex.to_level(way(Vector2.ZERO, spot), level))), level)


## The shortest way from one position to another.
func way(from: Vector2, to: Vector2) -> Vector2:
	var apart := to - from
	var copy := Hex.position(Hex.at(Hex.divide(apart, period)))
	return apart - Vector2(copy.x * period.x - copy.y * period.y, copy.x * period.y + copy.y * period.x)
