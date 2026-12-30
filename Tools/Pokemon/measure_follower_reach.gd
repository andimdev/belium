extends SceneTree
## Mide cuánto sobresale cada Pokémon seguidor por delante de su nodo (hacia el jugador), con la malla y el esqueleto aplicado.
##   GODOT --headless --path . -s res://Tools/Pokemon/measure_follower_reach.gd [-- --only pm0009,pm0445_51] [--detail <archivo.json>] [--check]
## Escribe Resources/Pokemon/3D/follower_reach.json, de donde el seguidor saca a cuántas casillas va (Source/Pokemon/Overworld/
## PokemonFollowerReach.cs). **Hay que ejecutarlo con cada Pokémon nuevo** o si cambian sus animaciones; --only conserva a los demás. Tarda
## unos 15 s. --detail guarda además las medidas por animación. --check no escribe: compara y sale con 1 si algo cambió.
## Todas las especies con visual.overworld.follow y un modelo, con sus formas y megas. Descarta mallas ocultas, fuego y humo, y el
## avance del hueso raíz (el seguidor no lo usa). Por clip: front = lo más adelantado (m), back = lo más atrasado, half = medio ancho.
## Las especies que pueden seguir volando (visual.animations_flying) llevan otra fila, <id>_flying, medida con esos clips sin contar la altura de
## vuelo. Las filas que no cambian se dejan con los valores que tenían.
## No toca la partida.

## idle_2 y sleep solo salen en --detail: no cambian la distancia.
const FRONT_ROLES := ["wait", "walk", "run", "idle_1", "idle_2", "sleep", "roar", "turn_left", "turn_right"]
const FLYING := "_flying"	# PokemonFollowerReach.FlyingSuffix
const DATA := "res://Resources/Pokemon/3D/follower_reach.json"
const SAMPLES := 16
const MAX_VERTS := 6000


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _run(args: PackedStringArray) -> void:
	var only := _arg(args, "--only", "")
	var detail := {}
	for job in _jobs():
		if only != "" and not job[0] in only.split(","):
			continue
		for flying: bool in [false, true]:
			var row := await _measure(job, flying)
			if not row.is_empty():
				detail[job[0] + ("_female" if job[2] == "female" else "") + (FLYING if flying else "")] = row
	if "--detail" in args:
		_save(_arg(args, "--detail", ""), JSON.stringify(detail, " "))
	var old: Variant = JSON.parse_string(FileAccess.get_file_as_string(DATA)) if FileAccess.file_exists(DATA) else {}
	var out: Dictionary = old.duplicate(true) if only != "" else {}
	for key: String in detail:
		var row := _summary(detail[key]["roles"])
		if "_female" in key and _same(row, out.get(key.replace("_female", ""), {})):
			out.erase(key)	# igual que el macho
		else:
			if old.get(key, {}).has("walk_min"):
				row["walk_min"] = old[key]["walk_min"]	# puesto a mano: se conserva
			out[key] = old[key] if _same(row, old.get(key, {})) else row
	print("medidos: %d, en el archivo: %d" % [detail.size(), out.size()])
	if "--check" in args:
		var bad := out.keys().filter(func(k): return not _same(out[k], old.get(k, {})))
		print("cambian: ", bad)
		quit(0 if bad.is_empty() and out.size() == old.size() else 1)
		return
	var lines := PackedStringArray()
	var keys := out.keys()
	keys.sort()
	for key in keys:
		var manual := ', "walk_min": %.1f' % out[key]["walk_min"] if out[key].has("walk_min") else ""
		lines.append(' "%s": { "rest": %.2f, "still": %.2f, "move": %.2f, "side": %.2f%s }' % [key, out[key]["rest"], out[key]["still"], out[key]["move"], out[key]["side"], manual])
	_save(DATA, "{\n" + ",\n".join(lines) + "\n}\n")
	quit(0)


func _save(path: String, text: String) -> void:
	var file := FileAccess.open(path, FileAccess.WRITE)
	file.store_string(text)
	file.close()


## Lo que usa el seguidor: en reposo, lo peor de idle_1 y roar, y lo peor de walk y run (hacia arriba, a centímetros).
func _summary(roles: Dictionary) -> Dictionary:
	var rest := float(roles["wait"]["front"])
	var still := rest
	var move := rest
	for role in ["idle_1", "roar"]:
		still = maxf(still, float(roles.get(role, {}).get("front", -INF)))
	for role in ["walk", "run"]:
		move = maxf(move, float(roles.get(role, {}).get("front", -INF)))
	var side := maxf(float(roles["wait"]["half"]), float(roles.get("walk", {}).get("half", 0.0)))
	return {"side": snappedf(side, 0.01), "rest": snappedf(rest, 0.01), "still": snappedf(still, 0.01), "move": snappedf(move, 0.01)}


func _same(a: Dictionary, b: Dictionary) -> bool:
	return a.size() == b.size() and a.keys().all(func(k): return absf(float(a[k]) - float(b[k])) < 0.015)


## [id con forma, forma, sexo] de cada json con follow y modelo.
func _jobs() -> Array:
	var jobs := []
	for name in DirAccess.get_files_at("res://Resources/Pokemon/species"):
		if not name.ends_with(".json") or name.begins_with("_"):
			continue
		var text := FileAccess.get_file_as_string("res://Resources/Pokemon/species/" + name)
		if text.strip_edges().is_empty():	# ficha creada y aún sin rellenar
			continue
		var data: Variant = JSON.parse_string(text)
		if not data is Dictionary or not (data as Dictionary).has("visual"):
			continue
		var id := name.get_basename()
		var forms := [0]
		if "_" in id:
			forms = [int(id.get_slice("_", 1))]
		else:
			for f in _form_list(data):
				if int(f["index"]) != 0 and not FileAccess.file_exists("res://Resources/Pokemon/species/%s_%d.json" % [id, int(f["index"])]):
					forms.append(int(f["index"]))
		for form in forms:
			jobs.append([id if form == 0 or "_" in id else "%s_%d" % [id, form], form, "male"])
			if bool(data["visual"].get("gender_differences", false)):
				jobs.append([id if form == 0 or "_" in id else "%s_%d" % [id, form], form, "female"])
	return jobs


func _form_list(data: Dictionary) -> Array:
	var forms: Variant = data.get("forms")
	return (forms as Dictionary).get("list", []) if forms is Dictionary else []


func _measure(job: Array, flying := false) -> Dictionary:
	var id: String = job[0]
	var visual: Dictionary = _visual(id, job[1])
	if flying and not visual.get("animations_flying") is Dictionary:
		return {}
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	view.set(&"Gender", job[2])
	root.add_child(view)
	view.call(&"ShowSpecies", id.get_slice("_", 0), job[1])
	await process_frame
	if view.get(&"Model") == null:
		view.free()
		return {}
	var over: Dictionary = visual.get("overworld", {})
	if not bool(over.get("follow", true)):
		view.free()
		return {}
	# Sin visual.overworld.scale: la aplica el seguidor.
	var player := view.get(&"Animations") as AnimationPlayer
	var skeleton: Skeleton3D
	for sk: Skeleton3D in view.find_children("*", "Skeleton3D", true, false):
		if sk.is_visible_in_tree():
			skeleton = sk
			break
	_drop_root_motion(player, skeleton)
	var parts := _parts(view)
	var row := {"model": str(view.get(&"ModelPath")), "roles": {}}
	for role in FRONT_ROLES:
		var clips := _clips(visual["animations_flying" if flying else "animations"].get(role))
		var worst := {}
		for clip in clips:
			var name := str(view.call(&"FindClip", clip))
			if name.is_empty():
				continue
			var length := player.get_animation(name).length
			player.play(name, 0.0)
			player.speed_scale = 0.0
			for i in SAMPLES:
				player.seek(length * i / float(SAMPLES), true)
				skeleton.force_update_all_bone_transforms()
				var box := _box(parts)
				worst["front"] = maxf(worst.get("front", -INF), box.end.z)
				worst["back"] = minf(worst.get("back", INF), box.position.z)
				worst["half"] = maxf(worst.get("half", 0.0), maxf(box.end.x, -box.position.x))
				worst["low"] = minf(worst.get("low", INF), box.position.y)
				worst["top"] = maxf(worst.get("top", -INF), box.end.y)
		if not worst.is_empty():
			row["roles"][role] = worst
	view.free()
	return row


func _visual(id: String, form: int) -> Dictionary:
	var path := "res://Resources/Pokemon/species/%s.json" % id
	if FileAccess.file_exists(path):
		return JSON.parse_string(FileAccess.get_file_as_string(path))["visual"]
	var base: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://Resources/Pokemon/species/%s.json" % id.get_slice("_", 0)))
	var visual: Dictionary = base["visual"].duplicate(true)
	for f in _form_list(base):
		if int(f["index"]) == form:
			var changes: Dictionary = (f.get("overrides", {}) as Dictionary).get("visual", {})
			for key in ["animations", "overworld"]:
				(visual[key] as Dictionary).merge(changes.get(key, {}), true)
			if changes.has("animations_flying"):
				visual["animations_flying"] = changes["animations_flying"]
	return visual


func _clips(role: Variant) -> Array:
	if role is String:
		return [role]
	if role is Dictionary:
		return (role as Dictionary).values().filter(func(v): return v is String)
	return []


func _drop_root_motion(player: AnimationPlayer, skeleton: Skeleton3D) -> void:
	var base := player.get_node(player.root_node)
	for name in player.get_animation_list():
		var animation := player.get_animation(name)
		for i in animation.get_track_count():
			var path := animation.track_get_path(i)
			if path.get_subname_count() > 0 and str(path.get_subname(0)).to_lower() == "origin" and base.get_node_or_null(NodePath(path.get_concatenated_names())) == skeleton:
				player.root_motion_track = path
				return


## Mallas visibles sin fuego: por hueso, sus vértices (cada vértice va con todos sus huesos de peso apreciable, ya repartido).
static func _parts(view: Node3D) -> Array:
	var parts := []
	for mesh: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if mesh.mesh == null or not mesh.is_visible_in_tree() or mesh.name.begins_with("Smoke") or mesh.name.begins_with("Ember"):
			continue
		var skeleton := mesh.get_node_or_null(mesh.skeleton) as Skeleton3D
		if skeleton == null or mesh.skin == null:
			continue
		var bones := PackedInt32Array()
		for b in mesh.skin.get_bind_count():
			var bind := mesh.skin.get_bind_name(b)
			bones.append(mesh.skin.get_bind_bone(b) if bind.is_empty() else skeleton.find_bone(bind))
		for s in mesh.mesh.get_surface_count():
			var mat := mesh.get_active_material(s) as ShaderMaterial
			if mat != null and mat.shader != null and "fire" in mat.shader.resource_path:
				continue
			var arrays := mesh.mesh.surface_get_arrays(s)
			var verts: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
			var ids: PackedInt32Array = arrays[Mesh.ARRAY_BONES]
			var weights: PackedFloat32Array = arrays[Mesh.ARRAY_WEIGHTS]
			var per := ids.size() / verts.size()
			var step := maxi(1, ceili(verts.size() / float(MAX_VERTS)))
			var count := ceili(verts.size() / float(step))
			var groups := {}	# hueso → [índices, vértices, pesos]
			for v in count:
				for k in per:
					var w := weights[v * step * per + k]
					if w < 0.01:
						continue
					var b := ids[v * step * per + k]
					if not groups.has(b):
						groups[b] = [PackedInt32Array(), PackedVector3Array(), PackedFloat32Array()]
					groups[b][0].append(v)
					groups[b][1].append(verts[v * step])
					groups[b][2].append(w)
			parts.append([mesh, skeleton, bones, groups, count])
	return parts


func _box(parts: Array) -> AABB:
	var box := AABB()
	var first := true
	for points in _points(parts):
		for p in points:
			box = AABB(p, Vector3.ZERO) if first else box.expand(p)
			first = false
	return box


## Vértices de cada superficie en el mundo, con la pose actual.
static func _points(parts: Array) -> Array[PackedVector3Array]:
	var all: Array[PackedVector3Array] = []
	for part in parts:
		var skeleton: Skeleton3D = part[1]
		var skin: Skin = part[0].skin
		var points := PackedVector3Array()
		points.resize(part[4])
		var total := PackedFloat32Array()
		total.resize(part[4])
		for b in part[3]:
			var moved: PackedVector3Array = skeleton.global_transform * skeleton.get_bone_global_pose(part[2][b]) * skin.get_bind_pose(b) * (part[3][b][1] as PackedVector3Array)
			var where: PackedInt32Array = part[3][b][0]
			var w: PackedFloat32Array = part[3][b][2]
			for i in where.size():
				points[where[i]] += moved[i] * w[i]
				total[where[i]] += w[i]
		for i in points.size():
			points[i] /= maxf(total[i], 0.01)
		all.append(points)
	return all
