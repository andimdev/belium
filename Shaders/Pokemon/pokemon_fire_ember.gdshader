// Pavesas que saltan cuando el fuego de un Pokémon crepita: puntos incandescentes que titilan y se enfrían al subir.
// INSTANCE_CUSTOM: x = semilla, y = vida 0..1 (pokemon_fire_particles).
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 hot_color : source_color = vec4(1.0, 0.62, 0.25, 1.0);
uniform vec4 cold_color : source_color = vec4(1.0, 0.13, 0.05, 1.0);
uniform float energy : hint_range(0.0, 10.0) = 4.0;

varying float v_seed;
varying float v_age;

void vertex() {
	v_seed = INSTANCE_CUSTOM.x;
	v_age = INSTANCE_CUSTOM.y;
	float s = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
}

void fragment() {
	float d = length(UV * 2.0 - 1.0);
	float spot = pow(clamp(1.0 - d, 0.0, 1.0), 2.0);
	float flicker = 0.7 + 0.3 * sin(TIME * 40.0 + v_seed * 90.0);
	ALBEDO = mix(hot_color.rgb, cold_color.rgb, v_age) * energy * flicker;
	ALPHA = spot * (1.0 - smoothstep(0.5, 1.0, v_age));
}
