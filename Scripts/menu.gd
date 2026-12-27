class_name OverworldMenu
extends Control

signal option_activated(option_id: StringName)
signal close_requested

## Tiempo jugado. No se muestra (la hora del juego va en TimeCard, Scripts/time_card.gd),
## pero se conserva por si otra pantalla lo necesita.
@export_range(0.0, 359999.0, 1.0) var play_time_seconds := 0.0

@onready var _menu_grid: GridContainer = $MenuCenter/MenuGrid
@onready var _description_label: Label = \
	$DescriptionPanel/DescriptionContent/DescriptionMargin/Description
@onready var _description_icon: TextureRect = \
	$DescriptionPanel/DescriptionContent/DescriptionIcon
@onready var _gui_click: AudioStreamPlayer = $GUI_Click
@onready var _boxes_card: MenuSideCard = $BoxesCard

var _options: Array[MainMenuOption] = []
var _selected_option: MainMenuOption


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	for child in _menu_grid.get_children():
		if child is not MainMenuOption:
			continue
		var option := child as MainMenuOption
		_options.append(option)
		option.selected.connect(_on_option_selected)
		option.activated.connect(_on_option_activated)

	if not _options.is_empty():
		_select_option(_options[0])
		_options[0].icon_button.grab_focus.call_deferred()


func set_play_time(total_seconds: float) -> void:
	play_time_seconds = maxf(total_seconds, 0.0)


func focus_default_option() -> void:
	if _options.is_empty():
		return
	_select_option(_options[0])
	_options[0].icon_button.grab_focus.call_deferred()


func show_status_message(message: String) -> void:
	_description_label.text = message


func activate_selected_option() -> void:
	if is_instance_valid(_selected_option):
		_selected_option.icon_button.emit_signal(&"pressed")


func _unhandled_input(event: InputEvent) -> void:
	if not visible:
		return
	if event.is_action_pressed(&"ui_cancel"):
		close_requested.emit()
		get_viewport().set_input_as_handled()
	elif _is_key_press(event, KEY_E):
		# Cajas solo se abre con su tecla: la tarjeta no responde al ratón. Mapa (Q) aún no tiene pantalla.
		_on_option_activated(_boxes_card.option_id)
		get_viewport().set_input_as_handled()


func _is_key_press(event: InputEvent, code: Key) -> bool:
	var key_event := event as InputEventKey
	if key_event == null or not key_event.pressed or key_event.echo:
		return false
	var physical_key := key_event.physical_keycode
	return (physical_key if physical_key != 0 else key_event.keycode) == code


func _select_option(option: MainMenuOption) -> void:
	if _selected_option == option:
		option.set_selected(true)
		return
	if is_instance_valid(_selected_option):
		_selected_option.set_selected(false)
	_selected_option = option
	_selected_option.set_selected(true)
	_description_label.text = option.description
	_description_icon.texture = option.icon_texture


func _on_option_selected(option: MainMenuOption) -> void:
	_select_option(option)


func _on_option_activated(option_id: StringName) -> void:
	_gui_click.play()
	option_activated.emit(option_id)

