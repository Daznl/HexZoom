extends SceneTree
## Prints every hex as "HEX address east north land" for tests/parity.py.
##   godot --headless --path godot -s tests/dump.gd -- world.json [deepest level]

func _init() -> void:
	var arguments := OS.get_cmdline_user_args()
	var world := HexWorld.new()
	world.path = arguments[0]
	var started := Time.get_ticks_msec()
	world.reload()
	print("LOADED in %d ms" % (Time.get_ticks_msec() - started))
	var deepest := world.planet.levels if arguments.size() < 2 else mini(int(arguments[1]), world.planet.levels)
	var lines := PackedStringArray()
	for level in range(1, deepest + 1):
		for number in world.planet.count(level):
			var hex := Vector2i(number, level)
			var spot := world.planet.position_of(hex)
			var address := world.planet.address_of(hex)
			if world.planet.find(address) != hex: print("WRONG: %s doesn't find hex %d" % [address, number])
			if number % 97 == 0 and world.planet.at(level, spot) != hex: print("WRONG: hex %s isn't at its own position" % address)
			lines.append("HEX %s %.3f %.3f %s" % [address, spot.x, spot.y, HexWorld.LANDS[world.lands[level - 1][number]]])
	print("\n".join(lines))
	quit()
