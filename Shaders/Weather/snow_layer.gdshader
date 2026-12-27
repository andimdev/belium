// Capa de nieve de las casas (nodos «Snow» de los GLB) con cantidad de 0 a 1. La nieve aparece en manchas ancladas al
// mundo, primero en lo que mira hacia arriba, hasta cubrir la capa entera. Lo lleva
// Source/Weather/Presentation/SnowMaterials.cs.
shader_type spatial;
render_mode cull_back, diffuse_burley;

uniform float amount : hint_range(0.0, 1.0) = 1.0;
uniform vec4 snow_color : source_color = vec4(0.93, 0.96, 0.99, 1.0);
uniform sampler2D snow_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_texture = false;
uniform float patch_size = 0.38; // metros

varying vec3 v_world;
varying vec3 v_up;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_up = normalize(MODEL_NORMAL_MATRIX * NORMAL);
}

float hash31(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

float value_noise(vec3 p) {
	vec3 cell = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float low = mix(mix(hash31(cell), hash31(cell + vec3(1.0, 0.0, 0.0)), f.x),
		mix(hash31(cell + vec3(0.0, 1.0, 0.0)), hash31(cell + vec3(1.0, 1.0, 0.0)), f.x), f.y);
	float high = mix(mix(hash31(cell + vec3(0.0, 0.0, 1.0)), hash31(cell + vec3(1.0, 0.0, 1.0)), f.x),
		mix(hash31(cell + vec3(0.0, 1.0, 1.0)), hash31(cell + vec3(1.0)), f.x), f.y);
	return mix(low, high, f.z);
}

void fragment() {
	vec3 p = v_world / patch_size;
	float noise = value_noise(p) * 0.6 + value_noise(p * 2.7 + 5.3) * 0.27 + value_noise(p * 7.1) * 0.13;
	float facing = clamp(normalize(v_up).y, 0.0, 1.0);
	// 0 = lo primero que se cubre, 1 = lo último.
	float turn = clamp((noise - 0.2) / 0.6, 0.0, 1.0) * 0.22 + (1.0 - facing) * 0.78;
	if (turn > amount * 1.02) {
		discard;
	}
	// El borde de cada mancha es más fino y deja ver algo de lo que hay debajo.
	float thin = 1.0 - smoothstep(0.0, 0.12, amount * 1.02 - turn);
	vec3 color = snow_color.rgb;
	if (use_texture) {
		color *= texture(snow_texture, UV).rgb;
	}
	ALBEDO = color * (1.0 - 0.12 * thin * (1.0 - amount));
	ROUGHNESS = 0.85;
	SPECULAR = 0.3;
}
