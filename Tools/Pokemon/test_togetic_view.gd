extends SceneTree
## Prueba: Togetic (pm0176, modelo de otra generación con clips renombrados) carga en PokemonView3D.
##   GODOT --headless --path . -s res://Tools/Pokemon/test_togetic_view.gd
## Togetic está en la Caja 1 (el equipo está lleno), así que se prueba el nodo de vista, no el seguidor.

const VIEW_SCRIPT := "res://Source/Pokemon/PokemonView3D.cs"
const ROLE_CLIPS := [
	"defaultwait01_loop", "battlewait01_loop", "walk01_loop", "run01_loop", "sleep01_start", "sleep01_loop",
	"sleep01_end", "eat01_start", "eat01_loop", "eat01_end", "roar01", "attack01", "rangeattack01", "damage01",
	"down01", "glad01", "hate01", "eye01", "mouth01",
]
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(60.0).timeout.connect(func():
		print("Togetic: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _run() -> void:
	var view := (load(VIEW_SCRIPT) as Script).new() as Node3D
	root.add_child(view)
	view.set(&"SpeciesId", "pm0176")
	for i in 600:
		if view.get(&"Model") != null and not bool(view.get(&"IsLoading")):
			break
		await process_frame
	_check(view.get(&"Model") != null, "carga el modelo pm0176.glb")
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count >= 22, "trae las 22 animaciones (%d)" % count)
	var missing: Array[String] = []
	for clip in ROLE_CLIPS:
		if str(view.call(&"FindClip", clip)).is_empty():
			missing.append(clip)
	_check(missing.is_empty(), "todos los clips de los roles existen (faltan %s)" % [missing])
	var walk := str(view.call(&"FindClip", "walk01_loop"))
	print("  walk: ", walk)
	_check(walk.begins_with("pm0176_00_00_00030"), "nombres renombrados al formato pmXXXX_00_00 (%s)" % walk)
	_check(anims.get_animation(walk).loop_mode != Animation.LOOP_NONE, "walk en bucle")
	_check(anims.get_animation(str(view.call(&"FindClip", "defaultwait01_loop"))).loop_mode != Animation.LOOP_NONE, "wait en bucle")
	var walk_len := anims.get_animation(walk).length
	print("  walk dura %.2f s" % walk_len)
	_check(absf(walk_len - 53.0 / 30.0) < 0.1, "exportado a 30 fps (walk %.2f s)" % walk_len)
	_check(bool(view.call(&"PlayAction", "walk")), "reproduce el rol walk")
	await create_timer(0.3).timeout
	_check(str(view.get(&"CurrentAction")) == "walk", "acción actual walk (%s)" % view.get(&"CurrentAction"))
	_check(bool(view.call(&"PlayAction", "roar")), "reproduce el rol roar")
	view.queue_free()
	await process_frame
	print("Togetic: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
