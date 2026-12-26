extends SceneTree
## Prueba: formas de Giratina (pm0487.json, forms) en PokemonView3D: 0 = Modificada (pm0487_11_00), 1 = Origen (pm0487_12_00).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_giratina_forms.gd
## Comprueba variante visible, clips de cada rol del json, materiales propios, cambio de forma en el mismo nodo y pestañeo.

const VIEW_SCRIPT := "res://Source/Pokemon/PokemonView3D.cs"
const SPECIES_JSON := "res://Resources/Pokemon/species/pm0487.json"
const PREFIX := ["pm0487_11_00_", "pm0487_12_00_"]
const GIRATINA := "c0487001"
const TEST_DIR := "user://_test_giratina_forms"
var _real_dir := ""
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(60.0).timeout.connect(func():
		print("Giratina formas: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


## Si Giratina no está en el equipo (desde el 2026-12-26 está en la Caja 1), carga una copia de la partida con él en el último
## puesto. La partida del jugador no se toca; _restore_save borra la copia.
func _ensure_in_party(partida: Node) -> void:
	_real_dir = str(partida.call(&"GetSaveDirectory"))
	for p in partida.call(&"GetPartySummary"):
		if str((p as Dictionary).get("uid", "")) == GIRATINA:
			return
	var json_path := TEST_DIR + "/partida.json"
	var error := str(partida.call(&"ConvertDatToJson", partida.call(&"GetDatPath"), json_path))
	_check(error.is_empty(), "copia de la partida (%s)" % error)
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json_path))
	var party: Array = data["character"]["party"]
	for box in data["character"]["boxes"]:
		var slots: Array = box["slots"]
		for i in slots.size():
			if slots[i] is Dictionary and str(slots[i].get("uid", "")) == GIRATINA:
				var last: Variant = party[-1]
				party[-1] = slots[i]
				slots[i] = last
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Giratina en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  Giratina está en una caja: se prueba con una copia de la partida")


## Borra la copia y vuelve a la partida real.
func _restore_save() -> void:
	var partida := root.get_node_or_null(^"Partida")
	if partida == null or _real_dir.is_empty() or str(partida.call(&"GetSaveDirectory")) == _real_dir:
		return
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	partida.call(&"SetSaveDirectory", _real_dir)
	partida.call(&"LoadOrCreate")


func _make(form: int) -> Node3D:
	var view := (load(VIEW_SCRIPT) as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	view.set(&"Form", form)
	view.set(&"SpeciesId", "pm0487")
	return view


func _clip(view: Node3D) -> String:
	return str((view.get(&"Animations") as AnimationPlayer).current_animation)


## Clips de visual.animations de la forma: raíz del json + overrides.
func _role_clips(form: int) -> Array:
	var json: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(SPECIES_JSON))
	var roles: Dictionary = (json["visual"]["animations"] as Dictionary).duplicate(true)
	for f in json["forms"]["list"]:
		if int(f["index"]) == form and f.has("overrides"):
			roles.merge(f["overrides"]["visual"].get("animations", {}), true)
	var out := []
	for role in roles:
		var v = roles[role]
		if v is String:
			out.append(v)
		elif v is Dictionary:
			out.append_array(v.values())
	return out


func _check_form(view: Node3D, form: int, wait_prefix: String) -> void:
	var label := "forma %d" % form
	_check(int(view.get(&"VariantIndex")) == form, "%s: VariantIndex %d" % [label, int(view.get(&"VariantIndex"))])
	_check(_clip(view).begins_with(wait_prefix), "%s: wait con %s (%s)" % [label, wait_prefix, _clip(view)])
	var bad := []
	for clip in _role_clips(form):
		var found := str(view.call(&"FindClip", clip))
		if not found.begins_with(PREFIX[form]):
			bad.append("%s→%s" % [clip, found])
	_check(bad.is_empty(), "%s: todos los roles usan clips de su esqueleto (%s)" % [label, bad])
	var meshes := 0
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if not mi.is_visible_in_tree():
			continue
		meshes += 1
		_check(PREFIX[form] in str(mi.name), "%s: malla visible de su variante (%s)" % [label, mi.name])
		for s in mi.mesh.get_surface_count():
			var mat := mi.get_active_material(s) as ShaderMaterial
			_check(mat != null, "%s: %s superficie %d con material del proyecto" % [label, mi.name, s])
			if mat != null:
				var albedo := mat.get_shader_parameter(&"albedo_texture") as Texture2D
				_check(albedo != null and albedo.resource_path.get_file().begins_with(PREFIX[form]),
					"%s: %s superficie %d usa su textura (%s)" % [label, mi.name, s, albedo.resource_path if albedo else "ninguna"])
	_check(meshes == 2, "%s: cuerpo y ojos visibles (%d)" % [label, meshes])
	print("  %s: turn_l090 %.3f s, pestañeo %s (%d pistas)" % [label, float(view.call(&"GetClipLength", "turn_l090")),
		view.get(&"CanBlink"), int(view.get(&"BlinkTrackCount"))])


func _run() -> void:
	for form in 2:
		var view := _make(form)
		await process_frame
		_check(view.get(&"Model") != null, "forma %d: carga el modelo" % form)
		_check_form(view, form, ["pm0487_11_00_00000", "pm0487_12_00_20000"][form])
		view.queue_free()

	# Cambio de forma en el mismo nodo, con el modelo ya cargado.
	var same := _make(1)
	await process_frame
	_check(bool(same.call(&"PlayAction", "wait_battle")), "Origen tiene wait_battle")
	_check(_clip(same).begins_with("pm0487_12_00_20001_battlewait01_loop"), "wait_battle (%s)" % _clip(same))
	same.set(&"Form", 0)
	await process_frame
	_check(not bool(same.call(&"HasAction", "wait_battle")), "Modificada no tiene wait_battle")
	_check(str(same.get(&"CurrentAction")) == "wait", "sin el rol en la forma nueva vuelve a wait (%s)" % same.get(&"CurrentAction"))
	_check_form(same, 0, "pm0487_11_00_00000")
	same.set(&"Form", 1)
	await process_frame
	_check_form(same, 1, "pm0487_12_00_20000")
	_check(bool(same.call(&"PlayAction", "wait_battle")), "0→1: Origen recupera wait_battle")
	_check(_clip(same).begins_with("pm0487_12_00_20001"), "0→1: wait_battle (%s)" % _clip(same))
	same.queue_free()
	await process_frame
	_ensure_in_party(root.get_node(^"Partida"))
	# Arte del menú: se busca por el id de la forma (pm0487_altered.png, pm0487_origin.png).
	var screen := (load("res://Scenes/GUI/sub_menu_pokemon.tscn") as PackedScene).instantiate() as Control
	root.add_child(screen)
	await process_frame
	screen.call(&"Open")
	await process_frame
	var art := []
	for t in screen.find_children("*", "", true, false):
		for prop in t.get_property_list():
			if prop["type"] == TYPE_OBJECT and t.get(prop["name"]) is Texture2D:
				art.append((t.get(prop["name"]) as Texture2D).resource_path.get_file())
	_check("pm0487_origin.png" in art, "la tarjeta del equipo muestra pm0487_origin.png")
	screen.queue_free()
	await process_frame
	_restore_save()
	print("Giratina formas: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
