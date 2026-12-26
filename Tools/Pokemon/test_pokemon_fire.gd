extends SceneTree
## Prueba del fuego de los Pokémon (Source/Pokemon/Appearance/PokemonFlame3D.cs + Shaders/Pokemon/pokemon_fire*.gdshader).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_pokemon_fire.gd
## El humo, las pavesas y la luz salen solos en un Pokémon con llama y en ningún otro; siguen a la llama; callan con el
## Pokémon oculto o en la Poké Ball; se van al cambiar de especie; el shiny no pierde la llama.

var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(60.0).timeout.connect(func():
		print("Fuego: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _fires(view: Node) -> Array:
	return view.get_children().filter(func(n: Node): return n.name.begins_with("Fire") and not n.is_queued_for_deletion())


func _flame(view: Node) -> MeshInstance3D:
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		var mat := mi.get_active_material(0) as ShaderMaterial
		if mat != null and mat.shader.resource_path.ends_with("pokemon_fire.gdshader"):
			return mi
	return null


func _run() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0001", 0)
	await process_frame
	_check(_fires(view).is_empty(), "un Pokémon sin fuego no tiene efecto")

	view.call(&"ShowSpecies", "pm0004", 0)
	await create_timer(3.0).timeout
	var fires := _fires(view)
	_check(fires.size() == 1, "Charmander tiene un fuego (%d)" % fires.size())
	if fires.is_empty():
		_finish()
		return
	var fire := fires[0] as Node3D
	var smoke := fire.get_node(^"Smoke") as GPUParticles3D
	_check(smoke.emitting and smoke.visible, "echa humo")
	_check(fire.has_node(^"Embers") and fire.has_node(^"Glow"), "tiene pavesas y luz")
	var pops := int(fire.get(&"PopCount"))
	print("  chasquidos en 3 s: ", pops)
	_check(pops >= 2 and pops <= 20, "crepita a intervalos (%d)" % pops)
	_check((view.get(&"Model") as Node).find_children("*", "GPUParticles3D", true, false).is_empty(), "nada cuelga del modelo")

	var skeleton := _flame(view).get_node(_flame(view).skeleton) as Skeleton3D
	var tail := skeleton.global_transform * skeleton.get_bone_global_pose(skeleton.find_bone("feeler_03")).origin
	_check(fire.global_position.distance_to(tail) < 0.2, "sale de la cola (a %.2f m)" % fire.global_position.distance_to(tail))
	view.position = Vector3(5, 0, 0)
	await process_frame
	await process_frame
	_check(absf(fire.global_position.x - 5.0) < 0.5, "sigue al Pokémon")

	view.visible = false
	await process_frame
	await process_frame
	_check(not bool(fire.get(&"IsBurning")) and not smoke.visible, "oculto no echa humo")
	view.visible = true
	await process_frame
	await process_frame
	_check(bool(fire.get(&"IsBurning")), "vuelve a arder al verse")
	_flame(view).material_overlay = StandardMaterial3D.new()
	await process_frame
	await process_frame
	_check(not bool(fire.get(&"IsBurning")), "no echa humo en la Poké Ball")
	_flame(view).material_overlay = null

	view.set(&"Shiny", true)
	await process_frame
	_check(_flame(view) != null, "el shiny conserva la llama")
	view.call(&"ShowSpecies", "pm0001", 0)
	await process_frame
	await process_frame
	_check(_fires(view).is_empty(), "al cambiar de especie se va")

	# Mega-Charizard X: dos mallas de fuego azul (boca y cola); el humo de la boca, más tenue para no tapar la cara.
	view.call(&"ShowSpecies", "pm0006", 51)
	await create_timer(1.0).timeout
	fires = _fires(view)
	_check(fires.size() == 2, "Mega-Charizard X tiene fuego en la boca y en la cola (%d)" % fires.size())
	var smokes := []
	for f: Node in fires:
		_check((f.get_node(^"Glow") as OmniLight3D).light_color.b > (f.get_node(^"Glow") as OmniLight3D).light_color.r, "%s da luz azul" % f.name)
		var opacity: Variant = ((f.get_node(^"Smoke") as GPUParticles3D).draw_pass_1.surface_get_material(0) as ShaderMaterial).get_shader_parameter(&"opacity")
		smokes.append(0.3 if opacity == null else float(opacity))
	_check(smokes.size() == 2 and absf(smokes[0] - 0.12) < 0.01 and absf(smokes[1] - 0.3) < 0.01, "humo tenue en la boca y normal en la cola (%s)" % [smokes])

	# Mega-Charizard Y: una llama roja y amarilla en la cola.
	view.call(&"ShowSpecies", "pm0006", 52)
	await create_timer(1.0).timeout
	# De una mega a otra Godot renombra el efecto (el anterior aún no se ha borrado): se busca por su humo, no por el nombre.
	fires = view.get_children().filter(func(n: Node): return n.has_node(^"Smoke") and not n.is_queued_for_deletion())
	_check(fires.size() == 1, "Mega-Charizard Y tiene fuego en la cola (%d)" % fires.size())
	for f: Node in fires:
		_check((f.get_node(^"Glow") as OmniLight3D).light_color.r > (f.get_node(^"Glow") as OmniLight3D).light_color.b, "%s da luz cálida" % f.name)
	view.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	print("Fuego: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
