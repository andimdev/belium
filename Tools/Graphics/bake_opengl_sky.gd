extends SceneTree

## Mide la luz del cielo de Sky3D despejado y cubierto, para que OpenGL ilumine como Vulkan (Source/Integration/Sky3D/OpenGlSkyLight.cs).
## Escribe en sky_ambient.json las tablas que no hace Tools/Pokemon/bake_sky_ambient.gd. Repetir, después de esa, si se cambia el
## cielo de Sky3D. Con ventana (no headless) y una vez por motor:
##   GODOT --path . --rendering-method forward_plus --fixed-fps 60 -s res://Tools/Graphics/bake_opengl_sky.gd
##   GODOT --path . --rendering-method gl_compatibility --fixed-fps 60 -s res://Tools/Graphics/bake_opengl_sky.gd
## Solo carga el cielo del mapa; la escena y la partida no se escriben.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const TABLE := "res://Resources/Materials/3D/Shared/sky_ambient.json"
const KNOTS := 41	# alturas del sol de -1 a 1, de 0,05 en 0,05
const SKY_SHARE := 0.65	# igual que AmbientLightProbe.SkyShare
const SAMPLES := 72
const FRAMES := 10	# el cielo se redibuja en varios fotogramas
## Cielo despejado y cubierto de Sky3DWeatherAdapter.Apply: nubes 0 y nubes 0,8 con 0,3 de gris.
const SKIES := {
	"": {"cumulus_coverage": 0.40},
	"cubierto": {"cumulus_coverage": 0.85, "cumulus_thickness": 1.717, "cumulus_absorption": 1.36, "cumulus_intensity": 0.814},
}


func _init() -> void:
	_run.call_deferred()


func _run() -> void:
	var opengl := RenderingServer.get_current_rendering_method() == "gl_compatibility"
	var map := (load(MAP) as PackedScene).instantiate()
	var sky := map.get_node(^"Sky") as WorldEnvironment
	map.remove_child(sky)
	map.free()
	sky.owner = null
	root.add_child(sky)
	var camera := Camera3D.new()
	root.add_child(camera)
	camera.make_current()
	for i in 20:
		await process_frame
	var clock := sky.get_node(^"TimeOfDay")
	clock.set(&"system_sync", false)
	clock.set(&"game_time_enabled", false)
	var dome: Object = sky.get(&"sky")
	var original := {}
	for property: String in SKIES["cubierto"]:
		original[property] = dome.get(property)
	var all: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(TABLE))
	for name: String in SKIES:
		if name.is_empty() and not opengl:
			continue	# el despejado de Vulkan es el de bake_sky_ambient.gd
		for property: String in SKIES[name]:
			var value: float = SKIES[name][property]
			dome.set(property, value if property == "cumulus_coverage" else original[property] * value)
		var samples := []
		for k in SAMPLES:
			clock.set(&"current_time", k * 24.0 / SAMPLES)
			for i in FRAMES:
				await process_frame
			sky.environment.ambient_light_sky_contribution = 1.0	# solo cielo, sin el color fijo
			samples.append([(sky.get_node(^"SunLight") as Node3D).global_basis.z.y, _read(sky.environment, opengl)])
		var tags := PackedStringArray()
		if opengl:
			tags.append("gl_compatibility")
		if not name.is_empty():
			tags.append(name)
		var rows := []
		for i in KNOTS:
			var light := _fit(samples, -1.0 + 2.0 * i / (KNOTS - 1))
			rows.append([snappedf(light.x, 0.0001), snappedf(light.y, 0.0001), snappedf(light.z, 0.0001)])
		all["%s (%s)" % [MAP, ", ".join(tags)]] = rows
		print("TABLA ", tags, " lista")
	_save(all)
	quit()


func _read(env: Environment, opengl: bool) -> Vector3:
	var img := RenderingServer.environment_bake_panorama(env.get_rid(), true, Vector2i(16, 8))
	var halves := [Vector3.ZERO, Vector3.ZERO]
	var weights := [0.0, 0.0]
	for y in img.get_height():
		var w := sin((y + 0.5) / img.get_height() * PI)
		var half := 0 if y * 2 < img.get_height() else 1
		for x in img.get_width():
			var c := img.get_pixel(x, y)
			if opengl:
				c = c.srgb_to_linear()	# OpenGL guarda el cielo como se ve en pantalla
			halves[half] += Vector3(c.r, c.g, c.b) * w
			weights[half] += w
	return (halves[0] / weights[0] * SKY_SHARE + halves[1] / weights[1] * (1.0 - SKY_SHARE)) / env.background_energy_multiplier


## Recta local por mínimos cuadrados alrededor de la altura h.
func _fit(samples: Array, h: float) -> Vector3:
	var sw := 0.0
	var sx := 0.0
	var sxx := 0.0
	var sy := Vector3.ZERO
	var sxy := Vector3.ZERO
	for s: Array in samples:
		var x: float = s[0] - h
		var w := maxf(0.0, 1.0 - absf(x) / 0.1)
		sw += w
		sx += w * x
		sxx += w * x * x
		sy += s[1] * w
		sxy += s[1] * w * x
	var det := sw * sxx - sx * sx
	var c: Vector3 = (sy * sxx - sxy * sx) / det if det > 1e-6 else sy / sw
	return c.max(Vector3.ZERO)


func _save(all: Dictionary) -> void:
	var tables := PackedStringArray()
	for key: String in all:
		tables.append("\t%s: [\n\t\t%s\n\t]" % [JSON.stringify(key), ",\n\t\t".join(all[key].map(func(row: Array) -> String: return JSON.stringify(row)))])
	FileAccess.open(TABLE, FileAccess.WRITE).store_string("{\n%s\n}\n" % ",\n".join(tables))
