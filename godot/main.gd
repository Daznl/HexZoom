extends Control
## Hex Zoom: E and Q to go down and up the levels, scroll to zoom, drag to roll the planet, click to inspect,
## pick a land to paint.
## Hexes are Vector2i(number, level), as in Planet.

const ROOT7 := 2.6457513
const LOOK := -1
const ERASE := -2
const GOLD := Color(1.0, 0.82, 0.25)
const WIDE := 2048 # how wide the textures of lands are

var world := HexWorld.new()
var cam := Vector2.ZERO # what's in the middle of the screen: level 1 hexes east and north of hex 0
var px := 300.0 # the ball's radius in pixels
var level := 1 # the level shown. Only E and Q change it: zooming doesn't.
var brush := LOOK
var hover := Vector2i.ZERO
var selected := Vector2i.ZERO

var _target_px := 300.0
var _anchor := Vector2.ZERO # the screen position that stays still while zooming
var _anchor_at := Vector2.INF # what's there. INF means nothing but space.
var _spinning := true # until something is pressed
var _grabbed := Vector2.INF # the spot being dragged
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
var _lands: Array[ImageTexture] = [] # each level's land texture, then their river and resource ones, then their heights
var _sent_map: WorldMap = null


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
	px = _whole_planet_px()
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
	var planet := world.planet
	var fresh := world.map != _sent_map # the generated world is new, not just an edit
	_sent_map = world.map
	for i in planet.levels:
		# Hex n is at (n % WIDE, n / WIDE). Every hex is worked out by the shader, so only what's in each is sent: its land
		# (which edits change), and its river, resource and height (which they don't, so they're sent once per world).
		var size := world.lands[i].size()
		var rows := ceili(float(size) / WIDE)
		var lands := world.lands[i].duplicate()
		lands.resize(rows * WIDE)
		_send("land%d" % (i + 1), i, Image.create_from_data(WIDE, rows, false, Image.FORMAT_R8, lands))
		if not fresh: continue
		var sides: PackedByteArray = world.map.rivers[i + 1]
		var found: PackedByteArray = world.map.resources[i + 1]
		var tops: PackedInt32Array = world.map.surfaces[i + 1]
		var extra := PackedByteArray()
		extra.resize(rows * WIDE * 2)
		var heights := PackedByteArray()
		heights.resize(rows * WIDE * 2)
		for n in size:
			extra[n * 2] = sides[n]
			extra[n * 2 + 1] = found[n]
			var raised := clampi(tops[n] + 32768, 0, 65535)
			heights[n * 2] = raised >> 8
			heights[n * 2 + 1] = raised & 255
		_send("extra%d" % (i + 1), planet.levels + i, Image.create_from_data(WIDE, rows, false, Image.FORMAT_RG8, extra))
		_send("height%d" % (i + 1), 2 * planet.levels + i, Image.create_from_data(WIDE, rows, false, Image.FORMAT_RG8, heights))
	_material.set_shader_parameter("radius", planet.radius)
	_material.set_shader_parameter("period_hex", planet.periods[0])
	_material.set_shader_parameter("period", planet.period)
	_material.set_shader_parameter("ball", planet.ball)


## Hands the shader a texture, reusing the one in that slot if it's the same size.
func _send(parameter: String, slot: int, image: Image) -> void:
	while _lands.size() <= slot: _lands.append(null)
	var texture := _lands[slot]
	if texture and texture.get_size() == Vector2(image.get_size()) and texture.get_format() == image.get_format():
		texture.update(image)
	else:
		texture = ImageTexture.create_from_image(image)
		_lands[slot] = texture
	_material.set_shader_parameter(parameter, texture)


# ---- View ----

func level_shown() -> float:
	return float(level)


## What's at a point on the screen, or INF if it's space.
func to_map(screen: Vector2) -> Vector2:
	var p := (screen - size / 2.0) / px
	var out := p.length()
	if out >= 1.0: return Vector2.INF
	var curve := asin(out) / out if out > 0.001 else 1.0
	return cam + Vector2(p.x, -p.y) * curve * world.planet.ball


## Where a spot is on the screen. z is above 0 if it's on our side of the planet.
func to_screen(spot: Vector2) -> Vector3:
	var away := world.planet.way(cam, spot) / world.planet.ball
	var angle := away.length()
	if angle > PI / 2: return Vector3(0, 0, -1)
	var flat := size / 2.0 + Vector2(away.x, -away.y) * (sin(angle) / angle if angle > 0.001 else 1.0) * px
	return Vector3(flat.x, flat.y, cos(angle))


## Rolls the planet so a spot on it is at a point on the screen. Returns false if it can't.
func bring(spot: Vector2, screen: Vector2) -> bool:
	var now := to_map(screen)
	if not spot.is_finite() or not now.is_finite(): return false
	cam = world.planet.way(Vector2.ZERO, cam + spot - now)
	return true


func hex_under(screen: Vector2) -> Vector2i:
	var spot := to_map(screen)
	return world.planet.at(roundi(level_shown()), spot) if spot.is_finite() else Vector2i.ZERO


## How big the ball is when all of it fits on the screen above the panels.
func _whole_planet_px() -> float:
	return minf(size.x, size.y - 210.0) / 2.0


## Moves down (step 1) or up (step -1) a level. The view stays exactly as it is: each hex's 7 children are drawn
## inside it, turned 19.1 degrees, or each family of 7 is drawn as its parent.
func change_level(step: int) -> void:
	_spinning = false
	level = clampi(level + step, 1, world.planet.levels)


## Zooms smoothly, keeping what's under the mouse under the mouse. Never changes the level.
func zoom_by(factor: float, around: Vector2) -> void:
	var largest := 320.0 * pow(ROOT7, world.planet.levels - 1) * world.planet.ball # deepest hexes about 320 px
	_target_px = clampf(_target_px * factor, _whole_planet_px(), largest)
	_anchor = around
	_anchor_at = to_map(around)
	_spinning = false


func _process(delta: float) -> void:
	if not is_equal_approx(px, _target_px):
		px = exp(lerpf(log(px), log(_target_px), 1.0 - exp(-12.0 * delta)))
		bring(_anchor_at, _anchor)
	if _spinning: cam = world.planet.way(Vector2.ZERO, cam + Vector2(-delta * 0.25, 0))

	if not _name.has_focus():
		var push := Vector2(
			float(Input.is_physical_key_pressed(KEY_D)) - float(Input.is_physical_key_pressed(KEY_A)),
			float(Input.is_physical_key_pressed(KEY_S)) - float(Input.is_physical_key_pressed(KEY_W)))
		if push != Vector2.ZERO: _turn(-push.normalized() * 600.0 * delta)

	hover = hex_under(_mouse) if _mouse_over else Vector2i.ZERO

	var settings := {
		"size": size, "px": px, "cam": cam, "level": level, "fade": 0.0,
		"hover": hover, "hover_parent": world.planet.parent_of(hover).x if hover.y > 1 else -1, "selected": selected}
	for key: String in settings: _material.set_shader_parameter(key, settings[key])
	_overlay.queue_redraw()

	_status.text = "Level %d of %d" % [level, world.planet.levels]
	if hover.y > 0:
		_status.text += "     %s  %s" % [world.planet.address_of(hover), _spaced(HexWorld.LANDS[world.lands[hover.y - 1][hover.x]])]


## Rolls the planet as if its surface had been pushed by some pixels.
func _turn(by: Vector2) -> void:
	_spinning = false
	cam = world.planet.way(Vector2.ZERO, cam - Vector2(by.x, -by.y) / px * world.planet.ball)
	_anchor_at = to_map(_anchor)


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
		if event.pressed: _grabbed = to_map(event.position)
	elif event is InputEventMouseMotion:
		var right: bool = event.button_mask & (MOUSE_BUTTON_MASK_RIGHT | MOUSE_BUTTON_MASK_MIDDLE)
		if _pressed and event.position.distance_to(_press_at) > 5.0: _dragging = true
		if right or (_dragging and brush == LOOK):
			_spinning = false
			if not bring(_grabbed, event.position):
				_turn(event.relative)
				_grabbed = to_map(event.position)
		elif _pressed and brush != LOOK: _paint(hex_under(event.position))


func _unhandled_key_input(event: InputEvent) -> void:
	_spinning = false
	if not event.pressed or _name.has_focus(): return
	if event.keycode == KEY_Z and event.ctrl_pressed: _undo_last()
	elif event.keycode == KEY_E: change_level(1)
	elif event.keycode == KEY_Q: change_level(-1)
	elif event.keycode == KEY_ESCAPE:
		_pick_brush(LOOK)
		selected = Vector2i.ZERO
		_show_selected()


# ---- Editing ----

func _paint(hex: Vector2i) -> void:
	if hex.y == 0 or hex == _last_painted: return
	_last_painted = hex
	var address := world.planet.address_of(hex)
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
	var address := world.planet.address_of(selected)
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
	var address := world.planet.address_of(selected)
	var state := world.terrain(address)
	var edit := world.edit_at(address)
	_title.text = "Hex %s" % address

	var lines: Array[String] = [_spaced(HexWorld.LANDS[state[6]]), "%s biome" % HexWorld.BIOMES[state[1]]]
	if state[2] >= 0: lines.append("%s altitude" % HexWorld.ALTITUDES[state[2]])
	if state[3] >= 0: lines.append("%s ground" % HexWorld.HIGH_LOW[state[3]])
	lines.append_array(_describe(world.ground(selected)))
	var outer := world.planet.parent_of(selected)
	while outer.y > 0:
		var inside := world.planet.address_of(outer)
		outer = world.planet.parent_of(outer)
		var called: String = world.edit_at(inside).get("Name", "")
		lines.append("Inside %s%s" % [inside, " (%s)" % called if called != "" else ""])
	if edit.has("Note"): lines.append("\n%s" % edit["Note"])
	_details.text = "\n".join(lines)
	if not _name.has_focus(): _name.text = edit.get("Name", "")


## What the generator worked out about a hex, as lines for the panel.
static func _describe(ground: Dictionary) -> Array[String]:
	var lines: Array[String] = []
	var height: int = ground["height"]
	var surface: int = ground["surface"]
	match ground["water"]:
		WorldMap.OCEAN: lines.append("Sea, %s m deep" % _thousands(-height))
		WorldMap.LAKE: lines.append("Lake, %s m deep, %s m up" % [_thousands(surface - height), _thousands(surface)])
		WorldMap.DRY_LAKE: lines.append("Dry lake bed, %s m up" % _thousands(height))
		_: lines.append("%s m above the sea" % _thousands(height))
	var warmth: int = ground["temperature"]
	lines.append("%.1f C on average, %s mm of %s a year" % [warmth / 10.0, _thousands(ground["rain"]),
		"rain and snow" if warmth < 0 else "rain"])
	if ground["sides"] != 0:
		lines.append(["A stream", "A river", "A big river", "A great river"][ground["size"]] + " runs through it")
	if ground["resource"] != 0: lines.append("Resource: %s" % HexWorld.RESOURCES[ground["resource"]])
	return lines


static func _thousands(n: int) -> String:
	var text := str(absi(n))
	var i := text.length() - 3
	while i > 0:
		text = text.insert(i, ",")
		i -= 3
	return ("-" if n < 0 else "") + text


# ---- Drawing and layout ----

func _draw_places() -> void:
	var font := get_theme_default_font()
	for address: String in world.data.get("Edits", {}):
		var called: String = world.edit_at(address).get("Name", "")
		var hex := world.planet.find(address)
		if called == "" or hex.y == 0: continue
		var on_screen := to_screen(world.planet.position_of(hex))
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
		var image := _art(land).get_image()
		image.decompress()
		image.convert(Image.FORMAT_RGBA8)
		image.resize(256, 256, Image.INTERPOLATE_NEAREST) # pixel art: keep the pixels square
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
	help.text = "E / Q to go down / up a level   Scroll to zoom   Drag or WASD to roll the planet   Click to inspect   Ctrl+Z to undo"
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
	for i in HexWorld.LANDS.size(): _add_brush(row, i, _spaced(HexWorld.LANDS[i]), _art(HexWorld.LANDS[i]))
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
	button.custom_minimum_size = Vector2(56, 56)
	button.tooltip_text = "Paint %s" % text if icon else {LOOK: "Click hexes to inspect them", ERASE: "Put a hex back how it was"}[which]
	if icon:
		button.icon = icon
		button.expand_icon = true
		button.icon_alignment = HORIZONTAL_ALIGNMENT_CENTER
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


## A land's picture, or a plain hexagon of about the right colour if it hasn't got one yet.
static func _art(land: String) -> Texture2D:
	var file := "res://art/%s.png" % land
	if ResourceLoader.exists(file): return load(file)
	var colours := {"Forest": Color(0.24, 0.37, 0.17), "Swamp": Color(0.33, 0.38, 0.24)}
	var image := Image.create(256, 256, false, Image.FORMAT_RGBA8)
	for y in 256:
		for x in 256:
			var p := Vector2(x - 127.5, y - 127.5)
			if absf(p.y) < 110.0 and absf(p.x) * 0.866 + absf(p.y) * 0.5 < 110.0 * 0.866 * 1.155:
				image.set_pixel(x, y, colours.get(land, Color.MAGENTA))
	return ImageTexture.create_from_image(image)


static func _box() -> StyleBoxFlat:
	var box := StyleBoxFlat.new()
	box.bg_color = Color(0.09, 0.1, 0.13, 0.92)
	box.set_corner_radius_all(10)
	box.set_content_margin_all(12)
	return box


## "ShallowWater" -> "Shallow water"
static func _spaced(land: String) -> String:
	return land[0] + land.to_snake_case().replace("_", " ").substr(1)
