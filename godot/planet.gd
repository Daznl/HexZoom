class_name Planet
## A planet of identical hexagons: a hexagon-shaped map with its opposite edges joined, only ever shown on a ball.
## Mirrors dotnet/HexZoom.Core/Planet.cs, where the reasoning is explained.
## Hexes are numbered from 0 on each level: a level 1 hex's number is its spiral index, and hex n's children are
## 7n to 7n + 6 in petal order. Vector2i(number, level) means one hex, and level 0 means none.
## Nothing is stored per hex, so a planet of any size costs nothing to make.
## Positions are how far east and north of the middle of hex 0 something is, in level 1 hexes.

var radius: int
var levels: int
var period: Vector2 # how far apart copies of the map are
var ball: float # how big a ball to show it on, so that you see half of it at a time
var periods: Array[Vector2i] = [] # the same, on each level's own grid


static func count_at(of_radius: int, level: int) -> int:
	return (3 * of_radius * (of_radius + 1) + 1) * int(pow(7, level - 1))


func _init(of_radius: int, of_levels: int) -> void:
	radius = of_radius
	levels = of_levels
	for level in range(1, levels + 1):
		periods.append(Vector2i(radius + 1, radius) if level == 1 else Hex.child(periods[-1], 0))
	period = Hex.position(periods[0])
	ball = 0.2364 * period.length()


func count(level: int) -> int:
	return count_at(radius, level)


## A hex's place on its level's own grid.
@warning_ignore("integer_division")
func hex_of(hex: Vector2i) -> Vector2i:
	var petals: Array[int] = []
	var number := hex.x
	for i in hex.y - 1:
		petals.append(number % 7)
		number /= 7
	var h := Hex.from_spiral_index(number)
	for i in range(petals.size() - 1, -1, -1): h = Hex.child(h, petals[i])
	return h


## The number of the hex at a place on a level's grid, however far off the map it is.
func number_of(level: int, h: Vector2i) -> int:
	var digits := 0
	var place := 1
	for i in level - 1:
		digits += Hex.petal(h) * place
		place *= 7
		h = Hex.parent(h)
	if Hex.length(h) > radius:
		# Slide it back from whichever copy of the map it's on. The petals don't change, only the level 1 hex.
		var guess := Hex.at(Hex.divide(Hex.position(h), period))
		for step in Hex.PETALS:
			var moved := h - Hex.times(guess + step, periods[0])
			if Hex.length(moved) <= radius:
				h = moved
				break
	return Hex.spiral_index(h) * place + digits


## The hex next to this one in direction 0 to 5 (anticlockwise from east), as a number.
func neighbour(hex: Vector2i, direction: int) -> int:
	return number_of(hex.y, hex_of(hex) + Hex.PETALS[direction + 1])


## "9-364" -> Vector2i(number, 4), or Vector2i.ZERO if there's no such hex.
func find(address: String) -> Vector2i:
	var parts := address.split("-")
	if parts.size() > 2 or parts[0] == "" or not parts[0].is_valid_int() or parts[0].length() > 6: return Vector2i.ZERO
	var number := int(parts[0])
	if number < 0 or number >= count(1): return Vector2i.ZERO
	var petals := parts[1] if parts.size() == 2 else ""
	if (parts.size() == 2 and petals == "") or petals.length() >= levels: return Vector2i.ZERO
	for digit in petals:
		if digit < "0" or digit > "6": return Vector2i.ZERO
		number = number * 7 + int(digit)
	return Vector2i(number, petals.length() + 1)


@warning_ignore("integer_division")
func address_of(hex: Vector2i) -> String:
	var number := hex.x
	var petals := ""
	for i in hex.y - 1:
		petals = str(number % 7) + petals
		number /= 7
	return str(number) + ("-" + petals if petals != "" else "")


func position_of(hex: Vector2i) -> Vector2:
	return Hex.from_level(Hex.position(hex_of(hex)), hex.y)


@warning_ignore("integer_division")
func parent_of(hex: Vector2i) -> Vector2i:
	return Vector2i(hex.x / 7, hex.y - 1) if hex.y > 1 else Vector2i.ZERO


func at(level: int, spot: Vector2) -> Vector2i:
	return Vector2i(number_of(level, Hex.at(Hex.to_level(way(Vector2.ZERO, spot), level))), level)


## The shortest way from one position to another.
func way(from: Vector2, to: Vector2) -> Vector2:
	var apart := to - from
	var copy := Hex.position(Hex.at(Hex.divide(apart, period)))
	return apart - Vector2(copy.x * period.x - copy.y * period.y, copy.x * period.y + copy.y * period.x)
