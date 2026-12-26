// Humo ligero del fuego de un Pokémon: volutas translúcidas que miran a la cámara, se ensanchan, se deshacen y se apagan.
// Recibe la luz de la escena (de noche es oscuro). INSTANCE_CUSTOM: x = semilla, y = vida 0..1 (pokemon_fire_particles).
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, shadows_disabled, specular_disabled, diffuse_lambert_wrap;

uniform vec4 smoke_color : source_color = vec4(0.36, 0.345, 0.34, 1.0);
/// Opacidad máxima de cada voluta.
uniform float opacity : hint_range(0.0, 1.0) = 0.3;
/// Resplandor de la llama en el humo recién salido.
uniform vec4 fire_glow : source_color = vec4(1.0, 0.4, 0.15, 1.0);
uniform float fire_glow_energy : hint_range(0.0, 2.0) = 0.05;

varying float v_seed;
varying float v_age;

float hash2(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash2(i), hash2(i + vec2(1, 0)), u.x), mix(hash2(i + vec2(0, 1)), hash2(i + vec2(1, 1)), u.x), u.y);
}

void vertex() {
	v_seed = INSTANCE_CUSTOM.x;
	v_age = INSTANCE_CUSTOM.y;
	float s = length(MODEL_MATRIX[0].xyz);
	float a = v_seed * TAU + (v_seed - 0.5) * 2.5 * v_age;
	VERTEX.xy = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a))) * VERTEX.xy;
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
}

void fragment() {
	vec2 c = UV * 2.0 - 1.0;
	vec2 q = UV * 3.0 + v_seed * 50.0;
	float n = value_noise(q + vec2(0.0, v_age * 1.5)) * 0.6 + value_noise(q * 2.3 - v_age) * 0.4;
	float puff = 1.0 - smoothstep(0.15, 1.0, length(c) + (n - 0.5) * 0.7);
	puff *= smoothstep(v_age * 0.55, v_age * 0.55 + 0.45, n + 0.25);
	puff *= 1.0 - smoothstep(0.65, 0.98, length(c));	// nunca llega al borde del cuadrado
	float life = smoothstep(0.0, 0.18, v_age) * (1.0 - smoothstep(0.35, 1.0, v_age));
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz + vec3(c.x, -c.y, 1.0) * 0.6);
	ALBEDO = smoke_color.rgb;
	EMISSION = fire_glow.rgb * fire_glow_energy * pow(1.0 - v_age, 6.0);
	ALPHA = puff * life * opacity;
}
