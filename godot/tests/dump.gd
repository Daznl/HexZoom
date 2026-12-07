extends SceneTree
## Prints every hex as "HEX address east north land" for tests/parity.py.
##   godot --headless --path godot -s tests/dump.gd -- world.json

func _init() -> void:
	var world := HexWorld.new()
	world.path = OS.get_cmdline_user_args()[0]
	var started := Time.get_ticks_msec()
	world.reload()
	print("LOADED in %d ms" % (Time.get_ticks_msec() - started))
	for i in world.planet.levels:
		var expected := Planet.count_at(world.planet.radius, i + 1)
		if world.planet.addresses[i].size() != expected: print("WRONG: %d hexes, not %d" % [world.planet.addresses[i].size(), expected])
		for number in world.planet.addresses[i].size():
			var spot := world.planet.positions[i][number]
			if world.planet.at(i + 1, spot) != Vector2i(number, i + 1): print("WRONG: hex %s isn't at its own position" % world.planet.addresses[i][number])
			print("HEX %s %.3f %.3f %s" % [world.planet.addresses[i][number], spot.x, spot.y, HexWorld.LANDS[world.lands[i][number]]])
	quit()
