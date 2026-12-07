extends SceneTree
## Plays the real game with simulated input, checks the results and saves screenshots.
##   godot --path godot -s tests/drive.gd -- --world COPY.json --shots FOLDER
## It paints and renames, so give it a copy of a world (seed 42, radius 3).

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
	await shot("1-start")

	# Scroll in on a spot: what's under the mouse must stay under the mouse.
	var spot := main.size / 2.0 + Vector2(150, -90)
	var before: Vector2 = main.to_map(spot)
	for i in 6:
		wheel(spot, MOUSE_BUTTON_WHEEL_UP)
		await wait(0.1)
	await wait(0.8)
	check(main.to_map(spot).distance_to(before) < 0.01, "zooming kept its place")
	check(roundi(main.level_shown()) == 2, "six scrolls reach level 2, got %s" % main.level_shown())
	await shot("2-level2")

	# Halfway between levels.
	wheel(spot, MOUSE_BUTTON_WHEEL_UP)
	wheel(spot, MOUSE_BUTTON_WHEEL_UP)
	await wait(0.8)
	await shot("3-between")

	key(KEY_E)
	await wait(0.8)
	key(KEY_E)
	await wait(0.8)
	check(roundi(main.level_shown()) == 4, "E reaches level 4, got %s" % main.level_shown())
	move(spot)
	await wait(0.2)
	check(main.hover.z == 4, "hovering a level 4 hex")

	# Select, name, then click away to finish.
	click(spot)
	await wait(0.2)
	check(main.selected == main.hover and main._panel.visible, "clicking selects")
	var address := Hex.address(Vector2i(main.selected.x, main.selected.y), 4)
	main._name.grab_focus()
	main._name.text = "Testville"
	click(spot + Vector2(0, 150))
	await wait(0.2)
	check(saved().get(address, {}).get("Name") == "Testville", "the name was saved on the right hex")
	check(main._name.text == "", "the name box moved on to the new hex")

	# Paint a stroke, then undo it all.
	var original := saved()
	var history: int = main._undo.size()
	main._pick_brush(HexWorld.LANDS.find("Peak"))
	press(spot + Vector2(-200, 0), true)
	for x in range(-200, 1, 20):
		move(spot + Vector2(x, 60), MOUSE_BUTTON_MASK_LEFT)
		await wait(0.03)
	press(spot + Vector2(0, 60), false)
	await wait(0.2)
	var painted: int = main._undo.size() - history
	check(painted >= 3 and saved() != original, "painting made %d edits" % painted)
	await shot("4-painted")
	for i in painted: key(KEY_Z, true)
	await wait(0.2)
	check(saved() == original, "undo put everything back")
	main._pick_brush(main.LOOK)

	# Dragging moves the map and must not select.
	var chosen: Vector3i = main.selected
	var cam: Vector2 = main.cam
	press(spot, true)
	for x in range(0, 100, 10): move(spot + Vector2(x, 0), MOUSE_BUTTON_MASK_LEFT, Vector2(10, 0))
	press(spot + Vector2(90, 0), false)
	await wait(0.1)
	check(main.cam.x < cam.x and main.selected == chosen, "dragging moves and doesn't select")

	# An outside change appears by itself.
	var file := FileAccess.get_file_as_string(main.world.path)
	var data: Dictionary = JSON.parse_string(file)
	data["Edits"]["0"] = {"Land": "IceCap", "Name": "From outside"}
	var out := FileAccess.open(main.world.path, FileAccess.WRITE)
	out.store_string(JSON.stringify(data))
	out.close()
	await wait(1.2)
	check(main.world.terrain("0-000")[6] == HexWorld.LANDS.find("IceCap"), "outside changes load by themselves")

	# Zoom all the way out.
	for i in 25: wheel(main.size / 2.0, MOUSE_BUTTON_WHEEL_DOWN)
	await wait(1.2)
	check(main.level_shown() == 1.0, "zooms back out to level 1")
	await shot("5-out")
	print("ALL PASSED" if failures == 0 else "%d FAILED" % failures)
	quit(failures)


func saved() -> Dictionary:
	return JSON.parse_string(FileAccess.get_file_as_string(main.world.path))["Edits"]


func check(ok: bool, what: String) -> void:
	print("%s  %s" % ["ok  " if ok else "FAIL", what])
	if not ok: failures += 1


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
