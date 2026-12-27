extends "res://Tools/Boxes/test_box_move.gd"
## Mover en las cajas con el mapa principal cargado: seguidor, tarjeta del personaje, menús y recarga de la partida.
##   GODOT --path . -s res://Tools/Boxes/test_box_move_map.gd -- --part a|b [--shots]
## Parte a: equipo sano. Parte b: por delante del primero que puede seguir hay un huevo, un debilitado y un Pokémon que no
## sigue (follow: false). Trabaja en user://BoxTest con una copia; con ventana guarda capturas en Tools/Boxes/_shots/.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"

var _part := "a"
var _follower: Node3D
var _screen_of_map: CanvasLayer


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if "--part" in args:
		_part = args[args.find("--part") + 1]
	partida = root.get_node(^"Partida")
	_use_copy(partida)
	_build_save(6)
	_edit_party()
	await _load_map()
	if _part == "a":
		await _part_a()
	else:
		await _part_b()
	_watching = false
	if _shots:
		print("Fotogramas revisados: %d, con el mapa a la vista: %d" % [_frames_watched, _map_frames])
		_check(_frames_watched > 0 and _map_frames == 0, "nunca se ve el mapa entre los menús")
	await _check_reload()
	_finish()


## Parte a: todos sanos. Parte b: seguidor, huevo, debilitado, uno que no sigue (Wailord) y dos sanos.
func _edit_party() -> void:
	var path := TEST_DIR + "/partida.json"
	var file: Dictionary = _whole(JSON.parse_string(FileAccess.get_file_as_string(path)))
	var party: Array = file.character.party
	for p: Dictionary in party:
		p.is_egg = false
		p.hp = 20
	if _part == "b":
		party[1].is_egg = true
		party[2].hp = 0
		if _has_wailord():
			party[3].species = "pm0321"
			party[3].form = 0
		else:
			party[3].hp = 0
	file.character.location.zone_id = "sandgem_town"
	var out := FileAccess.open(path, FileAccess.WRITE)
	out.store_string(JSON.stringify(file))
	out.close()
	_check(str(partida.call(&"ConvertJsonToDat", path, TEST_DIR + "/partida.dat")).is_empty(), "se prepara el equipo")
	_check(str(partida.call(&"LoadOrCreate")) == "loaded", "y se carga")


## Hoy ninguna especie tiene follow: false; Wailord lo tendrá. Sin su json, ese puesto es otro debilitado.
func _has_wailord() -> bool:
	return FileAccess.file_exists("res://Resources/Pokemon/species/pm0321.json")


func _load_map() -> void:
	change_scene_to_file(MAP)
	var player: Node3D
	for i in 1200:
		await process_frame
		player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
		if player != null and current_scene != null and current_scene.has_node(^"UIRoot"):
			break
	_ui = current_scene.get_node(^"UIRoot")
	_menu = _ui.get_node(^"Interface/Menu")
	_follower = player.get_node(^"PokemonFollower")
	await create_timer(3.0).timeout
	# En la plaza del Pueblo Arena, con sitio para cualquiera.
	var p := player.global_position
	p.x += roundf(62.0 - p.x)
	p.z += roundf(73.7 - p.z)
	player.global_position = player.call(&"GroundPosition", p, true)
	player.call(&"ResetVisualInterpolation")
	await create_timer(3.0).timeout
	await _wait_follower(str(_saved().follower), false)


## Espera a que siga ese Pokémon. Devuelve si el anterior volvió a su Poké Ball y si alguna vez se vio a otro.
func _wait_follower(uid: String, expect_recall: bool) -> void:
	var recalled := false
	var out := false
	for i in 1800:
		await process_frame
		recalled = recalled or bool(_follower.get(&"IsRecalling"))
		out = str(_follower.get(&"FollowerUid")) == uid and bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")) \
			and not bool(_follower.get(&"IsRecalling")) and bool((_follower.get(&"View") as Node3D).visible)
		if out:
			break
	_check(out, "sigue %s y se ve" % uid)
	_check(recalled == expect_recall, "el de antes %s a su Poké Ball" % ("vuelve" if expect_recall else "no tiene que volver"))
	_check(get_nodes_in_group(&"pokemon_follower").size() == 1, "solo hay un seguidor en el mapa")


## Un verde detrás de los menús tapa el mapa: si se ve, los menús lo habrían dejado ver.
func _open_boxes() -> void:
	_ui.call(&"_open_menu")
	await _frames(4)
	if _shots:
		_screen_of_map = CanvasLayer.new()
		_screen_of_map.layer = 99
		var ground := ColorRect.new()
		ground.color = MAP_COLOR
		ground.set_anchors_preset(Control.PRESET_FULL_RECT)
		_screen_of_map.add_child(ground)
		root.add_child(_screen_of_map)
		if not RenderingServer.frame_post_draw.is_connected(_watch_frame):
			RenderingServer.frame_post_draw.connect(_watch_frame)
		await _frames(2)
		_watching = true
	await _key(KEY_E)
	screen = _screen()
	await _frames(4)


## Cierra las cajas, abre el submenú Pokémon y las cajas otra vez, y vuelve al mapa.
func _back_to_map(shot: String) -> void:
	var expected := _saved_party()
	await _key(KEY_Z)
	_check(_screen() == null and _menu.visible, "Z vuelve al menú")
	await _frames(3)
	await _shot(shot + "_menu")
	_ui.call(&"_on_menu_option_activated", &"pokemon")
	await _frames(6)
	var party: Control = _ui.get(&"_party_screen")
	_check(party != null and Array(party.call(&"GetShownUids")) == expected, "el submenú Pokémon enseña el equipo nuevo")
	await create_timer(1.0).timeout
	await _shot(shot + "_submenu_pokemon")
	await _key(KEY_Z)
	await _frames(3)
	await _key(KEY_E)
	screen = _screen()
	await _frames(4)
	_check(range(expected.size()).map(_party_uid) == expected, "y las cajas, al reabrirlas")
	await _key(KEY_Z)
	await _frames(3)
	_watching = false
	if _screen_of_map != null:
		_screen_of_map.free()
	_ui.call(&"_close_menu")
	await create_timer(0.6).timeout
	var card: Control = _ui.get_node(^"Interface/CharacterCard")
	var names: Array = Array(card.call(&"GetBallNames"))
	var wanted: Array = (_saved().party as Array).map(func(p: Dictionary) -> String:
		return str(p.nickname) if not str(p.nickname).is_empty() else _species_name(p, int(p.form)))
	_check(card.visible and names == wanted, "la tarjeta del personaje tiene el equipo nuevo, en orden: %s" % [names])


func _saved_party() -> Array:
	return (_saved().party as Array).map(func(p: Dictionary) -> String: return p.uid)


func _part_a() -> void:
	var before := _saved_party()
	await _shot("40_mapa_antes")
	# Seguidor a la caja.
	await _open_boxes()
	await _pick(_card_center(0))
	await _press(_slot_center(screen, 2))
	_check(str(_follower.get(&"FollowerUid")) == before[0], "con el menú abierto el mapa no cambia")
	await _back_to_map("41")
	_check(_saved_party() == before.slice(1), "el equipo guardado queda sin huecos")
	await _wait_follower(before[1], true)
	await _shot("42_mapa_seguidor_nuevo")
	# Reordenar no lo cambia.
	await _open_boxes()
	await _pick(_card_center(0))
	await _press(_card_center(3))
	await _key(KEY_Z)
	await _back_to_map("43")
	_check(_saved_party()[3] == before[1] and str(_saved().follower) == before[1], "reordenar no cambia de seguidor")
	await _wait_follower(before[1], false)
	await _shot("44_mapa_reordenado")
	# Sale y vuelve antes de cerrar: tampoco.
	await _open_boxes()
	await _pick(_card_center(3))
	await _press(_slot_center(screen, 5))
	_check(str(_saved().follower) != before[1], "al salir hay otro en la partida")
	await _pick(_slot_center(screen, 5))
	await _press(_card_center(5))
	await _back_to_map("45")
	_check(str(_saved().follower) == before[1], "si vuelve antes de cerrar, sigue él")
	await _wait_follower(before[1], false)


func _part_b() -> void:
	var before := _saved_party()
	await _open_boxes()
	await _pick(_card_center(0))
	await _press(_slot_center(screen, 2))
	await _back_to_map("46")
	_check(str(_saved().follower) == before[4], "huevo, debilitado y follow: false no siguen; pasa al siguiente que puede")
	await _wait_follower(before[4], true)
	await _shot("47_mapa_siguiente_que_puede")


## Volver a cargar la partida y el mapa: todo igual.
func _check_reload() -> void:
	var saved := JSON.stringify(_saved().party) + JSON.stringify(_saved().boxes) + str(_saved().follower)
	var follower := str(_saved().follower)
	_check(str(partida.call(&"LoadOrCreate")) == "loaded", "la partida se vuelve a cargar")
	partida.call(&"ConvertDatToJson", TEST_DIR + "/partida.dat", TEST_DIR + "/partida.json")
	_check(JSON.stringify(_saved().party) + JSON.stringify(_saved().boxes) + str(_saved().follower) == saved, "con el mismo equipo, cajas y seguidor")
	_check(_every_uid(_saved()) == _all_uids, "y sin perder a nadie")
	await _load_map()
	_check(str(_follower.get(&"FollowerUid")) == follower, "y en el mapa sigue el mismo")
