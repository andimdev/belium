extends SceneTree

## Ejecutar con --headless --script res://Tools/Overworld/validate_environment_presentation.gd.
## Añadir -- --real-map para comprobar también el mapa completo y WindLines3D.
const MAP_PATH := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"

var _failed := 0
var _checks := 0
var _environment: WorldEnvironmentManager


func _initialize() -> void:
	call_deferred(&"_run")


func _run() -> void:
	_environment = root.get_node("Ambiente") as WorldEnvironmentManager
	if "--prove-failure" in OS.get_cmdline_user_args():
		_check(false, "Fallo intencional para comprobar el código de salida.")
		quit(1 if _failed > 0 else 0)
		return
	if _test_presentation() != true:
		_check(false, "La prueba de presentación no terminó.")
	if "--real-map" in OS.get_cmdline_user_args():
		if await _test_real_map() != true:
			_check(false, "La prueba del mapa completo no terminó.")
	print("ENVIRONMENT PRESENTATION: %d checks, %d failures" % [_checks, _failed])
	quit(1 if _failed > 0 else 0)


func _test_presentation() -> bool:
	var map_2d := Node2D.new()
	map_2d.name = "LegacyMap2D"
	map_2d.add_to_group(&"overworld_maps")
	root.add_child(map_2d)
	var map_3d := Node3D.new()
	map_3d.name = "ModernMap3D"
	map_3d.add_to_group(&"overworld_maps")
	root.add_child(map_3d)
	var clouds := _environment.get_node("Atmosphere/Clouds") as Control
	var wind := _environment.get_node("Atmosphere/Wind") as Control
	var tint := _environment.get_node("WorldTint") as CanvasModulate

	current_scene = map_2d
	_environment._sync_current_scene()
	_check_legacy(true, "Mapa 2D directo")
	_check(not _environment.get_current_weather_profile().is_empty(), "Perfil disponible en 2D.")

	current_scene = map_3d
	_environment._sync_current_scene()
	_check_legacy(false, "Mapa 3D directo")
	_check(not _environment.get_current_weather_profile().is_empty(), "El perfil lógico sigue disponible en 3D.")
	# Valores centinela: ni el reloj ni las zonas deben repoblar el efecto 2D.
	clouds.call("set_weather_profile", 31, 0.05, 0.7, 0.0)
	wind.call("set_weather_profile", 23, 0.0, 0.0)
	_environment.set("_current_period", &"night")
	_environment.set("_current_profile", {})
	_environment._apply_active_profile(true, 0.0)
	_check(int(clouds.get("cloud_count")) == 31, "El perfil nocturno no se aplica a nubes 2D en un mapa 3D.")
	_check(int(wind.get("wisp_count")) == 23, "El perfil nocturno no se aplica al viento 2D en un mapa 3D.")
	_environment._on_active_camera_zone_changed(&"route_201", "Ruta 201")
	_check_legacy(false, "Cambio de zona 3D")
	_environment.refresh_from_system_time(true, true)
	_environment.set_overworld_suspended(true)
	_environment.set_overworld_suspended(false)
	_check_legacy(false, "Reloj y reanudación 3D")

	# La señal del cargador debe aplicar el mismo criterio que la ejecución directa.
	_environment._on_scene_changed(&"map_001_leaftown_201_verity_sandgem_town_202", map_3d, {})
	_check_legacy(false, "Entrada por SceneLoader")
	current_scene = map_2d
	_environment._sync_current_scene()
	_check_legacy(true, "Regreso a 2D")
	var profile := _environment.get_current_weather_profile()
	_check(tint.color.is_equal_approx(profile["tint"]), "El tinte 2D se restaura inmediatamente.")
	_check(int(clouds.get("cloud_count")) == int(profile["cloud_count"]), "La población 2D se restaura aunque no cambie la hora.")
	_environment._bind_map(&"", null)
	_check_legacy(false, "Interfaz sin mapa")
	_environment._bind_map(&"legacy", map_2d)
	_check_legacy(true, "Reentrada al mapa 2D")
	_check(tint.color.is_equal_approx(profile["tint"]), "La reentrada no deja el tinte blanco.")
	_environment._bind_map(&"", null)
	current_scene = null
	map_2d.free()
	map_3d.free()
	return true


func _test_real_map() -> bool:
	var packed := load(MAP_PATH) as PackedScene
	if packed == null:
		_check(false, "Carga de mapa real.")
		return true
	var map := packed.instantiate() as Node3D
	root.add_child(map)
	current_scene = map
	_environment._sync_current_scene()
	for _frame in range(5):
		await process_frame
	_check_legacy(false, "Mapa real al cargar")
	var wind := map.get_node("World/Shaders/WindLines") as WindLines3D
	var lines := wind.get_node("Lines") as MultiMeshInstance3D
	_check(wind.is_processing() and lines.visible, "WindLines3D sigue procesándose y visible.")
	_check(lines.multimesh.instance_count > 0, "Las líneas 3D conservan sus instancias.")
	_check((lines.material_override as ShaderMaterial).shader.resource_path == "res://Shaders/wind_lines.gdshader", "Se mantiene el shader nuevo.")
	_check(map.has_node("Sky") and map.has_node("World/Shaders/CloudShadows"), "Sky3D y sombras de nubes 3D se conservan.")
	_environment._on_scene_changed(&"map_001_leaftown_201_verity_sandgem_town_202", map, {})
	_environment._on_active_camera_zone_changed(&"sandgemtown", "Pueblo Arena")
	_environment.refresh_from_system_time(true, true)
	_check_legacy(false, "Mapa real tras SceneLoader/zona/reloj")
	_environment._bind_map(&"", null)
	current_scene = null
	map.queue_free()
	await process_frame
	return true


func _check_legacy(expected: bool, context: String) -> void:
	_check((_environment.get_node("Atmosphere") as CanvasLayer).visible == expected, context + ": capa atmosférica")
	_check((_environment.get_node("WorldTint") as CanvasModulate).visible == expected, context + ": tinte")
	_check(_environment.get_node("Atmosphere/Clouds").is_processing() == expected, context + ": proceso de nubes")
	_check(_environment.get_node("Atmosphere/Wind").is_processing() == expected, context + ": proceso de viento/remolinos")


func _check(condition: bool, description: String) -> void:
	_checks += 1
	if not condition:
		_failed += 1
		push_error("FAIL: " + description)
