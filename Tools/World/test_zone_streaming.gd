extends SceneTree

## Comprueba que las zonas entran y salen con el jugador en el mapa real (ZoneStreamer3D). Sin ventana, una vez por motor:
##   GODOT --headless --path . --fixed-fps 60 --rendering-method forward_plus -s res://Tools/World/test_zone_streaming.gd
##   GODOT --headless --path . --fixed-fps 60 --rendering-method gl_compatibility -s res://Tools/World/test_zone_streaming.gd
## En Forward+ las zonas lejanas se borran; en OpenGL se esconden y no se vuelven a cargar.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const ZONES: Array[StringName] = [&"Leaftown", &"Route 201", &"Lake Verity", &"SandGem Town"]
const LEAFTOWN := Vector2(2, -12)
const SANDGEM := Vector2(64, 71)

var _failed := 0
var _checks := 0
var _loads := {}
var _unloads := {}
var _map: Node
var _streamer: Node
var _player: Node3D


func _init() -> void:
	_run.call_deferred()


func _check(what: String, ok: bool) -> void:
	_checks += 1
	if not ok:
		_failed += 1
	print("%s %s" % ["BIEN" if ok else "MAL ", what])


func _frames(count: int) -> void:
	for i in count:
		await process_frame


## Lleva al jugador y espera: la zona se mide cada 0,1 s.
func _go(place: Vector2, frames := 240) -> void:
	_player.global_position = Vector3(place.x, _player.global_position.y, place.y)
	await _frames(frames)


func _zone(zone: StringName) -> Node3D:
	return _map.get_node_or_null("World/%s" % zone) as Node3D


## Bajo usa otros shaders: se preparan la primera vez que se elige, también con un menú abierto (juego en pausa).
func _check_quality(graphics: Node) -> void:
	graphics.call(&"SetQuality", "high")
	graphics.call(&"SetQuality", "ultra")
	_check("de Alto a Ultra no hay que preparar nada", not graphics.call(&"IsPreparingMap"))
	paused = true
	graphics.call(&"SetQuality", "low")
	_check("Bajo se prepara", graphics.call(&"IsPreparingMap"))
	var limit := Time.get_ticks_msec() + 60000
	while graphics.call(&"IsPreparingMap") and Time.get_ticks_msec() < limit:
		await process_frame
	_check("termina sin quitar la pausa del menú", not graphics.call(&"IsPreparingMap") and paused and not root.gui_disable_input)
	paused = false
	graphics.call(&"SetQuality", "high")
	graphics.call(&"SetQuality", "low")
	_check("la segunda vez ya está listo", not graphics.call(&"IsPreparingMap"))


func _run() -> void:
	var keeps := RenderingServer.get_current_rendering_method() == "gl_compatibility"
	var graphics := root.get_node(^"Graficos")
	_map = (load(MAP) as PackedScene).instantiate()
	_streamer = _map.get_node(^"World/Systems/ZoneStreamer")
	_player = _map.get_node(^"World/Player3D")
	_player.set_physics_process(false)
	_player.position = Vector3(LEAFTOWN.x, _player.position.y, LEAFTOWN.y)
	_streamer.connect(&"ZoneLoaded", func(zone: StringName, _root: Node) -> void: _loads[zone] = _loads.get(zone, 0) + 1)
	_streamer.connect(&"ZoneUnloaded", func(zone: StringName) -> void: _unloads[zone] = _unloads.get(zone, 0) + 1)
	root.add_child(_map)
	current_scene = _map
	_check("el mapa se prepara solo en OpenGL", graphics.call(&"IsPreparingMap") == keeps)
	var limit := Time.get_ticks_msec() + 60000
	while graphics.call(&"IsPreparingMap") and Time.get_ticks_msec() < limit:
		await process_frame
	_check("la preparación termina y quita la pausa", not graphics.call(&"IsPreparingMap") and not paused and not root.gui_disable_input)
	await _go(LEAFTOWN)
	_check("Hojaverde cargada", _streamer.call(&"IsZoneLoaded", &"Leaftown") and _zone(&"Leaftown").is_visible_in_tree())
	_check("el sitio del jugador está cargado", _streamer.call(&"AreZonesAtPointLoaded", _player.global_position))
	if keeps:
		_check("las cuatro zonas están en memoria", ZONES.all(func(zone: StringName) -> bool: return _zone(zone) != null))
		_check("Pueblo Arena está escondida", not _zone(&"SandGem Town").visible and not _zone(&"SandGem Town").can_process())
	else:
		_check("Pueblo Arena no está cargada", _zone(&"SandGem Town") == null)

	for lap in 2:
		await _go(SANDGEM)
		_check("vuelta %d: Pueblo Arena a la vista" % (lap + 1), _streamer.call(&"IsZoneLoaded", &"SandGem Town") \
			and _zone(&"SandGem Town").is_visible_in_tree() and _zone(&"SandGem Town").can_process())
		_check("vuelta %d: Hojaverde fuera" % (lap + 1), not _streamer.call(&"IsZoneLoaded", &"Leaftown") \
			and (not _zone(&"Leaftown").visible if keeps else _zone(&"Leaftown") == null))
		await _go(LEAFTOWN)
		_check("vuelta %d: Hojaverde vuelve" % (lap + 1), _zone(&"Leaftown") != null and _zone(&"Leaftown").is_visible_in_tree())
	if keeps:
		_check("ninguna zona se cargó dos veces ni se borró", _loads.values().all(func(n: int) -> bool: return n == 1) and _unloads.is_empty())
	else:
		_check("Pueblo Arena se cargó y se borró en cada vuelta", _loads[&"SandGem Town"] == 2 and _unloads[&"SandGem Town"] == 2)

	await _go(SANDGEM, 14)
	_check("al aparecer dentro de una zona, está entera enseguida", _streamer.call(&"IsZoneLoaded", &"SandGem Town"))
	await _go(LEAFTOWN)
	var with_shadow := _map.find_children("*", "SpotLight3D", true, false).filter(func(lamp: SpotLight3D) -> bool: return lamp.shadow_enabled)
	_check("focos con sombra: %d" % with_shadow.size(), with_shadow.size() == (0 if keeps else 8))
	var sky := (_map.find_children("*", "WorldEnvironment", true, false)[0] as WorldEnvironment).environment.sky
	_check("el cielo se renueva por partes solo en OpenGL", (sky.process_mode == Sky.PROCESS_MODE_INCREMENTAL) == keeps)
	if keeps:
		await _check_quality(graphics)
	print("%d de %d comprobaciones bien" % [_checks - _failed, _checks])
	quit(1 if _failed else 0)
