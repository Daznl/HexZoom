extends SceneTree
## Plays the real game with simulated input, checks the results and saves screenshots.
##   godot --path godot -s tests/drive.gd -- --world COPY.json --shots FOLDER
## It paints and renames, so give it a copy of a world (radius 3 or more).

var main: Control
var shots: String
var failures := 0


func _initialize() -> void:
	var arguments := OS.get_cmdline_user_args()
	shots = arguments[arguments.find("--shots") + 1]
	main = (load("res://main.tscn") as PackedScene).instantiate()
	root.add_child(main)
	_play()


func _play() -> void:
	await wait(0.5)
	check(main.size == Vector2(1280, 800), "window size is %s" % main.size)
	var facing: Vector2 = main.cam
	await wait(0.3)
	check(main.cam != facing, "the planet turns until it's touched")
	await shot("1-start")

	# Every pixel the screen maths thinks is a hex must be that hex, all over the planet.
	click(Vector2(20, 400))
	await wait(0.1)
	if "--facing" in OS.get_cmdline_user_args(): # start somewhere particular, instead of wherever it had turned to
		main.cam.x = float(OS.get_cmdline_user_args()[OS.get_cmdline_user_args().find("--facing") + 1])
		main.cam.y = main.cam.x * 0.7
	check(main.selected == Vector2i.ZERO and not main._spinning, "clicking space selects nothing and stops it turning")
	check(round_trips() == 0, "screen positions round trip")

	# Scrolling zooms on the spot under the mouse, and never changes the level.
	var spot := main.size / 2.0 + Vector2(150, -90)
	move(spot)
	var before: Vector3 = main.pick(spot)
	var px_before: float = main.px
	for i in 6:
		wheel(spot, MOUSE_BUTTON_WHEEL_UP)
		await wait(0.05)
	await wait(0.8)
	check(main.px > px_before * 3.0, "scrolling zooms in, %.0f px to %.0f px" % [px_before, main.px])
	check(main.level == 1, "zooming doesn't change the level, got %d" % main.level)
	check(off_by(before, spot) < 1.5, "zooming kept its place, drifted %.2f px" % off_by(before, spot))

	# E and Q change the level at once, and don't move or zoom the view at all.
	var cam_before: Vector2 = main.cam
	px_before = main.px
	key(KEY_E)
	check(main.level == 2, "E goes down to level 2, got %d" % main.level)
	check(main.px == px_before and main.cam == cam_before, "changing level doesn't zoom or move")
	await wait(0.1)
	await shot("2-level2")
	for i in 3: key(KEY_E) # one more than needed: E does nothing on the deepest level
	check(main.level == 4, "E reaches level 4, got %d" % main.level)
	key(KEY_Q)
	check(main.level == 3, "Q goes back up to level 3, got %d" % main.level)
	check(absf(main.px - px_before) < 0.5 and main.cam.distance_to(cam_before) < 0.001, "still no zoom or move")
	key(KEY_E)

	# Zoom in until level 4 hexes are big enough to click.
	var scrolls := 0
	while main._target_px / main.world.planet.ball / pow(main.ROOT7, 3) < 120.0 and scrolls < 60:
		wheel(spot, MOUSE_BUTTON_WHEEL_UP)
		scrolls += 1
		await wait(0.03)
	await wait(1.0)
	check(main.level == 4, "%d scrolls later it's still level 4" % scrolls)
	check(round_trips() == 0, "screen positions round trip close up, tilted")
	await shot("3-tilted")
	var hex: Vector2i = main.hex_under(spot)
	main._mouse_over = true # the real pointer may be outside the window, which would switch hovering off
	move(spot)
	await wait(0.1)
	check(main.hover == hex, "hovering a hex")

	# Select, name, then click another to finish.
	click(spot)
	await wait(0.1)
	check(main.selected == hex and main._panel.visible, "clicking selects")
	var address: String = main.world.planet.address_of(hex)
	main._name.grab_focus()
	main._name.text = "Testville"
	var below: Vector2i = main.hex_under(spot + Vector2(0, 170))
	click(spot + Vector2(0, 170))
	await wait(0.1)
	check(main.selected == below and below != hex, "clicking another selects that instead")
	check(saved().get(address, {}).get("Name") == "Testville", "the name was saved on the right hex")
	check(main._name.text == "", "the name box moved on to the new hex")

	# Tilting and turning goes round what's in the middle, and T looks straight down and back.
	var middle := main.size / 2.0
	var there: Vector3 = main.pick(middle)
	press(middle, true, MOUSE_BUTTON_RIGHT)
	for i in 20: move(middle + Vector2(i * 8, i * 4), MOUSE_BUTTON_MASK_RIGHT, Vector2(8, 4))
	press(middle + Vector2(152, 76), false, MOUSE_BUTTON_RIGHT)
	await wait(1.0)
	check(main.turn > 0.8 and main.tilt < 0.6, "right-dragging turns and tilts, %.2f and %.2f" % [main.turn, main.tilt])
	check(off_by(there, middle) < 1.5, "the middle stayed put, moved %.2f px" % off_by(there, middle))
	check(round_trips() == 0, "screen positions round trip, turned")
	await shot("3-turned")
	key(KEY_T)
	await wait(1.0)
	check(main.leaning() < 0.01 and absf(main.turn) < 0.01, "T looks straight down with north up")
	key(KEY_EQUAL)
	check(main.relief > 1.2, "+ makes it taller")
	key(KEY_MINUS)
	key(KEY_T)
	await wait(1.0)
	check(main.leaning() > 0.8, "T tilts it back")

	# Paint a stroke, then undo it all.
	var original := saved()
	var history: int = main._undo.size()
	main._pick_brush(HexWorld.LANDS.find("Peak"))
	press(spot + Vector2(-300, 0), true)
	for x in range(-300, 1, 20):
		move(spot + Vector2(x, 60), MOUSE_BUTTON_MASK_LEFT)
		await wait(0.03)
	press(spot + Vector2(0, 60), false)
	await wait(0.2)
	var painted: int = main._undo.size() - history
	check(painted >= 2 and saved() != original, "painting made %d edits" % painted)
	var peak: Vector2i = main.world.planet.find(main._undo[-1][0])
	check(main.world.tops[peak.y - 1][peak.x] >= 4500, "a painted peak stands %d m up" % main.world.tops[peak.y - 1][peak.x])
	var after_paint: PackedByteArray = main.world.lands[-1].duplicate()
	main.world._fill_all()
	check(main.world.lands[-1] == after_paint, "redoing just around the paint matches redoing everything")
	await shot("4-painted")
	var started := Time.get_ticks_usec()
	main._upload()
	print("      redrawing after a paint takes %.1f ms" % ((Time.get_ticks_usec() - started) / 1000.0))
	for i in painted: key(KEY_Z, true)
	await wait(0.2)
	check(saved() == original, "undo put everything back")
	main._pick_brush(main.LOOK)

	# Dragging moves the map and must not select.
	var chosen: Vector2i = main.selected
	var held: Vector3 = main.pick(spot)
	press(spot, true)
	for x in range(0, 100, 10): move(spot + Vector2(x, 0), MOUSE_BUTTON_MASK_LEFT, Vector2(10, 0))
	press(spot + Vector2(90, 0), false)
	await wait(0.1)
	check(off_by(held, spot + Vector2(90, 0)) < 0.5 and main.selected == chosen, "dragging holds its spot and doesn't select")

	# An outside change appears by itself.
	var file := FileAccess.get_file_as_string(main.world.path)
	var data: Dictionary = JSON.parse_string(file)
	data["Edits"]["0"] = {"Land": "IceCap", "Name": "From outside"}
	var out := FileAccess.open(main.world.path, FileAccess.WRITE)
	out.store_string(JSON.stringify(data))
	out.close()
	await wait(1.2)
	check(main.world.terrain("0-000")[6] == HexWorld.LANDS.find("IceCap"), "outside changes load by themselves")

	# Back up to level 1, then zoom all the way out.
	for i in 6: key(KEY_Q)
	check(main.level == 1, "Q goes back up to level 1, got %d" % main.level)
	for i in 40: wheel(main.size / 2.0, MOUSE_BUTTON_WHEEL_DOWN)
	await wait(1.2)
	check(absf(main.px - main._whole_planet_px()) < 0.5, "zooms back out to the whole planet")
	await shot("5-out")

	# Roll right round every way. It should never jump, and in the end everything should have come past.
	var seen := {}
	for drag: Vector2 in [Vector2(220, 0), Vector2(0, 220), Vector2(-160, 130)]:
		var lurch := 0.0
		for turn in 14:
			var from := main.size / 2.0 - drag / 2.0
			press(from, true)
			for i in range(1, 26):
				var was: Vector2 = main.cam
				move(from + drag * i / 25.0, MOUSE_BUTTON_MASK_LEFT, drag / 25.0)
				lurch = maxf(lurch, main.world.planet.way(was, main.cam).length())
			press(from + drag, false)
			await wait(0.03)
			seen[main.hex_under(main.size / 2.0)] = true
		check(lurch < 0.5, "rolls smoothly, biggest jump %.2f hexes" % lurch)
	check(seen.size() > 15, "rolled over %d different hexes" % seen.size())
	await shot("6-round")
	print("ALL PASSED" if failures == 0 else "%d FAILED" % failures)
	quit(failures)


func saved() -> Dictionary:
	return JSON.parse_string(FileAccess.get_file_as_string(main.world.path))["Edits"]


func check(ok: bool, what: String) -> void:
	print("%s  %s" % ["ok  " if ok else "FAIL", what])
	if not ok: failures += 1


## How many pixels something pick() found is from a point on the screen.
func off_by(there: Vector3, screen: Vector2) -> float:
	var on_screen: Vector3 = main.to_screen(Vector2(there.x, there.y), there.z)
	return Vector2(on_screen.x, on_screen.y).distance_to(screen)


## How many of a grid of points on the screen aren't where what's found there would be drawn.
func round_trips() -> int:
	var wrong := 0
	for x in range(380, 900, 13):
		for y in range(140, 660, 13):
			var there: Vector3 = main.pick(Vector2(x, y))
			if there.is_finite() and off_by(there, Vector2(x, y)) > 0.2: wrong += 1
	if wrong > 0: print("      %d wrong" % wrong)
	return wrong


func wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func shot(called: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/%s.png" % [shots, called])


func move(at: Vector2, buttons := 0, relative := Vector2.ZERO) -> void:
	var event := InputEventMouseMotion.new()
	event.position = at
	event.relative = relative
	event.button_mask = buttons
	root.push_input(event, true)


func press(at: Vector2, down: bool, button := MOUSE_BUTTON_LEFT) -> void:
	move(at)
	var event := InputEventMouseButton.new()
	event.position = at
	event.button_index = button
	event.pressed = down
	root.push_input(event, true)


func click(at: Vector2) -> void:
	press(at, true)
	press(at, false)


func wheel(at: Vector2, button: MouseButton) -> void:
	press(at, true, button)
	press(at, false, button)


func key(code: Key, ctrl := false) -> void:
	for down in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.ctrl_pressed = ctrl
		event.pressed = down
		root.push_input(event, true)
