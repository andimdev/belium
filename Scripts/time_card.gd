class_name TimeCard
extends Control

## Tarjeta de tiempo: estación, temperatura, clima, hora y fecha del juego.
##
## Con el menú abierto se ve entera. Al cerrarlo se queda en la esquina, más pequeña y
## atenuada, y baja para dejar libre su sitio mientras se ve el aviso de zona.
## Quién la muestra y cuándo lo decide Scripts/ui_root.gd.

enum Mode {
	HIDDEN,
	## Dentro del menú.
	MENU,
	## En el mapa, sin ser el foco.
	COMPACT,
	## En el mapa, debajo del aviso de zona.
	ASIDE,
}

const MONTH_NAMES: Array[String] = [
	"enero", "febrero", "marzo", "abril", "mayo", "junio",
	"julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre",
]
## Color del lado izquierdo en cada estación. Todos dejan leer el texto blanco.
const SEASON_COLORS := {
	"summer": Color("#c0701a"),
	"autumn": Color("#8e4224"),
	"winter": Color("#466a94"),
	"spring": Color("#3f7a3c"),
}
const NEUTRAL_COLOR := Color("#454548")
const COLOR_SECONDS := 0.6

@export_group("En el mapa")
@export_range(0.3, 1.0, 0.01) var compact_scale := 0.8
@export_range(0.0, 1.0, 0.01) var compact_opacity := 0.8
@export_range(0.0, 1.0, 0.01) var compact_saturation := 0.6
@export_range(0.0, 1.0, 0.01) var compact_brightness := 0.86
## Mientras se ve el aviso de zona.
@export_range(0.0, 1.0, 0.01) var aside_opacity := 0.5
@export_group("Posición")
@export var menu_position := Vector2(30.0, 28.0)
@export var compact_position := Vector2(25.0, 25.0)
@export var aside_position := Vector2(25.0, 92.0)
## Lo que tarda en cambiar de sitio, tamaño y atenuación. Empieza y termina despacio.
@export_range(0.0, 2.0, 0.05) var move_seconds := 0.7

@onready var _group: CanvasGroup = $Card
@onready var _season_panel: Panel = $Card/SeasonPanel
@onready var _season_edge: Polygon2D = $Card/SeasonEdge
@onready var _season_icon: TextureRect = $Card/SeasonIcon
@onready var _season_name: Label = $Card/SeasonName
@onready var _temperature: Label = $Card/Temperature
@onready var _weather_icon: TextureRect = $Card/WeatherIcon
@onready var _time_value: Label = $Card/TimeValue
@onready var _date_value: Label = $Card/DateValue

var _mode := Mode.HIDDEN
var _season := ""
var _style: StyleBoxFlat
var _look: ShaderMaterial
var _move_tween: Tween
var _color_tween: Tween


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	visible = false
	_style = _season_panel.get_theme_stylebox(&"panel") as StyleBoxFlat
	_look = _group.material as ShaderMaterial
	_sharpen_text()
	_paint(NEUTRAL_COLOR)


## Las letras finas se rompen al encoger la tarjeta. Con campos de distancia se dibujan nítidas a
## cualquier tamaño; se usa una copia de cada fuente para no cambiar el resto de la interfaz.
func _sharpen_text() -> void:
	var copies := {}
	for label: Label in [_season_name, _temperature, _time_value, _date_value]:
		var source := label.label_settings.font as FontFile
		if not copies.has(source):
			var copy := source.duplicate() as FontFile
			copy.multichannel_signed_distance_field = true
			copy.msdf_size = 64
			copies[source] = copy
		label.label_settings.font = copies[source]


func get_mode() -> Mode:
	return _mode


## Cambia de sitio y de aspecto con una transición suave. Al aparecer lo hace ya colocada: en el
## menú, de golpe con él; en el mapa, con un fundido.
func set_mode(mode: Mode) -> void:
	if mode == _mode:
		return
	var appearing := _mode == Mode.HIDDEN
	_mode = mode
	if is_instance_valid(_move_tween):
		_move_tween.kill()
	visible = mode != Mode.HIDDEN
	if not visible:
		return
	var in_menu := mode == Mode.MENU
	var place := menu_position if in_menu else compact_position
	var opacity := 1.0 if in_menu else compact_opacity
	if mode == Mode.ASIDE:
		place = aside_position
		opacity = aside_opacity
	var targets: Array = [
		[self, ^"position", place],
		[self, ^"scale", Vector2.ONE * (1.0 if in_menu else compact_scale)],
		[_look, ^"shader_parameter/opacity", opacity],
		[_look, ^"shader_parameter/saturation", 1.0 if in_menu else compact_saturation],
		[_look, ^"shader_parameter/brightness", 1.0 if in_menu else compact_brightness],
	]
	if appearing:
		for target: Array in targets:
			target[0].set_indexed(target[1], target[2])
		if in_menu:
			return
		_look.set_shader_parameter(&"opacity", 0.0)
	_move_tween = create_tween().set_parallel().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	_move_tween.set_pause_mode(Tween.TWEEN_PAUSE_PROCESS)
	for target: Array in targets:
		_move_tween.tween_property(target[0], target[1], target[2], move_seconds)


## Fecha, estación, clima y temperatura del juego (Dictionary de «Clima».GetStatus).
func show_status(status: Dictionary) -> void:
	_time_value.text = "%02d:%02d" % [status["hour"], status["minute"]]
	_date_value.text = "%s, %d de %s" % [
		String(status["weekday_name"]).left(3), status["day"], String(status["season_name"]).to_lower(),
	]
	_season_name.text = status["season_name"]
	_temperature.text = "%d° C" % status["temperature"] if status.has("temperature") else ""
	_set_icon(_season_icon, status.get("season_icon", ""), status["season_name"])
	_set_icon(_weather_icon, status.get("weather_icon", ""), status.get("weather_name", ""))
	_set_season(status["season"])


## Hora y fecha sin estación ni clima (mapas sin el autoload «Clima»).
func show_clock(hour: int, minute: int, day: int, month: int) -> void:
	_time_value.text = "%02d:%02d" % [hour, minute]
	_date_value.text = "%d de %s" % [day, MONTH_NAMES[clampi(month, 1, 12) - 1]]
	_season_name.text = "Tiempo"
	_temperature.text = ""
	_set_icon(_season_icon, "", "")
	_set_icon(_weather_icon, "", "")
	_set_season("")


func _set_season(season: String) -> void:
	if season == _season:
		return
	var first := _season.is_empty()
	_season = season
	var color: Color = SEASON_COLORS.get(season, NEUTRAL_COLOR)
	if is_instance_valid(_color_tween):
		_color_tween.kill()
	if first or not visible:
		_paint(color)
		return
	_color_tween = create_tween()
	_color_tween.set_pause_mode(Tween.TWEEN_PAUSE_PROCESS)
	_color_tween.tween_method(_paint, _style.bg_color, color, COLOR_SECONDS)


func _paint(color: Color) -> void:
	_style.bg_color = color
	_season_edge.color = color


func _set_icon(icon: TextureRect, path: String, tooltip: String) -> void:
	if icon.tooltip_text == tooltip and icon.get_meta(&"path", "") == path:
		return
	icon.set_meta(&"path", path)
	icon.tooltip_text = tooltip
	icon.texture = load(path) as Texture2D if ResourceLoader.exists(path) else null
