// Llama de los Pokémon de fuego (material `fire` de los .blend, p. ej. la cola de pm0004).
//
// La malla del modelo da la silueta; aquí se le da vida:
//   vértices  → las lenguas se mecen, se estiran y se deforman, más cuanto más cerca de la punta;
//   heat      → «temperatura» de cada píxel: alta en la base y el centro, baja en la punta y el borde, rota por un ruido que sube;
//   color     → rojo oscuro, outer_color, inner_color y núcleo casi blanco según heat (nunca negro);
//   alfa      → donde heat es baja la llama se deshace;
//   crepitar  → chasquidos irregulares que la avivan y la estiran un instante.
//
// El humo, las pavesas y la luz los añade solo PokemonFlame3D (C#) a todo modelo que use este shader.
// UV de la malla: V = 0 en la punta y 1 en la base (flame_uv_row corrige las que vienen en otra fila, p. ej. pm0006); U da la vuelta a la llama (sin costura).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_opaque, cull_back, shadows_disabled;

group_uniforms textures;
uniform sampler2D albedo_texture : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
/// Máscara *_lym.png: R = punta (outer), G = base (inner). Datos, no color.
uniform sampler2D layer_mask : hint_default_black, filter_linear_mipmap, repeat_enable;

group_uniforms colors;
/// Color de las lenguas y la punta. Los colores y energías salen del .blend (build_pokemon_assets.py).
uniform vec4 outer_color : source_color = vec4(1.0, 0.13, 0.05, 1.0);
uniform float outer_energy : hint_range(0.0, 8.0) = 5.0;
/// Color del cuerpo de la llama.
uniform vec4 inner_color : source_color = vec4(1.0, 0.48, 0.23, 1.0);
uniform float inner_energy : hint_range(0.0, 8.0) = 4.0;
/// Brillo de toda la llama, tal como viene de Blender.
uniform float energy : hint_range(0.0, 8.0) = 3.0;
/// Ajuste de ese brillo al tonemap del juego (más alto = más amarilla y con más halo).
uniform float exposure : hint_range(0.0, 1.0) = 0.24;
/// Color del núcleo, lo más caliente. En una llama azul o morada, un tono claro de ese color.
uniform vec4 core_color : source_color = vec4(1.0, 0.9, 0.58, 1.0);

group_uniforms movement;
/// Cuánto crece la malla de la llama (0 = la del modelo): a la distancia del juego la original casi no se ve.
uniform float grow : hint_range(0.0, 1.0) = 0.35;
/// Tamaño del ruido: más alto, lenguas más finas.
uniform float noise_scale : hint_range(0.5, 20.0) = 4.8;
/// Largos de llama por segundo que suben las lenguas.
uniform float rise_speed : hint_range(0.0, 8.0) = 2.4;
/// Cambio de forma por segundo.
uniform float morph_speed : hint_range(0.0, 4.0) = 0.24;
/// Balanceo de la punta (en largos de llama).
uniform float sway : hint_range(0.0, 0.6) = 0.16;
/// Deformación de la silueta (en largos de llama).
uniform float lick : hint_range(0.0, 0.4) = 0.15;
/// Cuánto rompe el ruido el borde y la punta.
uniform float turbulence : hint_range(0.0, 2.0) = 1.15;
/// Fuerza de los chasquidos.
uniform float crackle_strength : hint_range(0.0, 2.0) = 1.0;

group_uniforms smoke;
/// Humo de esta llama (1 = el normal). Lo lee PokemonFlame3D: menos en una llama junto a la cara, para no taparla.
uniform float smoke_amount : hint_range(0.0, 1.0) = 1.0;
group_uniforms;

/// Alto de la llama en el espacio de la malla y desfase de tiempo (los pone PokemonFlame3D).
instance uniform float flame_size = 0.2;
instance uniform float flame_seed = 0.0;
/// Fila de la UV donde está la llama: pm0006 la trae en V de -2 a -1. Lo pone PokemonFlame3D.
instance uniform float flame_uv_row = 0.0;
/// Chasquido en curso (0..1): lo mueve PokemonFlame3D a la vez que las pavesas y la luz.
instance uniform float crackle = 0.0;

// El ruido se repite cada PERIOD celdas: así el desplazamiento se envuelve y no pierde precisión con horas de juego.
const float PERIOD = 289.0;

varying float v_crackle;

float hash1(float n) {
	return fract(sin(mod(n, PERIOD) * 127.1) * 43758.5453);
}

float noise1(float x) {
	float i = floor(x);
	float f = fract(x);
	return mix(hash1(i), hash1(i + 1.0), f * f * (3.0 - 2.0 * f)) * 2.0 - 1.0;
}

vec3 gradient(vec3 cell) {
	cell = mod(cell, PERIOD);
	cell = vec3(dot(cell, vec3(127.1, 311.7, 74.7)), dot(cell, vec3(269.5, 183.3, 246.1)), dot(cell, vec3(113.5, 271.9, 124.6)));
	return fract(sin(cell) * 43758.5453) * 2.0 - 1.0;
}

// Ruido de gradiente, aproximadamente entre -1 y 1.
float gradient_noise(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	vec3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	float x00 = mix(dot(gradient(i), f), dot(gradient(i + vec3(1, 0, 0)), f - vec3(1, 0, 0)), u.x);
	float x10 = mix(dot(gradient(i + vec3(0, 1, 0)), f - vec3(0, 1, 0)), dot(gradient(i + vec3(1, 1, 0)), f - vec3(1, 1, 0)), u.x);
	float x01 = mix(dot(gradient(i + vec3(0, 0, 1)), f - vec3(0, 0, 1)), dot(gradient(i + vec3(1, 0, 1)), f - vec3(1, 0, 1)), u.x);
	float x11 = mix(dot(gradient(i + vec3(0, 1, 1)), f - vec3(0, 1, 1)), dot(gradient(i + vec3(1, 1, 1)), f - vec3(1, 1, 1)), u.x);
	return mix(mix(x00, x10, u.y), mix(x01, x11, u.y), u.z);
}

// Punto del ruido: rodea la llama con U y la recorre con V.
vec3 noise_point(vec2 uv) {
	float around = uv.x * TAU;
	return vec3(0.5 + 0.5 * cos(around), 1.0 - uv.y, 0.5 + 0.5 * sin(around));
}

void vertex() {
	UV.y -= flame_uv_row;	// las texturas se repiten: el dibujo no cambia
	float t = TIME + flame_seed;
	float along = 1.0 - UV.y;
	float k = along * along;
	v_crackle = (crackle + 0.25 * noise1(t * 13.0)) * crackle_strength;

	vec2 bend = vec2(noise1(t * 2.3), noise1(t * 2.7 + 71.0)) + 0.45 * vec2(noise1(t * 6.1 + 13.0), noise1(t * 6.7 + 137.0));
	vec3 p = noise_point(UV) * vec3(2.2, 2.6, 2.2);
	p.y -= mod(t * rise_speed * 1.4, PERIOD);
	VERTEX += NORMAL * grow * 0.22 * smoothstep(0.0, 0.3, along) * (1.0 - 0.6 * along) * flame_size;
	VERTEX.y += grow * along * flame_size;
	VERTEX.xz += bend * sway * k * flame_size;
	VERTEX += NORMAL * gradient_noise(p) * lick * (0.25 + along) * flame_size;
	VERTEX.y += (v_crackle * 0.10 + 0.05 * noise1(t * 4.3 + 7.0)) * k * flame_size;
}

void fragment() {
	float t = TIME + flame_seed;
	float along = 1.0 - UV.y;
	vec2 mask = texture(layer_mask, UV).rg;

	// Lenguas alargadas hacia arriba; una capa lenta deforma a la rápida para que se retuerzan.
	vec3 p = noise_point(UV) * noise_scale * vec3(0.8, 0.42, 0.8);
	float up = mod(t * rise_speed * noise_scale * 0.42, PERIOD);
	float morph = mod(t * morph_speed * 4.0, PERIOD);
	float warp = gradient_noise(p * 0.7 + vec3(morph, -up * 0.6, 5.3));
	p += vec3(warp * 0.7 + morph, -up, warp * 0.7);
	float n = gradient_noise(p) + 0.5 * gradient_noise(p * 2.03 + vec3(17.3, -up, 3.1)) + 0.25 * gradient_noise(p * 4.1 + vec3(41.9, -up * 2.0, 9.7));

	float facing = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float heat = mix(1.0, 0.42, smoothstep(0.05, 0.95, along)) * mix(0.3, 1.0, smoothstep(0.0, 0.75, facing));
	heat += (mask.g - mask.r) * 0.12;
	heat += n * turbulence * mix(0.35, 0.7, along) * mix(1.4, 1.0, facing);
	heat += v_crackle * 0.10;

	vec3 outer = outer_color.rgb * outer_energy;
	vec3 inner = inner_color.rgb * inner_energy;
	vec3 core = core_color.rgb * max(inner.r, max(inner.g, inner.b)) * 0.8;
	vec3 color = mix(outer * 0.45, outer, smoothstep(0.05, 0.3, heat));
	color = mix(color, inner, smoothstep(0.38, 0.92, heat));
	color = mix(color, core, smoothstep(0.95, 1.45, heat));
	color *= texture(albedo_texture, UV).rgb;

	ALBEDO = color * energy * exposure * (1.0 + 0.3 * v_crackle);
	// La base queda siempre opaca: sin huecos donde nace del cuerpo.
	ALPHA = max(smoothstep(0.08, 0.34, heat), 1.0 - smoothstep(0.04, 0.22, along));
}
