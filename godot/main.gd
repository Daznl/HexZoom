extends Control
## Hex Zoom: E and Q to zoom through the levels, drag to roll the planet, click to inspect, pick a land to paint.
## Hexes are Vector2i(number, level), as in Planet.

const ROOT7 := 2.6457513
const HEX_PX := 150.0 # how big a level's hexes are on screen when that level is fully in view
const LOOK := -1
const ERASE := -2
const GOLD := Color(1.0, 0.82, 0.25)
const WIDE := 2048 # how wide the textures of lands are

var world := HexWorld.new()
var cam := Vector2.ZERO # what's in the middle of the screen: level 1 hexes east and north of hex 0
var px := 300.0 # the ball's radius in pixels
var brush := LOOK
var hover := Vector2i.ZERO
var selected := Vector2i.ZERO

var _target_px := 300.0
var _spinning := true # until something is pressed
var _anchor := Vector2.ZERO # the screen position that stays still while zooming
var _anchor_at := Vector2.INF # what's there. INF means nothing but space.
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
var _lands: Array[ImageTexture] = []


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
	for i in planet.levels:
		# Hex n's land is at (n % WIDE, n / WIDE). Every hex is worked out by the shader, so only the lands are sent.
		var lands := world.lands[i]
		var rows := ceili(float(lands.size()) / WIDE)
		var bytes := lands.duplicate()
		bytes.resize(rows * WIDE)
		var image := Image.create_from_data(WIDE, rows, false, Image.FORMAT_R8, bytes)
		var texture: ImageTexture = _lands[i] if i < _lands.size() else null
		if texture and texture.get_size() == Vector2(WIDE, rows): texture.update(image)
		else:
			texture = ImageTexture.create_from_image(image)
			if i < _lands.size(): _lands[i] = texture
			else: _lands.append(texture)
		_material.set_shader_parameter("land%d" % (i + 1), texture)
	_material.set_shader_parameter("radius", planet.radius)
	_material.set_shader_parameter("period_hex", planet.periods[0])
	_material.set_shader_parameter("period", planet.period)
	_material.set_shader_parameter("ball", planet.ball)


# ---- View ----

func level_shown() -> float:
	return clampf(1.0 + log(px / world.planet.ball / HEX_PX) / log(ROOT7), 1.0, world.planet.levels)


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


## How big the ball is when a level is fully in view (level 1.0, 2.0 and so on).
func px_for(level: float) -> float:
	return world.planet.ball * HEX_PX * pow(ROOT7, level - 1.0)


## How big the ball is when all of it fits on the screen above the panels.
func _whole_planet_px() -> float:
	return minf(size.x, size.y - 210.0) / 2.0


## Zooms in (step 1) or out (step -1) to the next whole level, so each level is shown on its own rather than
## blended with the next. Out past level 1 shows the whole planet.
func zoom_level(step: int, around: Vector2) -> void:
	var now := 1.0 + log(_target_px / px_for(1.0)) / log(ROOT7)
	var to := maxf(floorf(now + 0.01) + 1.0, 1.0) if step > 0 else ceilf(now - 0.01) - 1.0
	if to > world.planet.levels: return
	_target_px = px_for(to) if to >= 1.0 else minf(_whole_planet_px(), _target_px)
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

	var shown := level_shown()
	var level := mini(int(shown), world.planet.levels)
	var settings := {
		"size": size, "px": px, "cam": cam, "level": level,
		"fade": smoothstep(0.3, 0.7, shown - level) if level < world.planet.levels else 0.0,
		"hover": hover, "hover_parent": world.planet.parent_of(hover).x if hover.y > 1 else -1, "selected": selected}
	for key: String in settings: _material.set_shader_parameter(key, settings[key])
	_overlay.queue_redraw()

	_status.text = "Level %d of %d" % [roundi(shown), world.planet.levels]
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
		if event.button_index == MOUSE_BUTTON_LEFT:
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
	elif event.keycode == KEY_E: zoom_level(1, _mouse)
	elif event.keycode == KEY_Q: zoom_level(-1, _mouse)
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
	var outer := world.planet.parent_of(selected)
	while outer.y > 0:
		var inside := world.planet.address_of(outer)
		outer = world.planet.parent_of(outer)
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
	help.text = "E / Q to zoom   Drag or WASD to roll the planet   Click to inspect   Ctrl+Z to undo"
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
	button.custom_minimum_size = Vector2(64, 64)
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
