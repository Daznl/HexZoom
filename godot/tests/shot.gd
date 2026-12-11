extends SceneTree
## Saves pictures of the real game from chosen places, and says how long frames take. Needs a display, not --headless.
##   godot --path godot -s tests/shot.gd -- --world FILE --out FOLDER [--size 2560x1400] [--hover] NAME:HEX:LEVEL:HEX_PX:TILT:TURN ...
## HEX is an address to put in the middle, HEX_PX how big that level's hexes should be (0 for the whole planet), and TILT and
## TURN are in radians. For example: peaks:206-030:3:40:1.1:0.9
## --hover puts the mouse in the middle, so the families of the hex there light up.

func _initialize() -> void:
	var arguments := OS.get_cmdline_user_args()
	var out := arguments[arguments.find("--out") + 1]
	var main: Control = (load("res://main.tscn") as PackedScene).instantiate()
	root.add_child(main)
	if "--size" in arguments:
		var wanted := arguments[arguments.find("--size") + 1].split("x")
		DisplayServer.window_set_size(Vector2i(int(wanted[0]), int(wanted[1])))
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	for i in 8: await process_frame
	main._spinning = false
	for argument in arguments:
		var parts := argument.split(":")
		if parts.size() != 6: continue
		var planet: Planet = main.world.planet
		var hex := planet.find(parts[1])
		main.level = int(parts[2])
		main._target_tilt = float(parts[4])
		main.tilt = main._target_tilt
		main._target_turn = float(parts[5])
		main.turn = main._target_turn
		main.px = float(parts[3]) * planet.ball * pow(main.ROOT7, main.level - 1) if float(parts[3]) > 0.0 else main._whole_planet_px()
		main._target_px = main.px
		var spot := planet.position_of(hex)
		main.bring(Vector3(spot.x, spot.y, main.top_of(hex)), main.size / 2.0)
		main._mouse_over = "--hover" in arguments
		main._mouse = main.size / 2.0
		for i in 3: await process_frame
		var started := Time.get_ticks_usec()
		for i in 30: await process_frame
		print("%s: %.1f ms a frame" % [parts[0], (Time.get_ticks_usec() - started) / 30000.0])
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png("%s/%s.png" % [out, parts[0]])
	quit()
