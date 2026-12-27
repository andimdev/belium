extends SceneTree
## Prueba: al elegir otro seguidor, el que está fuera vuelve a su Poké Ball (rayo rojo, luz blanca, se encoge y
## desaparece en un destello) y después sale el nuevo con su aparición (PokemonSummonEffect3D.PlayRecall).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_recall.gd
## Usa la partida real solo en memoria (SetFollower, sin guardar): el segundo del equipo → el quinto.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
var _first := {}	# resumen del segundo del equipo
var _second := {}	# resumen del quinto del equipo
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Vuelta a la Poké Ball: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _wait_out(follower: Node3D) -> bool:
	for i in 900:
		if bool(follower.get(&"IsActive")) and not bool(follower.get(&"IsSummoning")) \
				and not bool(follower.get(&"IsWaitingForSpace")) and (follower.get(&"View") as Node3D).visible:
			return true
		await process_frame
	return false


func _run() -> void:
	var partida := root.get_node_or_null(^"Partida")
	_check(partida != null, "autoload Partida")
	if partida == null:
		_finish()
		return
	var original := str(partida.call(&"GetFollower"))
	_first = (partida.call(&"GetPartySummary") as Array)[1]
	_check(bool(partida.call(&"SetFollower", _first["uid"])), "el primero puede ser seguidor")
	_second = (partida.call(&"GetPartySummary") as Array)[4]

	var world := Node3D.new()
	root.add_child(world)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	world.add_child(player)
	await process_frame
	var follower := player.get_node_or_null(^"PokemonFollower") as Node3D
	_check(follower != null, "player_3d.tscn tiene PokemonFollower")
	if follower == null:
		_finish()
		return
	_check(await _wait_out(follower), "el primero sale y se ve")
	var view := follower.get(&"View") as Node3D
	var summon := follower.get_node(^"Summon")
	var base_scale := view.scale.x
	_check(str(view.get(&"SpeciesId")) == str(_first["species"]), "primero está el primero (%s)" % view.get(&"SpeciesId"))

	# Cambio de seguidor: primero vuelve el que está fuera.
	partida.call(&"SetFollower", _second["uid"])
	var t0 := Time.get_ticks_msec()
	var recalling_seen := false
	var old_species_during := true
	var min_scale := base_scale
	var max_scale := base_scale
	var hidden_before_swap := false
	var recall_ms := 0
	while Time.get_ticks_msec() - t0 < 4000:
		await process_frame
		if bool(follower.get(&"IsRecalling")):
			recalling_seen = true
			if str(view.get(&"SpeciesId")) != str(_first["species"]):
				old_species_during = false
			if view.visible:
				min_scale = minf(min_scale, view.scale.x)
				max_scale = maxf(max_scale, view.scale.x)
			elif not bool(summon.get(&"IsRevealed")):
				hidden_before_swap = true
		elif recalling_seen:
			recall_ms = Time.get_ticks_msec() - t0
			break
	_check(recalling_seen, "el que estaba fuera vuelve a su Poké Ball")
	_check(old_species_during, "durante la vuelta sigue siendo el modelo anterior")
	_check(min_scale < base_scale * 0.3, "se encoge hacia su centro (escala mín. %.2f de %.2f)" % [min_scale, base_scale])
	_check(max_scale > base_scale * 1.0001, "antes de encogerse se estira un poco (máx. %.3f)" % max_scale)
	_check(hidden_before_swap, "desaparece antes de que acabe el destello")
	print("  vuelta: %d ms" % recall_ms)
	_check(recall_ms > 900 and recall_ms < 1800, "la vuelta dura ~1,1 s (%d ms)" % recall_ms)
	_check(view.scale.x == base_scale or not view.visible, "no queda encogido a la vista")

	# Después sale el nuevo con su aparición.
	var summoned := false
	for i in 900:
		if bool(follower.get(&"IsSummoning")):
			summoned = true
		if summoned and not bool(follower.get(&"IsSummoning")):
			break
		await process_frame
	_check(str(view.get(&"SpeciesId")) == str(_second["species"]), "después está el nuevo (%s)" % view.get(&"SpeciesId"))
	_check(summoned, "el nuevo sale con la aparición de la Poké Ball")
	_check(await _wait_out(follower), "el nuevo queda fuera y se ve")

	# Quitar el seguidor también lo devuelve a la Poké Ball.
	partida.call(&"SetFollower", "")
	var recalled_again := false
	for i in 300:
		await process_frame
		if bool(follower.get(&"IsRecalling")):
			recalled_again = true
		if recalled_again and not bool(follower.get(&"IsRecalling")):
			break
	await process_frame
	_check(recalled_again, "sin seguidor, el que estaba fuera también vuelve a su Poké Ball")
	_check(not bool(follower.get(&"IsActive")) and not view.visible, "y no queda ninguno a la vista")

	partida.call(&"SetFollower", original)
	_check(str(partida.call(&"GetFollower")) == original, "seguidor original restaurado (sin guardar)")
	world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	print("Vuelta a la Poké Ball: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
