class_name Hex
## Hex grid maths. A hex is a Vector2i(q, r): q steps east plus r steps north-east.
## Mirrors dotnet/HexZoom.Core/Hex.cs, where the reasoning is explained.

const ZOOM := Vector2(2.5, 0.86602540378) # as a complex number: sqrt(7) long, turned 19.1 degrees
const ROW := 0.86602540378
const PETALS: Array[Vector2i] = [
	Vector2i(0, 0), Vector2i(1, 0), Vector2i(0, 1), Vector2i(-1, 1), Vector2i(-1, 0), Vector2i(0, -1), Vector2i(1, -1)]
const PETAL_BY_RESIDUE: Array[int] = [0, 1, 5, 6, 3, 2, 4]


static func petal(h: Vector2i) -> int:
	return PETAL_BY_RESIDUE[posmod(h.x + 5 * h.y, 7)]


@warning_ignore("integer_division")
static func parent(h: Vector2i) -> Vector2i:
	var c := h - PETALS[petal(h)]
	return Vector2i((3 * c.x + c.y) / 7, (2 * c.y - c.x) / 7)


static func child(h: Vector2i, which: int) -> Vector2i:
	return Vector2i(2 * h.x - h.y, h.x + 3 * h.y) + PETALS[which]


@warning_ignore("integer_division")
static func length(h: Vector2i) -> int:
	return (absi(h.x) + absi(h.y) + absi(h.x + h.y)) / 2


## Position on the hex's own level. Neighbours are 1 apart and +y is north.
static func position(h: Vector2i) -> Vector2:
	return Vector2(h.x + h.y * 0.5, h.y * ROW)


static func at(p: Vector2) -> Vector2i:
	var r := p.y / ROW
	var q := p.x - r * 0.5
	var s := -q - r
	var rq := roundf(q)
	var rr := roundf(r)
	var rs := roundf(s)
	var dq := absf(rq - q)
	var dr := absf(rr - r)
	var ds := absf(rs - s)
	if dq > dr and dq > ds: rq = -rr - rs
	elif dr > ds: rr = -rq - rs
	return Vector2i(int(rq), int(rr))


## Level 1 position -> the same spot on a level's own grid.
static func to_level(p: Vector2, level: int) -> Vector2:
	for i in level - 1: p = Vector2(p.x * ZOOM.x - p.y * ZOOM.y, p.x * ZOOM.y + p.y * ZOOM.x)
	return p


## A spot on a level's own grid -> level 1 position.
static func from_level(p: Vector2, level: int) -> Vector2:
	for i in level - 1: p = Vector2(p.x * ZOOM.x + p.y * ZOOM.y, p.y * ZOOM.x - p.x * ZOOM.y) / 7.0
	return p


static func spiral_index(h: Vector2i) -> int:
	var ring := length(h)
	for side in 6:
		var corner := PETALS[side + 1] * ring
		var along := length(h - corner)
		if along < ring and corner + PETALS[(side + 2) % 6 + 1] * along == h:
			return 3 * ring * (ring - 1) + 1 + side * ring + along
	return 0


@warning_ignore("integer_division")
static func from_spiral_index(index: int) -> Vector2i:
	if index == 0: return Vector2i.ZERO
	var ring := 1
	while 3 * ring * (ring + 1) < index: ring += 1
	var place := index - 1 - 3 * ring * (ring - 1)
	var side := place / ring
	return PETALS[side + 1] * ring + PETALS[(side + 2) % 6 + 1] * (place % ring)


## Multiplies as if both were complex numbers: turns and stretches one by the other.
static func times(a: Vector2i, b: Vector2i) -> Vector2i:
	return Vector2i(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x + a.y * b.y)


static func divide(a: Vector2, b: Vector2) -> Vector2:
	return Vector2(a.x * b.x + a.y * b.y, a.y * b.x - a.x * b.y) / b.length_squared()
