extends SceneTree
## El sprite del jugador se ve igual con el shader actual que con otro de referencia, con las luces del mapa (con ventana):
##   GODOT --path . -s res://Tools/Characters/test_sprite_light_match.gd -- --old <ruta del shader de referencia>
## Con la luz del Pokémon apagada compara de día, al atardecer y de noche bajo varias luces del mapa. No guarda la partida.
## Capturas en Tools/Pokemon/_shots/sprite_match/ (arriba referencia, abajo actual).

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const OUT := "res://Tools/Pokemon/_shots/sprite_match"
var _player: Node3D
var _fail := 0


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())
	create_timer(75.0).timeout.connect(func():
		print("Sprite: tiempo agotado")
		quit(2))


func _run(args: PackedStringArray) -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
	change_scene_to_file(MAP)
	while _player == null:
		await process_frame
		_player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
	var clock := current_scene.get_node(^"Sky/TimeOfDay") as TimeOfDay
	clock.system_sync = false
	clock.game_time_enabled = false
	var sprite := _player.find_children("*", "AnimatedSprite3D", true, false)[0] as AnimatedSprite3D
	var material := sprite.material_override as ShaderMaterial
	var current := material.shader
	var reference := Shader.new()
	reference.code = FileAccess.get_file_as_string(args[args.find("--old") + 1])
	var start := _player.global_position
	for hour in [12.0, 17.8, 22.0]:
		clock.current_time = hour
		await create_timer(3.0).timeout
		var places: Array[Vector3] = [start]
		var names := ["inicio"]
		if hour == 22.0:
			for n in root.find_children("*", "Light3D", true, false):
				var light := n as Light3D
				if light is DirectionalLight3D or not light.is_visible_in_tree() or _player.is_ancestor_of(light):
					continue
				if light.global_position.distance_to(start) > 60.0 or light.light_energy <= 0.01 or str(light.get_path()).contains("irefl"):
					continue
				var far := true
				for p in places:
					far = far and p.distance_to(light.global_position) > 7.0
				if far and places.size() < 7:
					places.append(light.global_position + Vector3(-0.8, 0, 0.4))
					names.append(light.name)
		for i in places.size():
			_player.global_position = _player.call(&"GroundPosition", places[i], true)
			_player.call(&"ResetVisualInterpolation")
			await create_timer(1.2).timeout
			for n in root.find_children("Omni", "OmniLight3D", true, false):
				if _player.is_ancestor_of(n) or n.get_parent().name.begins_with("Light"):
					n.get_parent().process_mode = Node.PROCESS_MODE_DISABLED
					n.visible = false
			paused = true
			material.shader = reference
			var a := await _photo()
			material.shader = current
			var b := await _photo()
			material.shader = reference
			var c := await _photo()
			material.shader = current
			paused = false
			var change := _difference(a, b)
			var noise := _difference(a, c)
			print("  %4.1f h %-24s cambio máx %d media %.3f | ruido máx %d media %.3f | luz media %.0f" % [hour, names[i], change.x, change.y, noise.x, noise.y, change.z])
			if change.y > noise.y + 0.15:
				_fail += 1
				print("  FALLA: el sprite cambia")
			var sheet := Image.create(a.get_width(), a.get_height() * 2, false, Image.FORMAT_RGB8)
			sheet.blit_rect(a, Rect2i(Vector2i.ZERO, a.get_size()), Vector2i.ZERO)
			sheet.blit_rect(b, Rect2i(Vector2i.ZERO, b.get_size()), Vector2i(0, a.get_height()))
			sheet.save_png("%s/%02d_%s.png" % [OUT, hour, names[i].validate_filename()])
	print("Sprite: %d fallos" % _fail)
	quit(0 if _fail == 0 else 1)


## Recorte de la cabeza y el pecho del jugador.
func _photo() -> Image:
	for i in 4:
		await process_frame
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	image.convert(Image.FORMAT_RGB8)
	var scale := Vector2(image.get_size()) / Vector2(root.get_visible_rect().size)
	var center := Vector2i(root.get_camera_3d().unproject_position(_player.global_position + Vector3.UP * 0.9) * scale)
	return image.get_region(Rect2i(center - Vector2i(24, 30), Vector2i(48, 60)))


## Diferencia máxima y media (0–255) y luminosidad media.
func _difference(a: Image, b: Image) -> Vector3:
	var worst := 0
	var sum := 0.0
	var level := 0.0
	var da := a.get_data()
	var db := b.get_data()
	for i in da.size():
		var d := absi(da[i] - db[i])
		worst = maxi(worst, d)
		sum += d
		level += da[i]
	return Vector3(worst, sum / da.size(), level / da.size())
