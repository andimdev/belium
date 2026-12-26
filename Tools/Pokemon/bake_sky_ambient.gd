extends SceneTree
## Tabla de la luz ambiente del cielo por altura del sol, para que AmbientLightProbe no lea la GPU mientras se juega (con ventana).
## Repetir si se cambia el cielo de Sky3D (SkyDome, nubes, exposición). Guía: Docs/pokemon_3d.md, «Color fiel al PNG».
##   GODOT --path . -s res://Tools/Pokemon/bake_sky_ambient.gd              mide un día 3 veces (las nubes se mueven) y escribe la tabla
##   GODOT --path . -s res://Tools/Pokemon/bake_sky_ambient.gd -- --check   solo compara la tabla con el cielo real
## La escena y la partida no se escriben.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const TABLE := "res://Resources/Materials/3D/Shared/sky_ambient.json"
const KNOTS := 41	# alturas del sol de -1 a 1, de 0,05 en 0,05
const SKY_SHARE := 0.65	# igual que AmbientLightProbe.SkyShare
const DAYS := 3
const SAMPLES := 96


func _initialize() -> void:
	_run.call_deferred("--check" in OS.get_cmdline_user_args())


func _read(env: Environment) -> Vector3:
	var img := RenderingServer.environment_bake_panorama(env.get_rid(), true, Vector2i(16, 8))
	var halves := [Vector3.ZERO, Vector3.ZERO]
	var weights := [0.0, 0.0]
	for y in img.get_height():
		var w := sin((y + 0.5) / img.get_height() * PI)
		var half := 0 if y * 2 < img.get_height() else 1
		for x in img.get_width():
			var c := img.get_pixel(x, y)
			halves[half] += Vector3(c.r, c.g, c.b) * w
			weights[half] += w
	return halves[0] / weights[0] * SKY_SHARE + halves[1] / weights[1] * (1.0 - SKY_SHARE)


func _run(check: bool) -> void:
	change_scene_to_file(MAP)
	for i in 60:
		await process_frame
	var env := (current_scene.get_node(^"Sky") as WorldEnvironment).environment
	var clock := current_scene.get_node(^"Sky/TimeOfDay")
	var sun := current_scene.get_node(^"Sky/SunLight") as DirectionalLight3D
	clock.system_sync = false
	clock.game_time_enabled = false
	var samples := []	# [altura del sol, luz del cielo]
	for day in (1 if check else DAYS):
		for k in SAMPLES:
			clock.current_time = fposmod((k + day / float(DAYS)) * 24.0 / SAMPLES, 24.0)
			await create_timer(0.1).timeout
			for i in 5:
				await process_frame
			var share := env.ambient_light_sky_contribution
			env.ambient_light_sky_contribution = 1.0	# solo cielo, sin el color fijo
			samples.append([sun.global_basis.z.y, _read(env) / env.background_energy_multiplier])
			env.ambient_light_sky_contribution = share
	if check:
		_check(samples)
		quit(0)
		return
	var rows := []
	for i in KNOTS:
		var c := _fit(samples, -1.0 + 2.0 * i / (KNOTS - 1))
		rows.append([snappedf(c.x, 0.0001), snappedf(c.y, 0.0001), snappedf(c.z, 0.0001)])
	var all: Dictionary = {}
	if FileAccess.file_exists(TABLE):
		all = JSON.parse_string(FileAccess.get_file_as_string(TABLE))
	all[MAP] = rows
	var text := "{\n"
	for scene in all:
		text += "\t%s: [\n\t\t%s\n\t]%s\n" % [JSON.stringify(scene), ",\n\t\t".join(all[scene].map(func(row): return JSON.stringify(row))),
			"" if scene == all.keys()[-1] else ","]
	var file := FileAccess.open(TABLE, FileAccess.WRITE)
	file.store_string(text + "}\n")
	file.close()
	print("TABLA ", rows.size(), " filas de ", samples.size(), " medidas en ", TABLE)
	_check(samples)
	quit(0)


## Recta local por mínimos cuadrados alrededor de la altura h.
func _fit(samples: Array, h: float) -> Vector3:
	var reach := 0.08
	var sw := 0.0
	var sx := 0.0
	var sxx := 0.0
	var sy := Vector3.ZERO
	var sxy := Vector3.ZERO
	for s in samples:
		var x: float = s[0] - h
		var w := maxf(0.0, 1.0 - absf(x) / reach)
		sw += w
		sx += w * x
		sxx += w * x * x
		sy += s[1] * w
		sxy += s[1] * w * x
	var det := sw * sxx - sx * sx
	var c: Vector3 = (sy * sxx - sxy * sx) / det if det > 1e-6 else sy / sw
	return c.max(Vector3.ZERO)


func _check(samples: Array) -> void:
	var rows: Array = JSON.parse_string(FileAccess.get_file_as_string(TABLE))[MAP]
	var errors := []
	var worst := [0.0, 0.0]
	for s in samples:
		var at: float = (clampf(s[0], -1.0, 1.0) + 1.0) * 0.5 * (rows.size() - 1)
		var i := mini(int(at), rows.size() - 2)
		var a := Vector3(rows[i][0], rows[i][1], rows[i][2])
		var b := Vector3(rows[i + 1][0], rows[i + 1][1], rows[i + 1][2])
		var e: float = a.lerp(b, at - i).distance_to(s[1]) / maxf((s[1] as Vector3).length(), 0.05)
		errors.append(e)
		if e > worst[0]:
			worst = [e, s[0]]
	errors.sort()
	print("COMPARACIÓN con el cielo real: diferencia mediana %.1f %%, p95 %.1f %%, peor %.1f %% (altura del sol %.2f)" % [errors[errors.size() / 2] * 100.0,
		errors[int(errors.size() * 0.95)] * 100.0, worst[0] * 100.0, worst[1]])
