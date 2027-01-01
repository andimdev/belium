extends CanvasLayer

## Contador de rendimiento en pantalla. Autoload «Rendimiento».
##
## Solo existe en builds de depuración (al ejecutar desde el editor o en un
## export de depuración); en un export de lanzamiento se elimina solo.
## F1 lo muestra u oculta.
##
## Muestra FPS, milisegundos por fotograma (media, y el peor de la última
## ventana para detectar tirones), draw calls, triángulos dibujados, memoria de
## vídeo, la zona actual (cuando las zonas llamen a `Rendimiento.set_zone()`), el
## renderizador y la tarjeta gráfica en uso. Los fotogramas lentos quedan además
## apuntados en un archivo (Scripts/Debug/slow_frame_log.gd).

const SlowFrameLog := preload("res://Scripts/Debug/slow_frame_log.gd")
const RENDERER_NAMES := {"forward_plus": "Forward+", "gl_compatibility": "OpenGL", "mobile": "Mobile"}

@export var toggle_key: Key = KEY_F1
## Segundos entre actualizaciones del texto.
@export var refresh_interval := 0.25
@export var start_visible := true

var _label: Label
var _accum := 0.0
var _frames := 0
var _worst_ms := 0.0
var _zone_name := ""
var _slow_frames: Node
var _device := ""


func _ready() -> void:
	if not OS.is_debug_build():
		queue_free()
		return
	layer = 128
	process_mode = Node.PROCESS_MODE_ALWAYS
	visible = start_visible

	# Esquina inferior derecha, a 8 px del borde. Crece hacia arriba y a la
	# izquierda para no tapar el cartel de zona (arriba a la izquierda).
	var panel := PanelContainer.new()
	panel.grow_horizontal = Control.GROW_DIRECTION_BEGIN
	panel.grow_vertical = Control.GROW_DIRECTION_BEGIN
	panel.set_anchors_and_offsets_preset(
		Control.PRESET_BOTTOM_RIGHT, Control.PRESET_MODE_MINSIZE, 8
	)
	panel.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var style := StyleBoxFlat.new()
	style.bg_color = Color(0, 0, 0, 0.55)
	style.set_corner_radius_all(4)
	style.set_content_margin_all(6)
	panel.add_theme_stylebox_override(&"panel", style)
	add_child(panel)

	_label = Label.new()
	_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_label.add_theme_font_size_override(&"font_size", 14)
	_label.add_theme_color_override(&"font_color", Color.WHITE)
	panel.add_child(_label)

	var method := RenderingServer.get_current_rendering_method()
	_device = "%s (%s)\n%s" % [RENDERER_NAMES.get(method, method), RenderingServer.get_current_rendering_driver_name(), RenderingServer.get_video_adapter_name()]
	_slow_frames = SlowFrameLog.new()
	_slow_frames.name = "SlowFrameLog"
	add_child(_slow_frames)


## Las zonas del mapa pueden llamar esto al cambiar de zona.
func set_zone(display_name: String) -> void:
	_zone_name = display_name
	if is_instance_valid(_slow_frames):
		_slow_frames.call(&"note", "zona %s" % display_name)


func _unhandled_input(event: InputEvent) -> void:
	var key := event as InputEventKey
	if key and key.pressed and not key.echo and key.keycode == toggle_key:
		visible = not visible
		get_viewport().set_input_as_handled()


func _process(delta: float) -> void:
	_accum += delta
	_frames += 1
	_worst_ms = maxf(_worst_ms, delta * 1000.0)
	if _accum < refresh_interval:
		return
	if visible:
		var fps := Engine.get_frames_per_second()
		var avg_ms := _accum * 1000.0 / maxf(_frames, 1)
		var draws := int(Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME))
		var prims := int(Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME))
		var vram := Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0
		var lines := PackedStringArray([
			"FPS %d" % fps,
			"%.1f ms (peor %.1f ms)" % [avg_ms, _worst_ms],
			"Draw calls %d" % draws,
			"Triángulos %s" % _thousands(prims),
			"VRAM %.0f MB" % vram,
		])
		if not _zone_name.is_empty():
			lines.append("Zona: %s" % _zone_name)
		lines.append(_device)
		_label.text = "\n".join(lines)
		var color := Color(0.6, 1.0, 0.6)
		if fps < 30:
			color = Color(1.0, 0.45, 0.4)
		elif fps < 55:
			color = Color(1.0, 0.85, 0.4)
		_label.add_theme_color_override(&"font_color", color)
	_accum = 0.0
	_frames = 0
	_worst_ms = 0.0


func _thousands(n: int) -> String:
	var s := str(n)
	var out := ""
	while s.length() > 3:
		out = "." + s.substr(s.length() - 3) + out
		s = s.substr(0, s.length() - 3)
	return s + out
