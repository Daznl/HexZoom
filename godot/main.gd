extends Control
## Hex Zoom: scroll to zoom through the levels, drag to spin the globe, click to inspect, pick a land to paint.
## Hexes are Vector2i(number, level), as in Globe.

const ROOT7 := 2.6457513
const HEX_PX := 150.0 # how big a level's hexes are on screen when that level is fully in view
const LOOK := -1
const ERASE := -2
const GOLD := Color(1.0, 0.82, 0.25)

var world := HexWorld.new()
var latitude := 0.35 # where we're looking from, in radians
var longitude := 0.0
var px := 300.0 # the globe's radius in pixels
var brush := LOOK
var hover := Vector2i.ZERO
var selected := Vector2i.ZERO

var _target_px := 300.0
var _spinning := true # until something is pressed
var _anchor := Vector2.ZERO # the screen position that stays still while zooming
var _anchor_at := Vector3.ZERO # which way that is from the middle of the globe. Zero means off the edge.
var _grabbed := Vector3.ZERO # the part of the globe being dragged
var _mouse := Vector2.ZERO
var _mouse_over := false
var _pressed := false
var _dragging := false
var _press_at := Vector2.ZERO
var _last_painted := Vector2i.ZERO
var _undo: Array = [] # [address, the edit before]

var _material := ShaderMaterial.new()
var _overlay := Control.new()
var _status := Label.new()
var _panel := PanelContainer.new()
var _title := Label.new()
var _details := Label.new()
var _name := LineEdit.new()
var _brushes := {}


func _ready() -> void:
	focus_mode = Control.FOCUS_ALL
	mouse_entered.connect(func() -> void: _mouse_over = true)
	mouse_exited.connect(func() -> void: _mouse_over = false)
	_build_map()
	_build_ui()

	var arguments := OS.get_cmdline_user_args()
	var at := arguments.find("--world")
	world.path = arguments[at + 1] if at >= 0 and at + 1 < arguments.size() else "user://world.json"
	if FileAccess.file_exists(world.path):
		if not world.reload(): return _fail("%s isn't a world file." % world.path)
	elif not world.create(randi() % 1000000):
		return _fail("Couldn't save a new world to %s." % world.path)
	_upload()
	px = minf(size.x, size.y - 210.0) / 2.0
	_target_px = px

	var timer := Timer.new()
	timer.wait_time = 0.5
	timer.timeout.connect(_check_for_changes)
	add_child(timer)
	timer.start()


func _fail(message: String) -> void:
	_status.text = message
	set_process(false)
	mouse_filter = Control.MOUSE_FILTER_IGNORE


## Shows edits made with the hexzoom command while the game is running.
func _check_for_changes() -> void:
	if world.reload():
		_undo.clear()
		_upload()
		_show_selected()


func _upload() -> void:
	var globe := world.globe
	var corners := PackedVector3Array()
	for face: Array in Globe.FACES:
		for corner: int in face: corners.append(globe.corners[corner])
	_material.set_shader_parameter("corners", corners)
	_material.set_shader_parameter("middles", globe.middles)

	var edges := PackedVector2Array()
	edges.resize(4)
	var origin_q := Vector4i.ZERO
	var origin_r := Vector4i.ZERO
	var width := Vector4i.ZERO
	for i in globe.levels:
		edges[i] = Hex.position(globe.edges[i])
		origin_q[i] = globe.origins[i].x
		origin_r[i] = globe.origins[i].y
		width[i] = globe.widths[i]
		var lands := world.lands[i]
		var slots := globe.slots[i]
		var bytes := PackedByteArray()
		bytes.resize(slots.size() * 3)
		for slot in slots.size():
			var number := slots[slot]
			if number < 0: continue
			bytes[slot * 3] = lands[number]
			bytes[slot * 3 + 1] = number & 255
			bytes[slot * 3 + 2] = number >> 8
		var image := Image.create_from_data(width[i], width[i] * 20, false, Image.FORMAT_RGB8, bytes)
		_material.set_shader_parameter("land%d" % (i + 1), ImageTexture.create_from_image(image))
	_material.set_shader_parameter("edges", edges)
	_material.set_shader_parameter("origin_q", origin_q)
	_material.set_shader_parameter("origin_r", origin_r)
	_material.set_shader_parameter("width", width)


# ---- View ----

func level_shown() -> float:
	return clampf(1.0 + log(px * 1.06 / world.globe.size / HEX_PX) / log(ROOT7), 1.0, world.globe.levels)


func _toward_us() -> Vector3: return Globe.direction(latitude, longitude)
func _east() -> Vector3: return Vector3(cos(longitude), 0, -sin(longitude))
func _north() -> Vector3: return _toward_us().cross(_east())


## Which way a point on the screen is from the middle of the globe, or zero if it's off the edge.
func to_globe(screen: Vector2) -> Vector3:
	var p := (screen - size / 2.0) / px
	var depth := 1.0 - p.length_squared()
	return (_east() * p.x - _north() * p.y + _toward_us() * sqrt(depth)).normalized() if depth > 0.0 else Vector3.ZERO


## Where a direction is on the screen. z is above 0 if it's on our side of the globe.
func to_screen(spot: Vector3) -> Vector3:
	var flat := size / 2.0 + Vector2(spot.dot(_east()), -spot.dot(_north())) * px
	return Vector3(flat.x, flat.y, spot.dot(_toward_us()))


## Turns the globe so a spot on it is at a point on the screen, keeping north up.
## Returns false, and does nothing, if that can't be done without a lurch. That happens by the poles and the rim.
func bring(spot: Vector3, screen: Vector2) -> bool:
	var p := (screen - size / 2.0) / px
	var right := p.x
	var up := -p.y
	var depth := 1.0 - right * right - up * up
	if spot == Vector3.ZERO or depth < 0.05: return false
	depth = sqrt(depth)
	var lean := atan2(up, depth)
	var climb := spot.y / sqrt(up * up + depth * depth)
	if absf(climb) > 1.0: return false
	climb = asin(climb)
	var one := wrapf(climb - lean, -PI, PI)
	var other := wrapf(PI - climb - lean, -PI, PI)
	var tilt := one if absf(one - latitude) <= absf(other - latitude) else other
	var turned := atan2(spot.x, spot.z) - atan2(right, depth * cos(tilt) - up * sin(tilt))
	if absf(tilt) > PI / 2 or absf(angle_difference(longitude, turned)) > 0.3: return false
	latitude = tilt
	longitude = wrapf(turned, -PI, PI)
	return true


func hex_under(screen: Vector2) -> Vector2i:
	var spot := to_globe(screen)
	return world.globe.at(roundi(level_shown()), spot) if spot != Vector3.ZERO else Vector2i.ZERO


func zoom_by(factor: float, around: Vector2) -> void:
	var largest := 320.0 * pow(ROOT7, world.globe.levels - 1) * world.globe.size / 1.06
	_target_px = clampf(_target_px * factor, minf(size.x, size.y) * 0.25, largest)
	_anchor = around
	_anchor_at = to_globe(around)
	_spinning = false


func _process(delta: float) -> void:
	if not is_equal_approx(px, _target_px):
		px = exp(lerpf(log(px), log(_target_px), 1.0 - exp(-12.0 * delta)))
		bring(_anchor_at, _anchor)
	if _spinning: longitude = wrapf(longitude - delta * 0.12, -PI, PI)

	if not _name.has_focus():
		var push := Vector2(
			float(Input.is_physical_key_pressed(KEY_D)) - float(Input.is_physical_key_pressed(KEY_A)),
			float(Input.is_physical_key_pressed(KEY_S)) - float(Input.is_physical_key_pressed(KEY_W)))
		if push != Vector2.ZERO: _turn(-push.normalized() * 600.0 * delta)

	hover = hex_under(_mouse) if _mouse_over else Vector2i.ZERO

	var shown := level_shown()
	var level := mini(int(shown), world.globe.levels)
	var settings := {
		"size": size, "px": px, "east": _east(), "north": _north(), "near": _toward_us(), "level": level,
		"fade": smoothstep(0.3, 0.7, shown - level) if level < world.globe.levels else 0.0,
		"hover": hover, "hover_parent": world.globe.parent_of(hover).x if hover.y > 1 else -1, "selected": selected}
	for key: String in settings: _material.set_shader_parameter(key, settings[key])
	_overlay.queue_redraw()

	_status.text = "Level %d of %d" % [roundi(shown), world.globe.levels]
	if hover.y > 0:
		_status.text += "     %s  %s" % [world.globe.address_of(hover), _spaced(HexWorld.LANDS[world.lands[hover.y - 1][hover.x]])]


## Spins the globe as if its surface had been pushed by some pixels.
func _turn(by: Vector2) -> void:
	_spinning = false
	latitude = clampf(latitude + by.y / px, -PI / 2, PI / 2)
	longitude = wrapf(longitude - by.x / px / maxf(0.5, cos(latitude)), -PI, PI)
	_anchor_at = to_globe(_anchor)


# ---- Input ----

func _gui_input(event: InputEvent) -> void:
	if event is InputEventMouse: _mouse = event.position
	if event is InputEventMouseButton:
		if event.pressed and event.button_index == MOUSE_BUTTON_WHEEL_UP: zoom_by(1.25, event.position)
		elif event.pressed and event.button_index == MOUSE_BUTTON_WHEEL_DOWN: zoom_by(0.8, event.position)
		elif event.button_index == MOUSE_BUTTON_LEFT:
			if event.pressed:
				grab_focus() # also finishes typing a name, so do this before the selection changes
				_spinning = false
				_press_at = event.position
				_last_painted = Vector2i.ZERO
				if brush != LOOK: _paint(hex_under(event.position))
			elif _pressed and not _dragging and brush == LOOK:
				selected = hex_under(event.position)
				_show_selected()
			_pressed = event.pressed
			_dragging = false
		if event.pressed: _grabbed = to_globe(event.position)
	elif event is InputEventMouseMotion:
		var right: bool = event.button_mask & (MOUSE_BUTTON_MASK_RIGHT | MOUSE_BUTTON_MASK_MIDDLE)
		if _pressed and event.position.distance_to(_press_at) > 5.0: _dragging = true
		if right or (_dragging and brush == LOOK):
			_turn(event.relative)
			if not bring(_grabbed, event.position): _grabbed = to_globe(event.position)
		elif _pressed and brush != LOOK: _paint(hex_under(event.position))


func _unhandled_key_input(event: InputEvent) -> void:
	_spinning = false
	if not event.pressed or _name.has_focus(): return
	if event.keycode == KEY_Z and event.ctrl_pressed: _undo_last()
	elif event.keycode == KEY_E: zoom_by(ROOT7, _mouse)
	elif event.keycode == KEY_Q: zoom_by(1.0 / ROOT7, _mouse)
	elif event.keycode == KEY_ESCAPE:
		_pick_brush(LOOK)
		selected = Vector2i.ZERO
		_show_selected()


# ---- Editing ----

func _paint(hex: Vector2i) -> void:
	if hex.y == 0 or hex == _last_painted: return
	_last_painted = hex
	var address := world.globe.address_of(hex)
	var edit := world.edit_at(address).duplicate()
	if brush == ERASE:
		for key in ["Land", "Biome", "Altitude", "HighLow"]: edit.erase(key)
	else: edit["Land"] = HexWorld.LANDS[brush]
	_change(address, edit)


func _change(address: String, edit: Dictionary, remember := true) -> void:
	var before := world.edit_at(address).duplicate()
	if edit == before: return
	if remember: _undo.append([address, before])
	if not world.set_edit(address, edit): OS.alert("Couldn't save %s" % world.path, "Hex Zoom")
	_upload()
	_show_selected()


func _undo_last() -> void:
	if _undo.is_empty(): return
	var last: Array = _undo.pop_back()
	_change(last[0], last[1], false)


func _rename() -> void:
	if selected.y == 0: return
	var address := world.globe.address_of(selected)
	var edit := world.edit_at(address).duplicate()
	var text := _name.text.strip_edges()
	if text == "": edit.erase("Name")
	else: edit["Name"] = text
	_change(address, edit)


func _pick_brush(which: int) -> void:
	brush = which
	for key in _brushes: _brushes[key].set_pressed_no_signal(key == which)


func _show_selected() -> void:
	_panel.visible = selected.y > 0
	if selected.y == 0: return
	var address := world.globe.address_of(selected)
	var state := world.terrain(address)
	var edit := world.edit_at(address)
	_title.text = "Hex %s" % address

	var lines: Array[String] = [_spaced(HexWorld.LANDS[state[6]]), "%s biome" % HexWorld.BIOMES[state[1]]]
	if state[2] >= 0: lines.append("%s altitude" % HexWorld.ALTITUDES[state[2]])
	if state[3] >= 0: lines.append("%s ground" % HexWorld.HIGH_LOW[state[3]])
	var spot := world.globe.position_of(selected)
	lines.append("%d%s  %d%s" % [roundi(absf(rad_to_deg(asin(clampf(spot.y, -1, 1))))), "N" if spot.y >= 0 else "S",
		roundi(absf(rad_to_deg(atan2(spot.x, spot.z)))), "E" if spot.x >= 0 else "W"])
	var outer := world.globe.parent_of(selected)
	while outer.y > 0:
		var inside := world.globe.address_of(outer)
		outer = world.globe.parent_of(outer)
		var called: String = world.edit_at(inside).get("Name", "")
		lines.append("Inside %s%s" % [inside, " (%s)" % called if called != "" else ""])
	if edit.has("Note"): lines.append("\n%s" % edit["Note"])
	_details.text = "\n".join(lines)
	if not _name.has_focus(): _name.text = edit.get("Name", "")


# ---- Drawing and layout ----

func _draw_places() -> void:
	var font := get_theme_default_font()
	for address: String in world.data.get("Edits", {}):
		var called: String = world.edit_at(address).get("Name", "")
		var hex := world.globe.find(address)
		if called == "" or hex.y == 0: continue
		var on_screen := to_screen(world.globe.position_of(hex))
		var clear := smoothstep(0.0, 0.2, on_screen.z) # fade out as it goes over the horizon
		if clear <= 0.0: continue
		var spot := Vector2(on_screen.x, on_screen.y)
		_overlay.draw_circle(spot, 7.0, Color(Color.WHITE, clear), true, -1.0, true)
		_overlay.draw_circle(spot, 4.5, Color(0.86, 0.16, 0.2, clear), true, -1.0, true)
		var start := spot + Vector2(12, 6)
		_overlay.draw_string_outline(font, start, called, HORIZONTAL_ALIGNMENT_LEFT, -1, 17, 6, Color(0, 0, 0, 0.85 * clear))
		_overlay.draw_string(font, start, called, HORIZONTAL_ALIGNMENT_LEFT, -1, 17, Color(Color.WHITE, clear))


func _build_map() -> void:
	_material.shader = preload("res://hex_map.gdshader")
	var pictures: Array[Image] = []
	for land in HexWorld.LANDS:
		var image := (load("res://art/%s.png" % land) as Texture2D).get_image()
		image.decompress()
		image.convert(Image.FORMAT_RGBA8)
		image.resize(256, 256)
		image.generate_mipmaps()
		pictures.append(image)
	var art := Texture2DArray.new()
	art.create_from_images(pictures)
	_material.set_shader_parameter("art", art)

	var map := ColorRect.new()
	map.material = _material
	_overlay.draw.connect(_draw_places)
	for layer: Control in [map, _overlay]:
		layer.set_anchors_preset(Control.PRESET_FULL_RECT)
		layer.mouse_filter = Control.MOUSE_FILTER_IGNORE
		add_child(layer)


func _build_ui() -> void:
	_status.position = Vector2(16, 12)
	_status.add_theme_font_size_override("font_size", 20)
	var help := Label.new()
	help.position = Vector2(16, 42)
	help.text = "Scroll or E / Q to zoom   Drag or WASD to spin   Click to inspect   Ctrl+Z to undo"
	help.add_theme_font_size_override("font_size", 14)
	for label: Label in [_status, help]:
		label.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.8))
		label.add_theme_constant_override("outline_size", 6)
		add_child(label)

	# The panel for the selected hex
	_panel.add_theme_stylebox_override("panel", _box())
	_panel.set_anchors_and_offsets_preset(Control.PRESET_TOP_RIGHT)
	_panel.grow_horizontal = Control.GROW_DIRECTION_BEGIN
	_panel.position += Vector2(-16, 16)
	_panel.custom_minimum_size.x = 240
	_panel.visible = false
	var column := VBoxContainer.new()
	column.add_theme_constant_override("separation", 8)
	_title.add_theme_font_size_override("font_size", 22)
	_title.add_theme_color_override("font_color", GOLD)
	_details.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_name.placeholder_text = "Name this place"
	_name.text_submitted.connect(func(_text: String) -> void: grab_focus())
	_name.focus_exited.connect(_rename)
	for part: Control in [_title, _details, _name]: column.add_child(part)
	_panel.add_child(column)
	add_child(_panel)

	# The row of brushes
	var bar := PanelContainer.new()
	bar.add_theme_stylebox_override("panel", _box())
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 4)
	bar.add_child(row)
	_add_brush(row, LOOK, "Look", null)
	for i in HexWorld.LANDS.size(): _add_brush(row, i, _spaced(HexWorld.LANDS[i]), load("res://art/%s.png" % HexWorld.LANDS[i]))
	_add_brush(row, ERASE, "Erase", null)
	bar.set_anchors_and_offsets_preset(Control.PRESET_CENTER_BOTTOM)
	bar.grow_horizontal = Control.GROW_DIRECTION_BOTH
	bar.grow_vertical = Control.GROW_DIRECTION_BEGIN
	bar.position.y -= 14
	add_child(bar)
	_pick_brush(LOOK)


func _add_brush(row: HBoxContainer, which: int, text: String, icon: Texture2D) -> void:
	var button := Button.new()
	button.toggle_mode = true
	button.focus_mode = Control.FOCUS_NONE
	button.custom_minimum_size = Vector2(64, 64)
	button.tooltip_text = "Paint %s" % text if icon else {LOOK: "Click hexes to inspect them", ERASE: "Put a hex back how it was"}[which]
	if icon:
		button.icon = icon
		button.expand_icon = true
		button.icon_alignment = HORIZONTAL_ALIGNMENT_CENTER
		if which == HexWorld.LANDS.find("IceCap"): button.add_theme_color_override("icon_normal_color", Color(1.6, 1.7, 1.9))
	else: button.text = text
	var chosen := StyleBoxFlat.new()
	chosen.bg_color = Color(GOLD, 0.25)
	chosen.border_color = GOLD
	chosen.set_border_width_all(2)
	chosen.set_corner_radius_all(6)
	chosen.set_content_margin_all(5)
	for look in ["pressed", "hover_pressed"]: button.add_theme_stylebox_override(look, chosen)
	button.pressed.connect(_pick_brush.bind(which))
	_brushes[which] = button
	row.add_child(button)


static func _box() -> StyleBoxFlat:
	var box := StyleBoxFlat.new()
	box.bg_color = Color(0.09, 0.1, 0.13, 0.92)
	box.set_corner_radius_all(10)
	box.set_content_margin_all(12)
	return box


## "ShallowWater" -> "Shallow water"
static func _spaced(land: String) -> String:
	return land[0] + land.to_snake_case().replace("_", " ").substr(1)
