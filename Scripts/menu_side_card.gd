class_name MenuSideCard
extends Control

## Tarjeta lateral del menú (Mapa, Cajas), pegada al borde izquierdo: icono, nombre y la tecla que la abre.
## Solo se muestra: menu.gd atiende la tecla de Cajas (E) y emite su [member option_id]. Mapa (Q) aún no abre nada.

@export var option_id: StringName
@export var title := "Opción"
@export var key_text := "Q"
@export var accent_color := Color("#f2253e")
@export var icon_texture: Texture2D

@onready var _accent: Polygon2D = $Accent
@onready var _icon: TextureRect = $Icon
@onready var _title_label: Label = $Title
@onready var _key_panel: Panel = $Key
@onready var _key_label: Label = $Key/Label


func _ready() -> void:
	_accent.color = accent_color
	_icon.texture = icon_texture
	_title_label.text = title
	_key_label.text = key_text
	var key_style := _key_panel.get_theme_stylebox(&"panel").duplicate() as StyleBoxFlat
	key_style.bg_color = accent_color
	_key_panel.add_theme_stylebox_override(&"panel", key_style)
