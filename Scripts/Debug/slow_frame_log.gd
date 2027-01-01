extends Node

## Apunta en un archivo cada fotograma lento y qué pasaba en ese momento, para comparar equipos y renderizadores.
## Lo crea Scripts/Debug/performance_overlay.gd, así que solo existe en builds de depuración.
##
## Al jugar desde el editor escribe en `res://.godot/medidas/`; en una build exportada, en `user://medidas/`. Un archivo
## por partida; se guardan los últimos `MAX_FILES`. «proceso» incluye «dibujar», que es solo lo que tarda en mandar el
## trabajo a la tarjeta; «gpu» es lo que tarda ella.

const MAX_FILES := 12
## Un fotograma es lento si tarda más de esto y además bastante más que los de alrededor.
const SLOW_MS := 25.0
const SLOW_RATIO := 1.6
const SUMMARY_SECONDS := 5.0
## Lo que pasó hasta este tiempo antes también se apunta: el coste puede llegar unos fotogramas después.
const EVENT_MSEC := 400

var _file: FileAccess
var _recent := PackedFloat32Array()
var _window := PackedFloat32Array()
var _events: Array[Dictionary] = []
var _nodes_added := 0
var _last_usec := Time.get_ticks_usec()
var _summary_in := SUMMARY_SECONDS
var _follower: Node
var _follower_state := ""


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	_open_file()
	if _file == null:
		queue_free()
		return
	RenderingServer.viewport_set_measure_render_time(get_viewport().get_viewport_rid(), true)
	get_tree().node_added.connect(_on_node_added)


## Algo que puede explicar un tirón.
func note(what: String) -> void:
	_events.append({"text": what, "at": Time.get_ticks_msec()})
	if _events.size() > 40:
		_events.pop_front()


func _process(_delta: float) -> void:
	_watch_follower()
	var now := Time.get_ticks_usec()
	var ms := (now - _last_usec) / 1000.0
	_last_usec = now
	_window.append(ms)
	_recent.append(ms)
	if _recent.size() > 60:
		_recent.remove_at(0)
	if ms > SLOW_MS and ms > _median(_recent) * SLOW_RATIO:
		_write_slow(ms)
	_nodes_added = 0
	_summary_in -= ms / 1000.0
	if _summary_in <= 0.0:
		_summary_in = SUMMARY_SECONDS
		_write_summary()


func _write_slow(ms: float) -> void:
	var view := get_viewport().get_viewport_rid()
	var parts := PackedStringArray([
		"LENTO %.1f ms" % ms,
		"proceso %.1f" % (Performance.get_monitor(Performance.TIME_PROCESS) * 1000.0),
		"fisica %.1f" % (Performance.get_monitor(Performance.TIME_PHYSICS_PROCESS) * 1000.0),
		"dibujar %.1f" % (RenderingServer.viewport_get_measured_render_time_cpu(view) + RenderingServer.get_frame_setup_time_cpu()),
		"gpu %.1f" % RenderingServer.viewport_get_measured_render_time_gpu(view),
		"draws %d" % int(Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)),
		"vram %.0f" % (Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0),
		"nodos nuevos %d" % _nodes_added,
	])
	var player := get_tree().get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
	if player:
		var place := player.global_position
		parts.append("en (%.0f, %.0f)" % [place.x, place.z])
	var now := Time.get_ticks_msec()
	for event in _events:
		if now - int(event.at) <= EVENT_MSEC + ms:
			parts.append("[%s]" % event.text)
	_line(" | ".join(parts))


func _write_summary() -> void:
	if _window.is_empty():
		return
	var sorted := _window.duplicate()
	sorted.sort()
	var total := 0.0
	for ms in sorted:
		total += ms
	_line("resumen %d fotogramas | media %.1f ms | 1%% peor %.1f | peor %.1f | draws %d | vram %.0f" % [
		sorted.size(), total / sorted.size(), sorted[int(sorted.size() * 0.99)], sorted[-1],
		int(Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)),
		Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0,
	])
	_window.clear()


func _median(values: PackedFloat32Array) -> float:
	var sorted := values.duplicate()
	sorted.sort()
	return sorted[sorted.size() / 2]


func _on_node_added(node: Node) -> void:
	_nodes_added += 1
	if node.has_signal(&"ZoneLoaded"):
		node.connect(&"ZoneLoaded", func(zone: StringName, _root: Node) -> void: note("entra zona %s" % zone))
		node.connect(&"ZoneUnloaded", func(zone: StringName) -> void: note("sale zona %s" % zone))
		if node.has_signal(&"ZoneAsleep"):
			node.connect(&"ZoneAsleep", func(zone: StringName, asleep: bool) -> void:
				note("%s zona %s" % ["se esconde" if asleep else "aparece", zone]))


func _watch_follower() -> void:
	if not is_instance_valid(_follower):
		_follower = get_tree().get_first_node_in_group(&"pokemon_follower")
		return
	var state := "quieto"
	if _follower.get(&"IsRecalling"):
		state = "vuelve a la Poké Ball"
	elif _follower.get(&"IsSummoning"):
		state = "sale de la Poké Ball"
	elif not _follower.get(&"IsActive"):
		state = "dentro"
	if state != _follower_state:
		_follower_state = state
		note("Pokémon: %s" % state)


func _open_file() -> void:
	var folder := "res://.godot/medidas" if OS.has_feature("editor") else "user://medidas"
	DirAccess.make_dir_recursive_absolute(folder)
	_remove_old(folder)
	var method := RenderingServer.get_current_rendering_method()
	_file = FileAccess.open("%s/%s_%s.log" % [folder, Time.get_datetime_string_from_system().replace(":", "-"), method], FileAccess.WRITE)
	if _file == null:
		return
	var graphics := get_node_or_null(^"/root/Graficos")
	_line("Godot %s | %s | %s | %s" % [Engine.get_version_info().string, OS.get_name(), OS.get_processor_name(), method])
	_line("gpu %s | %s | %s" % [RenderingServer.get_video_adapter_name(), RenderingServer.get_video_adapter_vendor(), RenderingServer.get_video_adapter_api_version()])
	_line("calidad %s | ventana %s | vsync %s" % [
		graphics.call(&"GetQuality") if graphics else "?", DisplayServer.window_get_size(), DisplayServer.window_get_vsync_mode()])
	if graphics:
		graphics.connect(&"QualityChanged", func(id: String) -> void: _line("calidad %s" % id))
		graphics.connect(&"MapPrepared", func() -> void: note("mapa preparado"))


func _remove_old(folder: String) -> void:
	var logs := Array(DirAccess.get_files_at(folder)).filter(func(f: String) -> bool: return f.ends_with(".log"))
	logs.sort()
	for i in logs.size() - MAX_FILES + 1:
		DirAccess.remove_absolute("%s/%s" % [folder, logs[i]])


func _line(text: String) -> void:
	_file.store_line("%7.2f s  %s" % [Time.get_ticks_msec() / 1000.0, text])
	_file.flush()
