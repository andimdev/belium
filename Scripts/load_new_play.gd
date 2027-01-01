extends Control

signal continue_requested(save_data: Dictionary)
signal options_requested
signal new_game_created(save_data: Dictionary)

## Actívalo en el futuro para comenzar la historia sin mostrar este menú cuando
## todavía no exista una partida. Por ahora debe permanecer desactivado.
@export var auto_start_story_without_menu := false

const DEFAULT_MAP_ID: StringName = &"map_001_leaftown_201_verity_sandgem_town_202"
const GUI_CLICK_ACTION_GRACE_SECONDS := 0.15
## El mismo submenú de Opciones del mapa (C#: Source/UI/Options/OptionsScreen.cs).
const OPTIONS_SCREEN_SCENE := "res://Scenes/GUI/sub_menu_options.tscn"
const RENDERER_QUESTION_ID := &"renderer_change_question"
const RENDERER_QUESTION := "Para cambiar el renderizador hay que reiniciar el juego. ¿Quieres hacerlo ahora?"

@onready var menu_center: Control = $MenuCenter
@onready var continue_button: Button = $MenuCenter/Menu/ContinueButton
@onready var new_game_button: Button = $MenuCenter/Menu/NewGameButton
@onready var options_button: Button = $MenuCenter/Menu/OptionsButton
@onready var exit_button: Button = $MenuCenter/Menu/ExitButton
@onready var chapter_value: Label = $MenuCenter/Menu/ContinueButton/StatsGrid/ChapterValue
@onready var play_time_value: Label = $MenuCenter/Menu/ContinueButton/StatsGrid/PlayTimeValue
@onready var medals_value: Label = $MenuCenter/Menu/ContinueButton/StatsGrid/MedalsValue
@onready var pokedex_value: Label = $MenuCenter/Menu/ContinueButton/StatsGrid/PokedexValue
@onready var status_label: Label = $StatusLabel
@onready var gui_click: AudioStreamPlayer = $GUI_Click
@onready var dialogue_runner: DialogueRunner = $DialogueRunner

## Partida (C#, autoload Partida): personaje, equipo, posición y progreso de diálogos/NPC. Docs/sistema_guardado.md.
var _partida: Node
var _save_data: Dictionary = {}
var _menu_buttons: Array[Button] = []
var _action_in_progress := false
var _options_screen: Control
var _restart_accepted := false


func _ready() -> void:
	_partida = get_node_or_null("/root/Partida")
	_connect_actions()
	_refresh_save_state()
	_rebuild_focus_navigation()

	if auto_start_story_without_menu and _save_data.is_empty():
		_start_new_game.call_deferred()


func _input(event: InputEvent) -> void:
	if event is not InputEventMouseMotion or _options_screen != null:
		return

	for button in _menu_buttons:
		if button.visible and button.get_global_rect().has_point(event.position):
			if not button.has_focus():
				button.grab_focus()
			return


func _connect_actions() -> void:
	continue_button.pressed.connect(_on_continue_pressed)
	new_game_button.pressed.connect(_start_new_game)
	options_button.pressed.connect(_on_options_pressed)
	exit_button.pressed.connect(_on_exit_pressed)
	dialogue_runner.effects_requested.connect(func(_effects: Array, _id: StringName) -> void: _restart_accepted = true)
	dialogue_runner.conversation_finished.connect(func(_id: StringName, _completed: bool) -> void: _answer_renderer_question())

	for button in [continue_button, new_game_button, options_button, exit_button]:
		button.mouse_entered.connect(_on_button_mouse_entered.bind(button))
		button.mouse_exited.connect(_update_button_selection.bind(button))
		button.focus_entered.connect(_update_button_selection.bind(button))
		button.focus_exited.connect(_update_button_selection.bind(button))


func _refresh_save_state() -> void:
	_save_data = {}
	# El autoload Partida ya cargó (o creó desde la semilla) user://Saved/partida.dat al arrancar.
	if _partida != null and bool(_partida.call(&"HasActiveGame")):
		_save_data = _partida.call(&"GetContinueSummary")

	continue_button.visible = not _save_data.is_empty()
	if continue_button.visible:
		_populate_continue_card()


func _populate_continue_card() -> void:
	var chapter := str(_save_data.get("chapter_id", ""))
	chapter_value.text = chapter if not chapter.is_empty() else "—"
	play_time_value.text = _format_play_time(int(_save_data.get("play_time_seconds", 0)))
	medals_value.text = str(maxi(int(_save_data.get("badges", 0)), 0))
	pokedex_value.text = str(maxi(int(_save_data.get("pokedex_seen", 0)), 0))


func _format_play_time(total_seconds: int) -> String:
	var safe_seconds := maxi(total_seconds, 0)
	var hours := safe_seconds / 3600
	var minutes := (safe_seconds % 3600) / 60
	var seconds := safe_seconds % 60
	return "%02d:%02d:%02d" % [hours, minutes, seconds]


func _rebuild_focus_navigation() -> void:
	_menu_buttons.clear()
	if continue_button.visible:
		_menu_buttons.append(continue_button)
	_menu_buttons.append_array([new_game_button, options_button, exit_button])

	for index in _menu_buttons.size():
		var button := _menu_buttons[index]
		var previous_button := _menu_buttons[posmod(index - 1, _menu_buttons.size())]
		var next_button := _menu_buttons[(index + 1) % _menu_buttons.size()]
		button.focus_neighbor_top = previous_button.get_path()
		button.focus_neighbor_left = previous_button.get_path()
		button.focus_neighbor_bottom = next_button.get_path()
		button.focus_neighbor_right = next_button.get_path()
		button.focus_previous = previous_button.get_path()
		button.focus_next = next_button.get_path()

	_menu_buttons[0].grab_focus.call_deferred()


func _on_button_mouse_entered(button: Button) -> void:
	button.grab_focus()
	_update_button_selection(button)


func _update_button_selection(button: Button) -> void:
	var selection_stroke := button.get_node_or_null("SelectionStroke") as Control
	if selection_stroke != null:
		selection_stroke.visible = button.has_focus()


func _start_new_game() -> void:
	if _action_in_progress:
		return
	_action_in_progress = true
	_play_gui_click()
	_set_buttons_disabled(true)
	status_label.visible = false

	if _partida == null:
		_show_error("El servicio de guardado no está disponible.")
		return

	# TODO(guardado v1): elección de personaje y confirmación de borrado. Por ahora la partida nueva sale de
	# la semilla y solo vive en memoria: el partida.dat actual no se toca hasta que el jugador guarde.
	if not bool(_partida.call(&"StartNewGameFromSeed")):
		_show_error("No se pudo crear la partida. Revisa los permisos de guardado.")
		return

	var created_save: Dictionary = _partida.call(&"GetContinueSummary")
	new_game_created.emit(created_save.duplicate(true))

	await _wait_for_gui_click_before_scene_change()
	await _load_game_map()


func _on_continue_pressed() -> void:
	if _action_in_progress:
		return
	_action_in_progress = true
	_play_gui_click()
	_set_buttons_disabled(true)
	status_label.visible = false
	continue_requested.emit(_save_data.duplicate(true))
	await _wait_for_gui_click_before_scene_change()
	await _load_game_map()


func _on_options_pressed() -> void:
	if _action_in_progress or _options_screen != null:
		return
	_play_gui_click()
	options_requested.emit()
	status_label.visible = false
	var scene := load(OPTIONS_SCREEN_SCENE) as PackedScene
	if scene == null:
		_show_status("No se pudieron abrir las opciones.")
		return
	_options_screen = scene.instantiate() as Control
	_options_screen.visible = false
	_options_screen.set(&"SavesGame", false)
	add_child(_options_screen)
	# Debajo del panel de diálogo: la pregunta del renderizador sale encima de esta pantalla.
	move_child(_options_screen, $DialoguePanel.get_index())
	_options_screen.connect(&"CloseRequested", _on_options_close_requested)
	_options_screen.connect(&"RendererChangeRequested", _on_renderer_change_requested)
	_options_screen.call(&"Open")
	# El menú sigue debajo hasta que esta pantalla ya se ha dibujado.
	await get_tree().process_frame
	await get_tree().process_frame
	if _options_screen != null:
		menu_center.visible = false


func _on_options_close_requested(saved: bool) -> void:
	_options_screen.call(&"Close")
	_options_screen.queue_free()
	_options_screen = null
	menu_center.visible = true
	options_button.grab_focus()
	if not saved:
		_show_status("No se pudieron guardar las opciones.")


## Con «Sí», la pantalla de Opciones reinicia el juego; con «No», deja el renderizador que había.
func _on_renderer_change_requested(_renderer_id: String) -> void:
	_restart_accepted = false
	if not dialogue_runner.start(DialogueConversation.yes_no(RENDERER_QUESTION_ID, RENDERER_QUESTION)):
		_answer_renderer_question()


func _answer_renderer_question() -> void:
	if _options_screen != null:
		_options_screen.call(&"AnswerRendererChange", _restart_accepted, null)


func _on_exit_pressed() -> void:
	if _action_in_progress:
		return
	_action_in_progress = true
	_set_buttons_disabled(true)
	_play_gui_click()
	await _wait_for_gui_click_before_scene_change()
	get_tree().quit()


func _play_gui_click() -> void:
	gui_click.play()


func _wait_for_gui_click_before_scene_change() -> void:
	if not gui_click.playing:
		return
	var grace_seconds := GUI_CLICK_ACTION_GRACE_SECONDS
	if gui_click.stream != null and gui_click.stream.get_length() > 0.0:
		grace_seconds = minf(grace_seconds, gui_click.stream.get_length())
	await get_tree().create_timer(grace_seconds).timeout


## Abre el mapa de la partida. Al entrar, el autoload Partida coloca a Cynthia en la posición, orientación y
## CameraZone guardadas (no hace falta spawn_point).
func _load_game_map() -> void:
	var scene_loader := get_node_or_null("/root/SceneLoader")
	if scene_loader == null:
		_show_error("El cargador de escenas no está disponible.")
		return

	var location: Dictionary = _partida.call(&"GetLocationSummary")
	var map_id := StringName(str(location.get("map_id", "")))
	if map_id.is_empty() or not bool(scene_loader.call("has_scene", map_id)):
		push_warning("LoadNewPlay: el mapa guardado «%s» no está registrado; se usa %s." % [map_id, DEFAULT_MAP_ID])
		map_id = DEFAULT_MAP_ID

	var loaded: Variant = await scene_loader.call("load_map", map_id, &"", {}, {
		"transition": &"fade",
		"duration": 0.45,
	})
	if not bool(loaded) and is_inside_tree():
		_show_error("No se pudo cargar el mapa.")


func _set_buttons_disabled(disabled: bool) -> void:
	for button in _menu_buttons:
		button.disabled = disabled


func _show_error(message: String) -> void:
	_action_in_progress = false
	_set_buttons_disabled(false)
	status_label.modulate = Color(1.0, 0.42, 0.42, 1.0)
	status_label.text = message
	status_label.visible = true
	new_game_button.grab_focus()


func _show_status(message: String) -> void:
	status_label.modulate = Color(0.82, 0.82, 0.82, 1.0)
	status_label.text = message
	status_label.visible = true
