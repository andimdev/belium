extends SceneTree
## Pokémon seguidor en el mapa real (Pueblo Arena), con ventana:
##   GODOT --path . -s res://Tools/Pokemon/test_follower_map.gd [-- --boxes] [--scan] [--uid <uid>] [--hour 22] [--save <carpeta>] [--out <carpeta>]
## Hace caminar al jugador hacia el paso estrecho entre el laboratorio y el Centro Pokémon, lo hace volver y guarda
## capturas en Tools/Pokemon/_shots/follower_map/. --boxes dibuja las colisiones y la caja del Pokémon (verde cabe, rojo
## no). --scan cuenta en cuántas casillas del pueblo cabe cada Pokémon del equipo. --hour fija la hora
## del cielo (luces del mapa y de los Pokémon). --save usa la partida de otra carpeta (user://…). No guarda la partida.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
var OUT := "res://Tools/Pokemon/_shots/follower_map"
var _player: Node3D
var _follower: Node3D
var _shots := 0
var _tag := "normal"
var _overlap := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if "--boxes" in args:
		debug_collisions_hint = true
		_tag = "cajas"
	_run.call_deferred(args)
	create_timer(240.0).timeout.connect(func():
		print("Mapa: tiempo agotado")
		quit(2))


func _run(args: PackedStringArray) -> void:
	if "--out" in args:
		OUT = args[args.find("--out") + 1]
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
	var partida := root.get_node(^"Partida")
	if "--save" in args:
		partida.call(&"SetSaveDirectory", args[args.find("--save") + 1])
		partida.call(&"LoadOrCreate")
	var original := str(partida.call(&"GetFollower"))
	var uid := original	# sin --uid, el seguidor de la partida
	if "--uid" in args:
		uid = args[args.find("--uid") + 1]
	partida.call(&"SetFollower", uid)
	change_scene_to_file(MAP)
	await process_frame
	await process_frame
	for i in 600:
		_player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
		if _player != null:
			break
		await process_frame
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	if "--hour" in args:
		var clock := current_scene.get_node(^"Sky/TimeOfDay") as TimeOfDay
		clock.system_sync = false
		clock.game_time_enabled = false
		clock.current_time = float(args[args.find("--hour") + 1])
		_tag += "_h" + args[args.find("--hour") + 1]
	print("jugador en ", _player.global_position, " casilla ", _player.get(&"CellSize"))
	_teleport(Vector2(62.0, 73.7))
	await create_timer(6.0).timeout
	if not await _wait_out():
		print("  no salió de la Poké Ball (esperando sitio: %s)" % _follower.get(&"IsWaitingForSpace"))
	if "--nobox" in args:
		_follower.get_node(^"BodyBox/Shape").set(&"disabled", true)
		(_follower.get_node(^"BodyBox/Shape") as CollisionShape3D).shape = null
	print("caja ", _follower.get(&"BodyBoxSize"), "  reposo ", _follower.get(&"RestCellsBehind"))
	if "--scan" in args:
		await _scan(partida)
		partida.call(&"SetFollower", uid)
		await create_timer(4.0).timeout
		await _wait_out()
	await _shot("0_inicio")

	# Hacia el paso estrecho (arriba en pantalla) hasta donde llegue el jugador.
	await _walk(&"move_up", 3.6, "1_entra")
	await create_timer(1.6).timeout
	await _shot("2_dentro")
	# Vuelve y sigue hacia la derecha por la plaza.
	await _walk(&"move_down", 3.0, "3_vuelve")
	Input.action_press(&"run")
	await _walk(&"move_right", 2.4, "4_corre")
	Input.action_release(&"run")
	await create_timer(1.5).timeout
	await _shot("5_final")
	print("fotogramas dentro de algo: ", _overlap)
	partida.call(&"SetFollower", original)
	quit(0)


func _teleport(xz: Vector2) -> void:
	# A casillas enteras de donde está, para no salirse de la cuadrícula.
	var p := _player.global_position
	p.x += roundf(xz.x - p.x)
	p.z += roundf(xz.y - p.z)
	_player.global_position = _player.call(&"GroundPosition", p, true)
	_player.call(&"ResetVisualInterpolation")
	_player.call(&"SetFacing", &"up")


func _wait_out() -> bool:
	for i in 900:
		if bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")) and not bool(_follower.get(&"IsRecalling")):
			return true
		await process_frame
	return false


func _state() -> String:
	var s := ""
	for key in [&"IsHeldByCollision", &"IsRecalling", &"IsStoredForSpace", &"IsSummoning"]:
		if bool(_follower.get(key)):
			s += " " + str(key).trim_prefix("Is")
	return s


func _walk(action: StringName, seconds: float, shot: String) -> void:
	Input.action_press(action)
	var begin := Time.get_ticks_msec()
	var next := 0.0
	var n := 0
	var before := ""
	while Time.get_ticks_msec() - begin < int(seconds * 1000.0):
		await process_frame
		var t := (Time.get_ticks_msec() - begin) / 1000.0
		if not bool(_follower.get(&"IsStoredForSpace")) and bool(_follower.get(&"IsActive")) and not bool(_follower.call(&"IsBodyClearNow")):
			_overlap += 1
		var state := _state()
		if state != before:
			before = state
			print("  %s %.2f s jugador (%.1f, %.1f) Pokémon (%.1f, %.1f)%s" % [shot, t, _player.global_position.x,
				_player.global_position.z, _follower.global_position.x, _follower.global_position.z, state])
		if t >= next:
			next += 0.6
			await _shot("%s_%d" % [shot, n])
			n += 1
	Input.action_release(action)


func _shot(shot: String) -> void:
	if DisplayServer.get_name() == "headless":
		return
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/%s_%s.png" % [OUT, _tag, shot])


## Casillas a las que llega el jugador en Pueblo Arena y en cuántos pasos entre ellas cabe cada Pokémon.
func _scan(partida: Node) -> void:
	var space := _player.get_world_3d().direct_space_state
	var start := _player.global_position
	var cells := {Vector2i.ZERO: start}
	var steps := []
	var queue := [Vector2i.ZERO]
	while not queue.is_empty():
		var c: Vector2i = queue.pop_back()
		for d in [Vector2i(1, 0), Vector2i(-1, 0), Vector2i(0, 1), Vector2i(0, -1)]:
			var n: Vector2i = c + d
			var at := start + Vector3(n.x, 0, n.y)
			if at.x < 50.0 or at.x > 76.0 or at.z < 55.0 or at.z > 101.0:
				continue
			at = _player.call(&"GroundPosition", at, true)
			if not at.is_finite() or not bool(_player.call(&"CanTraverseStep", cells[c], at)):
				continue
			steps.append([cells[c], at])
			if not cells.has(n):
				cells[n] = at
				queue.append(n)
	print("casillas: %d, pasos: %d" % [cells.size(), steps.size()])
	for member in partida.call(&"GetPartySummary"):
		var uid := str((member as Dictionary)["uid"])
		partida.call(&"SetFollower", uid)
		await create_timer(1.6).timeout
		for i in 1200:
			if bool(_follower.get(&"IsActive")) or bool(_follower.get(&"IsWaitingForSpace")):
				break
			await process_frame
		var node := _follower.get_node(^"BodyBox/Shape") as CollisionShape3D
		var line := "  %s caja (%.2f, %.2f, %.2f)" % [uid, node.shape.size.x, node.shape.size.y, node.shape.size.z]
		for scale in [1.0, 0.85, 0.7]:
			var shape := BoxShape3D.new()
			shape.size = Vector3(node.shape.size.x * scale, node.shape.size.y, node.shape.size.z * scale)
			var query := PhysicsShapeQueryParameters3D.new()
			query.shape = shape
			query.collision_mask = _player.collision_mask
			query.exclude = [_player.get_rid()]
			var fits := 0
			for step in steps:
				var dir: Vector3 = step[1] - step[0]
				var basis := Basis(Vector3.UP, atan2(dir.x, dir.z))
				query.transform = Transform3D(basis, step[1] + basis * node.position)
				var blocked := false
				for hit in space.intersect_shape(query, 16):
					var body := hit.get("collider") as Node
					if body != null and not body.is_class("Terrain3D") and not body.is_in_group("elevated_ground_3d") \
							and not body.get_parent().is_in_group("elevated_ground_3d"):
						blocked = true
				if not blocked:
					fits += 1
			line += "  ×%.2f: %d %%" % [scale, roundi(100.0 * fits / maxi(steps.size(), 1))]
		print(line)
