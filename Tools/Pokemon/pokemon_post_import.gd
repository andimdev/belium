@tool
extends EditorScenePostImport
## Post-importación de los glb de Pokémon (asignado en `import_script/path` de cada pmXXXX.glb.import por
## Tools/Pokemon/build_pokemon_assets.py). Lee `import_hints.json` junto al glb y oculta las mallas que
## estaban ocultas en el .blend (p. ej. el juego de ojos alternativo de pm0376), para que no se superpongan.
## También anima los ojos por textura (`eye_frames`).
## Las mallas siguen en la escena: un script puede mostrarlas más tarde (expresiones, etc.).

func _post_import(scene: Node) -> Object:
	var hints_path := get_source_file().get_base_dir().path_join("import_hints.json")
	if not FileAccess.file_exists(hints_path):
		return scene
	var hints = JSON.parse_string(FileAccess.get_file_as_string(hints_path))
	if typeof(hints) != TYPE_DICTIONARY:
		push_warning("pokemon_post_import: %s no es un objeto JSON" % hints_path)
		return scene
	for mesh_name in hints.get("hidden_meshes", []):
		# Godot cambia los '.' de los nombres de Blender por '_'.
		var wanted := String(mesh_name).replace(".", "_")
		var found := false
		for node in scene.find_children("*", "Node3D", true, false):
			if node.name == wanted:
				node.visible = false
				found = true
		if not found:
			push_warning("pokemon_post_import: no se encontró la malla %s en %s" % [wanted, get_source_file()])
	if hints.has("eye_frames"):
		_add_eye_frames(scene, hints["eye_frames"])
	return scene


## Ojos por textura (pm0400): el glb no trae qué cuadro del atlas toca. Pone en cada clip una pista de `eye_frame` (parámetro de
## instancia de pokemon_layered.gdshader) en las mallas que contienen `mesh`: abierto (0, 0) salvo lo que diga `clips`, p. ej.
## "sleep01_start": [[0, "open"], [0.6, "half"], [0.75, "closed"]] (segundos y cuadro de `frames`).
func _add_eye_frames(scene: Node, eyes: Dictionary) -> void:
	var player := scene.find_children("*", "AnimationPlayer", true, false).front() as AnimationPlayer
	if player == null:
		return
	var meshes := scene.find_children("*%s*" % eyes["mesh"], "MeshInstance3D", true, false)
	var used := {}
	for clip in player.get_animation_list():
		var keys: Array = [[0, "open"]]
		for suffix: String in eyes["clips"]:
			if clip.contains("_" + suffix):
				keys = eyes["clips"][suffix]
				used[suffix] = true
		var animation := player.get_animation(clip)
		for mesh in meshes:
			var track := animation.add_track(Animation.TYPE_VALUE)
			animation.track_set_path(track, "%s:instance_shader_parameters/eye_frame" % player.get_node(player.root_node).get_path_to(mesh))
			animation.value_track_set_update_mode(track, Animation.UPDATE_DISCRETE)
			# La primera clave, repetida: al empezar un clip con mezcla, Godot se salta la de 0 s y el ojo seguía cerrado hasta la vuelta siguiente.
			for key: Array in keys + [[0.02, keys[0][1]]]:
				var offset: Array = eyes["frames"].get(key[1], [0, 0])
				animation.track_insert_key(track, key[0], Vector2(offset[0], offset[1]))
	if meshes.is_empty() or used.size() < eyes["clips"].size():
		push_warning("pokemon_post_import: eye_frames sin mallas o con clips que no existen en %s" % get_source_file())
