class_name Hex
## Hex grid maths. A hex is a Vector2i(q, r): q steps east plus r steps north-east.
## Mirrors dotnet/HexZoom.Core/Hex.cs, where the reasoning is explained.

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
