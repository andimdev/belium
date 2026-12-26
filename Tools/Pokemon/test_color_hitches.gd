extends SceneTree
## Tirones de la medida de luz ambiente (PokemonColorFit) caminando por el mapa, con ventana.
##   GODOT --path . -s res://Tools/Pokemon/test_color_hitches.gd -- [--seconds 60] [--hour 9] [--jump]
## --jump: a mitad del paseo el reloj salta 6 horas. Imprime el peor fotograma, los percentiles y los fotogramas en que se leyó el cielo.
## No escribe la partida (usar con un APPDATA de copia).

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _run(args: PackedStringArray) -> void:
	var seconds := float(_arg(args, "--seconds", "60"))
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	var t_load := Time.get_ticks_usec()
	change_scene_to_file(MAP)
	var player: Node3D = null
	while player == null:
		await process_frame
		player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
	var clock := current_scene.get_node(^"Sky/TimeOfDay")
	print("RELOJ system_sync %s, %.1f min reales por día: 5 min de reloj = %.2f s reales" % [clock.system_sync, clock.minutes_per_day, clock.minutes_per_day * 60.0 / 288.0])
	clock.current_time = float(_arg(args, "--hour", "9"))
	var fit: Node = null
	while fit == null:
		await process_frame
		for node in player.find_children("*", "", true, false):
			for child in node.get_children(true):
				if child.name == &"ColorFit":
					fit = child
	var loading := int(fit.get(&"SkyReads"))
	var p := player.global_position
	p = player.call(&"GroundPosition", Vector3(p.x + roundf(58 - p.x), p.y, p.z + roundf(88 - p.z)), true)
	player.global_position = p
	player.call(&"ResetVisualInterpolation")
	await create_timer(8.0).timeout	# zonas cargadas
	loading = int(fit.get(&"SkyReads"))
	var load_ms: float = fit.call(&"TakeSlowestMs")
	print("lecturas hasta estar listo: %d (%.1f s), la más lenta %.2f ms" % [loading, (Time.get_ticks_usec() - t_load) / 1e6, load_ms])
	var side := 1.0
	var frames := []
	var reading := []
	var peaks := []	# [ms, segundo, hora]
	var reads := loading
	var start := Time.get_ticks_usec()
	var last := start
	var next_walk := 0.0
	var jumped := not ("--jump" in args)
	var ambient_step := 0.0
	var ambient: Vector3 = fit.get(&"SceneAmbient")
	while last - start < seconds * 1e6:
		var t := (last - start) / 1e6
		if t >= next_walk:
			player.call(&"WalkScripted", p + Vector3(0, 0, 6.8 * side), 4.0 if t > 0 else 2.0)
			next_walk = t + (4.0 if t > 0 else 2.0) + 0.05
			side = -side
		if not jumped and t > seconds * 0.5:
			jumped = true
			clock.current_time = fposmod(clock.current_time + 6.0, 24.0)
		await process_frame
		var now := Time.get_ticks_usec()
		frames.append((now - last) / 1000.0)
		last = now
		if frames[-1] > 20.0:
			peaks.append("%.1f ms (s %.1f, %.2f h)" % [frames[-1], t, clock.current_time])
		var count := int(fit.get(&"SkyReads"))
		if count != reads:
			reads = count
			reading.append(snappedf(fit.call(&"TakeSlowestMs"), 0.01))
		var a: Vector3 = fit.get(&"SceneAmbient")
		ambient_step = maxf(ambient_step, a.distance_to(ambient))
		ambient = a
	var sorted := frames.duplicate()
	sorted.sort()
	var n := sorted.size()
	print("PASEO %.0f s, %d fotogramas: mediana %.2f  p99 %.2f  p99.9 %.2f  peor %.2f ms;  >16,7 ms: %d" % [seconds, n, sorted[n / 2], sorted[int(n * 0.99)],
		sorted[int(n * 0.999)], sorted[-1], sorted.filter(func(f): return f > 16.7).size()])
	print("  fotogramas de más de 20 ms: ", peaks)
	print("  lecturas del cielo: %d, ms que paró el fotograma cada una: %s\n  comprobación más lenta sin lectura: %.3f ms" % [reading.size(), reading, fit.call(&"TakeSlowestMs")])
	print("  mayor cambio de luz ambiente en un fotograma: %.4f (hora final %.2f)" % [ambient_step, clock.current_time])
	quit(0)
