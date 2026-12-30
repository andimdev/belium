extends SceneTree
## Mide y captura todos los Pokémon con el encuadre del panel de cajas (PokemonPartyStage.FixedHeight), en los tamaños
## de tarjeta de 1080×720 y 1280×720. Ejecutar con cada Pokémon nuevo y mirar las láminas.
##   GODOT --path . -s res://Tools/Boxes/capture_box_models.gd -- [carpeta de salida]
## Necesita ventana (en headless no hay mallas posadas que medir). No escribe la partida.

const CARDS: Array[Vector2i] = [Vector2i(238, 455), Vector2i(318, 455)]
const MODEL_HEIGHT := 0.88	# como BoxModelPanel.ModelHeight
const COLUMNS := 9
const SPECIES := "res://Resources/Pokemon/species"
const MODELS := "res://Resources/Pokemon/3D"


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var out := "res://Tools/Boxes/_shots"
	if not OS.get_cmdline_user_args().is_empty():
		out = OS.get_cmdline_user_args()[0]
	var entries: Array[Dictionary] = []
	var with_data: Array[String] = []
	for file in DirAccess.get_files_at(SPECIES):
		if not file.ends_with(".json"):
			continue
		var id := file.get_basename()
		with_data.append(id.get_slice("_", 0))
		var text := FileAccess.get_file_as_string("%s/%s" % [SPECIES, file])
		if text.strip_edges().is_empty():	# ficha creada y aún sin rellenar
			continue
		var data: Dictionary = JSON.parse_string(text)
		var visual: Dictionary = data.get("visual", {})
		var menu: Variant = visual.get("menu")
		var entry := {
			id = id, title = str(data.get("display_name", id)), gender = "male",
			yaw = float(menu.get("rotation_y", 0.0)) if menu is Dictionary else 0.0,
		}
		entries.append(entry)
		if visual.get("gender_differences") == true:
			var female := entry.duplicate()
			female.gender = "female"
			female.title += " (hembra)"
			entries.append(female)
	for dir in DirAccess.get_directories_at(MODELS):
		if dir.begins_with("pm") and dir.get_slice("_", 0) not in with_data:
			print("SIN DATOS: hay modelo pero no especie: ", dir)
	for card in CARDS:
		await _measure(entries, card, out)
	quit()


func _measure(entries: Array[Dictionary], card: Vector2i, out: String) -> void:
	var target := card.x * MODEL_HEIGHT
	print("--- Tarjeta %d×%d, alto común %d" % [card.x, card.y, target])
	var sheet := Image.create(card.x * COLUMNS, card.y * ceili(entries.size() / float(COLUMNS)), false, Image.FORMAT_RGBA8)
	var bad := 0
	var low := INF
	var high := 0.0
	var slowest := 0.0
	for i in entries.size():
		var entry := entries[i]
		var parts := str(entry.id).split("_")
		var stage: SubViewportContainer = load("res://Source/UI/Pokemon/PokemonPartyStage.cs").new()
		stage.set(&"FixedHeight", target)
		stage.size = card
		root.add_child(stage)
		stage.call(&"ShowPokemonShiny", parts[0], int(parts[1]) if parts.size() > 1 else 0, entry.gender, false, entry.yaw)
		var start := Time.get_ticks_msec()
		while stage.modulate.a < 0.99 and Time.get_ticks_msec() - start < 8000:
			await process_frame
		await RenderingServer.frame_post_draw
		var rect: Rect2 = stage.get(&"ModelRect")
		var ok := absf(rect.size.y - target) <= target * 0.05
		bad += 0 if ok else 1
		low = minf(low, rect.size.y)
		high = maxf(high, rect.size.y)
		print("%s %s %s: alto %d, ancho %d, centro (%d, %d), pies %d" % ["OK   " if ok else "FUERA", entry.id, entry.title,
			rect.size.y, rect.size.x, rect.get_center().x, rect.get_center().y, rect.end.y])
		var cell := Vector2i(i % COLUMNS, i / COLUMNS) * card
		sheet.fill_rect(Rect2i(cell, card), Color(0.2, 0.22, 0.4) if (i % COLUMNS + i / COLUMNS) % 2 == 0 else Color(0.27, 0.3, 0.5))
		var img := (stage.get_child(0) as SubViewport).get_texture().get_image()
		img.convert(Image.FORMAT_RGBA8)
		sheet.blend_rect(img, Rect2i(Vector2i.ZERO, card), cell)
		sheet.blend_rect(await _label(entry.title, card.x), Rect2i(0, 0, card.x, 30), cell + Vector2i(0, card.y - 40))
		# Volver a medir cuesta esto en un solo fotograma al mostrar el modelo.
		var before := Time.get_ticks_usec()
		stage.call(&"Frame")
		slowest = maxf(slowest, (Time.get_ticks_usec() - before) / 1000.0)
		stage.queue_free()
		await process_frame
	sheet.save_png(out.path_join("modelos_%d.png" % card.x))
	print("Modelos: %d, fuera del alto común: %d, alto de %d a %d px, medir tarda hasta %.1f ms" % [entries.size(), bad, low, high, slowest])


func _label(text: String, width: int) -> Image:
	var view := SubViewport.new()
	view.size = Vector2i(width, 30)
	view.transparent_bg = true
	view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	var label := Label.new()
	label.text = text
	label.size = view.size
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	view.add_child(label)
	root.add_child(view)
	await process_frame
	await RenderingServer.frame_post_draw
	var img := view.get_texture().get_image()
	img.convert(Image.FORMAT_RGBA8)
	view.queue_free()
	return img
