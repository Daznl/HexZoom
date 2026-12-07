extends SceneTree
## Prints every hex as "HEX address latitude longitude land" for tests/parity.py.
##   godot --headless --path godot -s tests/dump.gd -- world.json

func _init() -> void:
	var world := HexWorld.new()
	world.path = OS.get_cmdline_user_args()[0]
	var started := Time.get_ticks_msec()
	world.reload()
	print("LOADED in %d ms" % (Time.get_ticks_msec() - started))
	for i in world.globe.levels:
		var expected := Globe.count_at(world.globe.size, i + 1)
		if world.globe.addresses[i].size() != expected: print("WRONG: %d hexes, not %d" % [world.globe.addresses[i].size(), expected])
		for number in world.globe.addresses[i].size():
			var spot := world.globe.positions[i][number]
			if world.globe.at(i + 1, spot) != Vector2i(number, i + 1): print("WRONG: hex %s isn't at its own position" % world.globe.addresses[i][number])
			print("HEX %s %.3f %.3f %s" % [world.globe.addresses[i][number], rad_to_deg(asin(clampf(spot.y, -1, 1))), rad_to_deg(atan2(spot.x, spot.z)), HexWorld.LANDS[world.lands[i][number]]])
	quit()
