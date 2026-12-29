extends SceneTree
## Prueba: Starly, Staravia, Staraptor y Mega-Staraptor enseñan un solo juego de alas (hide_folded_wings.py; Docs/pokemon_3d.md §Partes duplicadas).
##   GODOT --headless --fixed-fps 60 --path . -s res://Tools/Pokemon/test_wing_swap.gd [-- pm0398_51 [--trace]]
## 1) Todos los clips (de los dos sexos, si difieren), fotograma a fotograma: a cada lado se ven las alas abiertas o las cerradas, nunca las dos ni ninguna.
## 2) Los cambios de clip con sus mezclas reales (salto de desnivel, batalla y vuelta a reposo): el cruce es breve y al final quedan las cerradas.
## No toca la partida.

const WINGS := {	# huesos de las abiertas y de las cerradas, sin left_/right_
	"pm0396": [["wing_01", "wing_02", "wing_03", "wing_04"], ["feeler_01"]],
	"pm0397": [["wing_01"], ["feeler_01", "feeler_02", "feeler_03"]],
	"pm0398": [["wing_a_01", "wing_a_02", "wing_a_03", "wing_a_04"], ["wing_b_01"]],
	"pm0398_51": [["arm_01", "arm_02", "hand", "horn_a_01", "horn_b_01", "horn_c_01", "horn_d_01", "horn_e_01", "claw_a", "claw_b", "claw_c"], ["wing_01"]],
}
const CLIPS := {"pm0398_51": 89}	# los demás, 59 por sexo
const VISIBLE := 0.5
const CROSS_FRAMES := 3	# fotogramas seguidos, como mucho, con las dos o ninguna en la mezcla entre clips

var _ok := 0
var _fail := 0
var _skeleton: Skeleton3D
var _bones: Array = []	# por lado: [abiertas, cerradas], en índices de hueso
var _trace := false


func _initialize() -> void:
	_run.call_deferred()


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _size(bones: Array) -> float:
	var size := 0.0
	for bone: int in bones:
		var s := _skeleton.get_bone_global_pose(bone).basis.get_scale().abs()
		size = maxf(size, maxf(s.x, maxf(s.y, s.z)))
	return size


## Lado → [tamaño de las abiertas, tamaño de las cerradas].
func _sizes() -> Array:
	return _bones.map(func(side: Array): return side.map(_size))


func _wrong(sizes: Array) -> bool:
	return sizes.any(func(s: Array): return (s[0] > VISIBLE) == (s[1] > VISIBLE))


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	_trace = "--trace" in args
	for species: String in WINGS:
		if args.is_empty() or args[0].begins_with("--") or args[0] == species:
			for gender: String in (["male"] if "_" in species else ["male", "female"]):
				await _test(species, gender)
	print("Alas: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 and _ok > 0 else 1)


func _test(species: String, gender: String) -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"Gender", gender)
	root.add_child(view)
	view.call(&"ShowSpecies", species.get_slice("_", 0), int(species.get_slice("_", 1)) if "_" in species else 0)
	await process_frame
	for sk: Skeleton3D in view.find_children("*", "Skeleton3D", true, false):
		if sk.is_visible_in_tree():
			_skeleton = sk
	_bones = ["left_", "right_"].map(func(side: String):
		return WINGS[species].map(func(names: Array): return names.map(func(n: String): return _skeleton.find_bone(side + n))))
	_check(not str(_bones).contains("-1"), "%s %s: están sus huesos" % [species, gender])
	var anims := view.get(&"Animations") as AnimationPlayer
	_check_clips(anims, species + "_00_" if "_" in species else "%s_0%d_" % [species, 1 if gender == "female" else 0], species)
	await _check_blends(view, "%s %s" % [species, gender])
	view.queue_free()
	await process_frame


func _check_clips(anims: AnimationPlayer, prefix: String, species: String) -> void:
	var clips := 0
	var frames := 0
	for clip in anims.get_animation_list():
		if not clip.begins_with(prefix):
			continue
		clips += 1
		var animation := anims.get_animation(clip)
		var tracks := {}
		for t in animation.get_track_count():
			if animation.track_get_type(t) == Animation.TYPE_SCALE_3D:
				tracks[animation.track_get_path(t).get_concatenated_subnames()] = true
		for names: Array in WINGS[species]:
			for bone: String in names:
				_check(tracks.has("left_" + bone) and tracks.has("right_" + bone), "%s: pista de escala de %s" % [clip, bone])
		anims.play(clip, 0.0)
		var bad := []
		for f in int(roundf(animation.length * 60.0)) + 1:
			anims.seek(minf(f / 60.0, animation.length), true)
			frames += 1
			if _wrong(_sizes()):
				bad.append(f)
		_check(bad.is_empty(), "%s: las dos alas o ninguna en %s" % [clip, bad])
	_check(clips == CLIPS.get(species, 59), "%s: %d clips (%d)" % [prefix, CLIPS.get(species, 59), clips])
	print("  %s: %d clips, %d fotogramas" % [prefix, clips, frames])


func _check_blends(view: Node3D, label: String) -> void:
	# [rol, mezcla en segundos, fotogramas que dura]; «end» = fase final. Mezclas de PokemonFollower3D (MoveBlend, RiseBlend, FallBlend y LandBlend).
	var sequences := {
		"salto y sigue": [["walk", 0.0, 30], ["jump_up", 0.08, 16], ["jump_down", 0.12, 23], ["end", 0.06, 15], ["walk", 0.2, 40]],
		"salto y se para": [["wait", 0.0, 30], ["jump_up", 0.08, 16], ["jump_down", 0.12, 23], ["end", 0.06, 120], ["wait", 0.2, 30]],
		"corriendo": [["run", 0.0, 30], ["jump_up", 0.08, 16], ["jump_down", 0.12, 23], ["end", 0.06, 15], ["run", 0.2, 40]],
		"batalla": [["wait", 0.0, 30], ["wait_battle", 0.15, 60], ["attack_1", 0.15, 60], ["wait_battle", 0.15, 30], ["damage", 0.15, 40], ["wait", 0.15, 40]],
		"rugido y gestos": [["wait", 0.0, 20], ["roar", 0.15, 200], ["glad", 0.15, 160], ["hate", 0.15, 170], ["wait", 0.15, 30]],
	}
	if label.begins_with("pm0398_51"):	# la mega no tiene gestos: solo ruge
		sequences["rugido y gestos"] = [["wait", 0.0, 20], ["roar", 0.15, 200], ["wait", 0.15, 30]]
	for name: String in sequences:
		var run := 0
		var worst := 0
		var line := ""
		for step: Array in sequences[name]:
			if step[0] == "end":
				view.call(&"EndActionBlended", step[1])
			else:
				_check(bool(view.call(&"PlayActionBlended", step[0], step[1])), "%s, %s: tiene %s" % [label, name, step[0]])
			line += "\n     %s:" % step[0]
			for i: int in step[2]:
				await process_frame
				var sizes := _sizes()
				run = run + 1 if _wrong(sizes) else 0
				worst = maxi(worst, run)
				if i < 40:
					line += " %.2f/%.2f" % sizes[0]
		if _trace:
			print("   ", label, ", ", name, " (abiertas/cerradas):", line)
		print("  %s, %s: cruce de %d fotogramas" % [label, name, worst])
		_check(worst <= CROSS_FRAMES, "%s, %s: %d fotogramas seguidos con las dos o ninguna" % [label, name, worst])
		for s: Array in _sizes():
			_check(s[0] < 0.1 and s[1] > 0.95, "%s, %s: al final se ven las cerradas (%s)" % [label, name, s])
