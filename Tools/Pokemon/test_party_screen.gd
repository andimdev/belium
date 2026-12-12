extends SceneTree
## Prueba del submenú Pokémon (Scenes/GUI/pokemon_party_screen.tscn, Source/UI/Pokemon/).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_party_screen.gd
##   GODOT --path . -s res://Tools/Pokemon/test_party_screen.gd -- --shots   (con ventana, guarda capturas en
##   res://Tools/Pokemon/_shots/; borrarlas después)
## Lee la partida real (autoload Partida) sin escribir nada. Los PS de prueba solo existen en pantalla.

const SCENE := "res://Scenes/GUI/pokemon_party_screen.tscn"
const SHOTS := "res://Tools/Pokemon/_shots"
var _ok := 0
var _fail := 0
var _shots := false
var _closed := false


func _initialize() -> void:
	_shots = "--shots" in OS.get_cmdline_user_args()
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Submenú Pokémon: tiempo agotado (la prueba no terminó)")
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
	var img := root.get_texture().get_image()
	img.save_png("%s/%s.png" % [SHOTS, file_name])
	print("  captura ", file_name)


func _key(code: Key) -> void:
	for pressed in [true, false]:
		var ev := InputEventKey.new()
		ev.keycode = code
		ev.physical_keycode = code
		ev.pressed = pressed
		root.push_input(ev)
		await process_frame


func _run() -> void:
	if _shots:
		root.size = Vector2i(1280, 720)
	var ui_root_script := load("res://Scripts/ui_root.gd") as GDScript
	_check(ui_root_script != null and ui_root_script.can_instantiate(), "ui_root.gd compila")

	var partida := root.get_node_or_null(^"Partida")
	_check(partida != null, "autoload Partida")
	var party: Array = partida.call(&"GetPartySummary") if partida else []
	var follower := str(partida.call(&"GetFollower")) if partida else ""
	print("Equipo: ", party.size(), " Pokémon, seguidor «", follower, "»")
	_check(not party.is_empty(), "la partida tiene equipo")
	_check(not follower.is_empty(), "la partida tiene seguidor (follower)")

	var scene := load(SCENE) as PackedScene
	_check(scene != null, "carga la escena")
	if scene == null:
		_finish()
		return
	var screen := scene.instantiate() as Control
	screen.visible = false
	root.add_child(screen)
	screen.connect(&"CloseRequested", func(): _closed = true)
	await process_frame
	_check(screen.get_node_or_null(^"Background") != null, "fondo del menú (Background)")

	screen.call(&"Open")
	_check(screen.visible, "Open() lo muestra")
	_check(int(screen.call(&"GetShownCount")) == mini(party.size(), 6), "muestra todo el equipo")
	_check(int(screen.call(&"GetSelectedSlot")) == (0 if party.size() > 0 else -1), "elige el primero")

	var stage: Control = screen.call(&"GetStage")
	var view: Node3D = stage.get(&"View")
	for i in 600:
		if view.get(&"Model") != null:
			break
		await process_frame
	_check(view.get(&"Model") != null, "modelo 3D cargado")
	_check(str(view.get(&"CurrentAction")) == "wait", "en reposo (wait)")
	await _wait(1.0)
	await _shot("01_equipo")

	# Giro con →
	var turntable := view.get_parent() as Node3D
	var yaw_before := turntable.rotation_degrees.y
	Input.action_press(&"ui_right")
	await _wait(0.5)
	Input.action_release(&"ui_right")
	await _wait(0.3)
	_check(absf(turntable.rotation_degrees.y - yaw_before) > 20.0, "→ gira el modelo")

	# Rugido
	stage.call(&"Roar")
	await process_frame
	_check(str(view.get(&"CurrentAction")) == "roar", "clic = rugido")
	await _wait(0.7)
	await _shot("02_rugido")
	for i in 900:
		if str(view.get(&"CurrentAction")) == "wait":
			break
		await process_frame
	_check(str(view.get(&"CurrentAction")) == "wait", "tras el rugido vuelve a wait")

	# Tramos de PS (solo en pantalla)
	screen.call(&"PreviewHpStates")
	_check(int(screen.call(&"GetShownCount")) == 6, "vista previa con 6 huecos")
	await _wait(1.2)
	await _shot("03_ps")
	await _key(KEY_DOWN)
	_check(int(screen.call(&"GetSelectedSlot")) == 1, "↓ baja al hueco 2")
	await _key(KEY_UP)
	await _key(KEY_UP)
	_check(int(screen.call(&"GetSelectedSlot")) == 5, "↑ desde el 1 da la vuelta al 6")
	await _wait(0.8)
	await _shot("04_debilitado")

	# Volver
	await _key(KEY_ESCAPE)
	_check(_closed, "Esc pide volver al menú")
	_closed = false
	await _key(KEY_Z)
	_check(_closed, "Z pide volver al menú")
	_check(int(screen.get(&"PinnedModelCount")) >= 1, "abierto retiene los modelos del equipo (%d)" % int(screen.get(&"PinnedModelCount")))
	screen.call(&"Close")
	_check(not screen.visible, "Close() lo oculta")
	_check(int(screen.get(&"PinnedModelCount")) == 0, "Close() suelta los modelos")

	# UIRoot lo borra al cerrar: no debe quedar nada vivo (modelo ni SubViewport).
	var viewport := stage.get_child(0) if stage.get_child_count() > 0 else null
	screen.queue_free()
	await process_frame
	await process_frame
	_check(not is_instance_valid(view), "al borrarlo se libera el modelo 3D")
	_check(viewport == null or not is_instance_valid(viewport), "y su SubViewport")
	var ui_src := FileAccess.get_file_as_string("res://Scripts/ui_root.gd")
	_check(ui_src.contains("_party_screen.queue_free()"), "UIRoot borra el submenú al cerrarlo")
	_finish()


func _finish() -> void:
	print("Submenú Pokémon: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
