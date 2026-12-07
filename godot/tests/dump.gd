extends SceneTree
## Prints every level 4 hex as "q r land" for tests/parity.py.
##   godot --headless --path godot -s tests/dump.gd -- world.json

func _init() -> void:
	var world := HexWorld.new()
	world.path = OS.get_cmdline_user_args()[0]
	world.reload()
	var level := world.levels
	var reach := world.half[level - 1]
	var width := 2 * reach + 1
	for i in world.lands[level - 1].size():
		var land := world.lands[level - 1][i]
		@warning_ignore("integer_division")
		if land != HexWorld.NOTHING: print("HEX %d %d %s" % [i % width - reach, i / width - reach, HexWorld.LANDS[land]])
	quit()
