extends SceneTree
## Prueba del menú flotante del submenú Pokémon (Source/UI/Pokemon/PartyActionMenu.cs y PokemonPartyScreen.cs):
##   GODOT --headless --path . -s res://Tools/Pokemon/test_party_menu.gd
##   GODOT --path . -s res://Tools/Pokemon/test_party_menu.gd -- --shots   (con ventana; capturas en Tools/Pokemon/_shots)
## Parte de la partida real en memoria pero guarda en user://_test_party_menu (se borra al final): la partida del
## jugador no se toca. Necesita al menos 2 Pokémon en el equipo.

const SCENE := "res://Scenes/GUI/sub_menu_pokemon.tscn"
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const TEST_DIR := "user://_test_party_menu"
const SHOTS := "res://Tools/Pokemon/_shots"
var _ok := 0
var _fail := 0
var _shots := false
var _closed := false


func _initialize() -> void:
	_shots = "--shots" in OS.get_cmdline_user_args()
	_run.call_deferred()
	create_timer(150.0).timeout.connect(func():
		print("Menú flotante: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func _shot(file_name: String) -> void:
	if not _shots or DisplayServer.get_name() == "headless":
		return
	await RenderingServer.frame_post_draw
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	root.get_texture().get_image().save_png("%s/%s.png" % [SHOTS, file_name])
	print("  captura ", file_name)


func _key(code: Key) -> void:
	for pressed in [true, false]:
		var ev := InputEventKey.new()
		ev.keycode = code
		ev.physical_keycode = code
		ev.pressed = pressed
		root.push_input(ev)
		await process_frame


func _saved_json() -> Dictionary:
	var path := TEST_DIR + "/partida.json"
	if not FileAccess.file_exists(path):
		return {}
	var data = JSON.parse_string(FileAccess.get_file_as_string(path))
	return data if data is Dictionary else {}


func _saved_uids() -> Array:
	var uids := []
	for p in _saved_json().get("character", {}).get("party", []):
		uids.append(str(p.get("uid", "")))
	return uids


func _run() -> void:
	if _shots:
		root.size = Vector2i(1280, 720)
	var partida := root.get_node_or_null(^"Partida")
	var locks := root.get_node_or_null(^"ControlJugador")
	_check(partida != null and locks != null, "autoloads Partida y ControlJugador")
	if partida == null or locks == null:
		_finish()
		return
	var original_follower := str(partida.call(&"GetFollower"))
	var party: Array = partida.call(&"GetPartySummary")
	_check(party.size() >= 2, "la partida tiene al menos 2 Pokémon (%d)" % party.size())
	if party.size() < 2:
		_finish()
		return
	var uid0 := str(party[0]["uid"])
	var uid1 := str(party[1]["uid"])
	# Desde aquí todo lo que se guarde va a la carpeta de prueba.
	partida.call(&"SetSaveDirectory", TEST_DIR)
	print("Equipo: ", uid0, ", ", uid1, "… seguidor «", original_follower, "»; guarda en ", partida.call(&"GetSaveDirectory"))

	# Jugador con su seguidor, para comprobar que el cambio espera a que se desbloqueen los controles.
	var world := Node3D.new()
	root.add_child(world)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	world.add_child(player)
	var follower := player.get_node_or_null(^"PokemonFollower") as Node3D
	for i in 900:
		if bool(follower.get(&"IsActive")) and not bool(follower.get(&"IsSummoning")) and bool((follower.get(&"View") as Node3D).visible):
			break
		await process_frame
	_check(str(follower.get(&"FollowerUid")) == original_follower, "el seguidor del mapa es el de la partida")

	var screen := (load(SCENE) as PackedScene).instantiate() as Control
	screen.visible = false
	root.add_child(screen)
	screen.connect(&"CloseRequested", func(): _closed = true)
	await process_frame
	locks.call(&"SetLocked", &"menu", true)	# como UIRoot con el menú abierto
	screen.call(&"Open")
	await _wait(0.6)

	# 1) Abrir con F sobre el primero: a la derecha de la tarjeta, alineado con su borde de arriba.
	await _key(KEY_F)
	_check(bool(screen.get(&"IsMenuOpen")), "F abre el menú flotante")
	await _wait(0.3)
	var menu_rect: Rect2 = screen.call(&"GetMenuRect")
	var card_rect: Rect2 = screen.call(&"GetCardRect", 0)
	_check(menu_rect.position.x > card_rect.end.x, "tarjeta 1: el menú sale a la derecha")
	_check(absf(menu_rect.position.y - card_rect.position.y) < 1.0, "alineado con el borde de arriba de la tarjeta")
	_check(bool(screen.call(&"IsMenuOptionEnabled", "move")), "Mover activo con 2 o más Pokémon")
	var follow0 := bool(screen.call(&"IsMenuOptionEnabled", "follow"))
	_check(follow0 == (uid0 != original_follower), "Seguir desactivado si ya es el seguidor")
	await _shot("menu_01_izquierda")
	# Opciones sin función todavía: no cierran el menú ni cambian nada.
	_check(screen.call(&"GetMenuOptions") == ["data", "move", "rename", "item", "follow", "exit"], "Cambiar nombre va debajo de Mover")
	for id: String in ["data", "rename", "item"]:
		screen.call(&"ChooseMenuOption", id)
		_check(bool(screen.get(&"IsMenuOpen")) and _saved_json().is_empty(), "%s aún no hace nada" % id)
	# Con el menú abierto no se elige otra tarjeta.
	await _key(KEY_DOWN)
	_check(int(screen.call(&"GetSelectedSlot")) == 0, "con el menú abierto ↓ no cambia de tarjeta")
	await _key(KEY_Z)
	_check(not bool(screen.get(&"IsMenuOpen")) and not _closed, "Z cierra solo el menú flotante")
	await _key(KEY_ENTER)
	_check(bool(screen.get(&"IsMenuOpen")), "Enter también lo abre")
	await _key(KEY_ESCAPE)
	_check(not bool(screen.get(&"IsMenuOpen")) and not _closed, "Esc cierra solo el menú flotante")
	screen.call(&"OpenMenuForSlot", 0)
	screen.call(&"ChooseMenuOption", "exit")
	_check(not bool(screen.get(&"IsMenuOpen")), "Salir lo cierra")

	# 2) Mover el 1 al 2 (y se guarda).
	screen.call(&"OpenMenuForSlot", 0)
	screen.call(&"ChooseMenuOption", "move")
	_check(bool(screen.get(&"IsMoving")) and not bool(screen.get(&"IsMenuOpen")), "Mover marca la tarjeta")
	await _key(KEY_DOWN)
	await _wait(0.4)
	await _shot("menu_02_moviendo")
	await _key(KEY_F)
	var shown: Array = screen.call(&"GetShownUids")
	_check(not bool(screen.get(&"IsMoving")), "F suelta la tarjeta")
	_check(shown[0] == uid1 and shown[1] == uid0, "las tarjetas se intercambian (%s)" % [shown])
	var saved := _saved_uids()
	_check(saved.size() >= 2 and saved[0] == uid1 and saved[1] == uid0, "el orden se guarda en el .json (%s)" % [saved])
	_check(FileAccess.file_exists(TEST_DIR + "/partida.dat"), "y en el .dat")
	_check(int(screen.call(&"GetSelectedSlot")) == 1, "queda elegido en su nuevo puesto")
	# Solo puestos ocupados: con 2 Pokémon, ↓ desde el 2 vuelve al 1.
	screen.call(&"OpenMenuForSlot", 1)
	screen.call(&"ChooseMenuOption", "move")
	await _key(KEY_DOWN)
	_check(int(screen.call(&"GetSelectedSlot")) == (2 if party.size() > 2 else 0), "los puestos vacíos no cuentan")
	await _key(KEY_ESCAPE)
	_check(not bool(screen.get(&"IsMoving")) and not _closed, "Esc cancela el movimiento")
	# Devolverlo a su sitio.
	screen.call(&"OpenMenuForSlot", 1)
	screen.call(&"ChooseMenuOption", "move")
	await _key(KEY_UP)
	await _key(KEY_ENTER)
	shown = screen.call(&"GetShownUids")
	_check(shown[0] == uid0 and shown[1] == uid1, "y vuelve a su puesto")

	# 3) Seguir: el otro pasa a ser seguidor; en el mapa no cambia hasta desbloquear los controles.
	var other_slot := 1 if uid0 == original_follower else 0
	var other_uid := uid1 if other_slot == 1 else uid0
	screen.call(&"OpenMenuForSlot", other_slot)
	_check(bool(screen.call(&"IsMenuOptionEnabled", "follow")), "Seguir activo para otro Pokémon")
	screen.call(&"ChooseMenuOption", "follow")
	_check(str(partida.call(&"GetFollower")) == other_uid, "Seguir cambia el seguidor")
	_check(str(_saved_json().get("character", {}).get("follower", "")) == other_uid, "y se guarda")
	await _wait(0.8)
	await _shot("menu_03_seguir")
	_check(str(follower.get(&"FollowerUid")) == original_follower, "con los controles bloqueados el mapa no cambia")
	screen.call(&"Close")
	locks.call(&"SetLocked", &"menu", false)
	var summoned := false
	for i in 900:
		await process_frame
		if str(follower.get(&"FollowerUid")) == other_uid and bool(follower.get(&"IsSummoning")):
			summoned = true
			break
	_check(summoned, "al desbloquear sale el nuevo con la Poké Ball")

	# 4) Menú de una tarjeta de la derecha (vista previa con 6 huecos, sin guardar).
	screen.call(&"Open")
	await _wait(0.4)
	screen.call(&"PreviewHpStates")
	await _wait(0.5)
	screen.call(&"OpenMenuForSlot", 4)
	await _wait(0.3)
	menu_rect = screen.call(&"GetMenuRect")
	card_rect = screen.call(&"GetCardRect", 4)
	_check(menu_rect.end.x < card_rect.position.x, "tarjeta 5: el menú sale a la izquierda")
	_check(absf(menu_rect.position.y - card_rect.position.y) < 1.0, "y alineado con su borde de arriba")
	await _shot("menu_04_derecha")
	screen.call(&"Close")

	partida.call(&"SetFollower", original_follower)
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	world.queue_free()
	screen.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	print("Menú flotante: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
