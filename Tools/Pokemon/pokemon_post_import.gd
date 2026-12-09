@tool
extends EditorScenePostImport
## Post-importación de los glb de Pokémon (asignado en `import_script/path` de cada pmXXXX.glb.import por
## Tools/Pokemon/build_pokemon_assets.py). Lee `import_hints.json` junto al glb y oculta las mallas que
## estaban ocultas en el .blend (p. ej. el juego de ojos alternativo de pm0376), para que no se superpongan.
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
	return scene
