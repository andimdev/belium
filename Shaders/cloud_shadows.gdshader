// Sombras de nubes de Belium.
// Pase de pantalla completa (igual que la niebla de Sky3D): reconstruye la posicion de cada pixel
// desde el depth buffer, lanza un rayo hacia el sol o la luna hasta la capa de nubes y evalua ahi
// la MISMA densidad de cumulus que dibuja SkyMaterial.gdshader (mismo ruido, cobertura, grosor,
// absorcion y viento). El resultado multiplica la imagen, asi que afecta a todo lo que se ve:
// terreno, casas, arboles, hierba, personaje y el estanque (sin tocar su shader).
// Los uniforms los copia cada frame Scripts/World/cloud_shadows_3d.gd desde Sky3D.
shader_type spatial;
render_mode blend_mul, unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled, shadows_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
#if CURRENT_RENDERER == RENDERER_FORWARD_PLUS
uniform sampler2D normal_tex : hint_normal_roughness_texture, filter_nearest, repeat_disable;
#endif

// --- Copiado de Sky3D (no editar a mano: lo escribe el script) ---
uniform bool cumulus_visible = true;
uniform float cumulus_coverage = 0.55;
uniform float cumulus_thickness = 0.0243;
uniform float cumulus_absorption = 2.0;
uniform float cumulus_noise_freq = 2.7;
uniform float cumulus_size = 0.5;
uniform vec2 cumulus_position = vec2(0.0); // viento de las sombras (sigue al de Sky3D)
uniform sampler2D cumulus_texture : filter_linear_mipmap, repeat_enable;

uniform bool cirrus_visible = true;
uniform float cirrus_coverage = 0.5;
uniform float cirrus_thickness = 1.7;
uniform vec2 cirrus_uv = vec2(0.16, 0.11);
uniform vec2 cirrus_position1 = vec2(0.0);
uniform vec2 cirrus_position2 = vec2(0.0);
uniform sampler2D cirrus_texture : filter_linear_mipmap, repeat_enable;

// Direccion HACIA el astro (basis.z de la DirectionalLight3D) y su peso 0..1.
uniform vec3 sun_direction = vec3(0.0, 1.0, 0.0);
uniform vec3 moon_direction = vec3(0.0, -1.0, 0.0);
uniform float sun_weight = 1.0;
uniform float moon_weight = 0.0;

// --- Ajustes artisticos (los expone el script) ---
uniform float cloud_altitude = 60.0;      // metros: altura de la capa de nubes sobre y = 0
uniform float pattern_scale = 2.0;        // >1 nubes mas pequenas en el suelo, <1 mas grandes
uniform float day_strength = 0.50;        // oscurecimiento maximo de dia (0..1)
uniform float night_strength = 0.30;      // oscurecimiento maximo con luz de luna
uniform vec4 shadow_tint : source_color = vec4(0.52, 0.60, 0.80, 1.0); // color de la sombra (frio = estilo animado)
uniform float stylize = 0.70;             // 0 = sombra realista difusa, 1 = mancha limpia de dibujo animado
uniform float edge_low = 0.12;            // donde empieza el borde de la mancha
uniform float edge_high = 0.62;           // donde la mancha ya es solida
uniform float cirrus_strength = 0.12;     // velo muy suave de los cirros
uniform float cirrus_altitude_mult = 4.0; // los cirros estan mas altos que los cumulos
uniform float back_face_strength = 0.35;  // cuanto oscurece caras que no miran al astro (personaje, paredes)
uniform float max_distance = 400.0;       // mas alla se desvanece
uniform bool debug_mask = false;          // morado = donde cae sombra; amarillo = no hay sol ni luna activos

#include "res://addons/sky_3d/shaders/Common.gdshaderinc"
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
#include "res://Shaders/compatibility_output.gdshaderinc"
#endif

const int SHADOW_STEPS = 5;               // Sky3D usa 10 para el cielo; 5 bastan para la sombra
const float SKY_STEPS = 10.0;
const float CLOUD_BASE = 500.0;           // radio de la cupula de Sky3D (cenit de la capa)
const float CLOUD_HEIGHT_UNITS = 50.0;    // altura de la capa sobre la camara en la cupula (500 - 450)

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

// ---- Copia exacta del ruido de cumulus de SkyMaterial.gdshader ----
float sample_cumulus_noise(vec3 p) {
	vec3 pos = vec3(p * 0.01);
	pos.z *= 256.0;
	vec2 offset = vec2(0.317, 0.123);
	vec4 uv = vec4(0.0);
	uv.xy = pos.xy + offset * floor(pos.z);
	uv.zw = uv.xy + offset;
	float x1 = textureLod(cumulus_texture, uv.xy, 0.0).r;
	float x2 = textureLod(cumulus_texture, uv.zw, 0.0).r;
	return mix(x1, x2, fract(pos.z));
}

float calc_cumulus_fbm(vec3 p, float l) {
	float ret;
	ret = 0.51749673 * sample_cumulus_noise(p);
	p *= l;
	ret += 0.25584929 * sample_cumulus_noise(p);
	p *= l;
	ret += 0.12527603 * sample_cumulus_noise(p);
	p *= l;
	ret += 0.06255931 * sample_cumulus_noise(p);
	return ret;
}

float map_range(float value, float from_min, float from_max, float to_min, float to_max) {
	return to_min + (value - from_min) * (to_max - to_min) / (from_max - from_min);
}

float calc_cumulus_density(vec3 p, vec3 offset, float t) {
	vec3 pos = p * 0.0212242 - offset;
	float dens = calc_cumulus_fbm(pos, cumulus_noise_freq);
	dens += dens;
	float cov = 1.0 - cumulus_coverage;
	cov = smoothstep(0.00, (cov * 3.5) + t, dens);
	dens *= cov;
	dens = map_range(dens, 1.0 - cov, 1.0, 0.0, 1.0);
	return clamp_to_unit(dens);
}

float calc_cirrus_density(vec2 p) {
	float a = textureLod(cirrus_texture, p * cirrus_uv + cirrus_position1, 0.0).r;
	float b = textureLod(cirrus_texture, p * cirrus_uv + cirrus_position2, 0.0).r;
	return clamp_to_unit((a + b) * 0.5 - (1.0 - cirrus_coverage));
}
// -------------------------------------------------------------------

// Opacidad de las nubes que tapan al astro visto desde el punto P (0 = cielo libre, 1 = nube densa).
float cloud_occlusion(vec3 P, vec3 L) {
	float ly = max(L.y, 0.06);
	vec3 rd = vec3(L.x, ly, L.z);
	float occ = 0.0;

	if (cumulus_visible) {
		// Punto donde el rayo P -> astro cruza la capa de nubes.
		float t = max(cloud_altitude - P.y, 0.0) / ly;
		vec2 c = P.xz + rd.xz * t;
		// Mundo -> espacio de la cupula de Sky3D. En el origen coincide exactamente con lo que se ve
		// en el cielo mirando hacia el sol: la nube que tapa al sol es la que da sombra a tus pies.
		float k = CLOUD_HEIGHT_UNITS / max(cloud_altitude, 1.0) * pattern_scale;
		vec3 pos = vec3(c.x * k, CLOUD_BASE, c.y * k) * cumulus_size;
		vec3 wind = -vec3(cumulus_position.x, 0.0, cumulus_position.y);
		float march_step = SKY_STEPS * cumulus_thickness * (SKY_STEPS / float(SHADOW_STEPS));
		vec3 dir_step = rd / ly * march_step;
		float a = 0.0;
		for (int i = 0; i < SHADOW_STEPS; i++) {
			float h = float(i) / float(SHADOW_STEPS);
			float density = calc_cumulus_density(pos, wind, h);
			float sh = clamp_to_unit(exp(-cumulus_absorption * density * march_step));
			a += (1.0 - sh) * (1.0 - a);
			pos += dir_step;
		}
		occ = a;
	}

	// Estilo: mezcla entre la opacidad real y una mancha de borde limpio.
	float styl = smoothstep(edge_low, edge_high, occ);
	occ = mix(occ, styl, stylize);

	if (cirrus_visible && cirrus_strength > 0.0) {
		float ch = cloud_altitude * cirrus_altitude_mult;
		float tc = max(ch - P.y, 0.0) / ly;
		vec2 cp = (P.xz + rd.xz * tc) / ch;
		float cd = clamp_to_unit(calc_cirrus_density(cp) * cirrus_thickness);
		occ = max(occ, cd * cirrus_strength);
	}

	// Astro muy bajo: la proyeccion se estira hasta el infinito, se apaga suavemente.
	occ *= smoothstep(0.02, 0.18, L.y);
	return clamp_to_unit(occ);
}

void fragment() {
	float depth = textureLod(depth_tex, SCREEN_UV, 0.0).r;
	// Reverse-Z (Forward+): 0 = cielo. El cielo ya dibuja sus propias nubes.
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	if (depth >= 0.9999999) { discard; }
	depth = depth * 2.0 - 1.0;
#else
	if (depth <= 1e-7) {
		discard;
	}
#endif
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	view.xyz /= view.w;
	vec3 P = (INV_VIEW_MATRIX * vec4(view.xyz, 1.0)).xyz;

	// En OpenGL no hay normales de pantalla: todo cuenta como suelo.
	vec3 N = vec3(0.0, 1.0, 0.0);
#if CURRENT_RENDERER == RENDERER_FORWARD_PLUS
	vec3 n_view = textureLod(normal_tex, SCREEN_UV, 0.0).xyz * 2.0 - 1.0;
	if (dot(n_view, n_view) > 0.25) {
		N = normalize((INV_VIEW_MATRIX * vec4(n_view, 0.0)).xyz);
	}
#endif

	float shade = 0.0;
	float raw = 0.0;
	if (sun_weight > 0.001) {
		float facing = mix(back_face_strength, 1.0, smoothstep(-0.05, 0.35, dot(N, sun_direction)));
		float o = cloud_occlusion(P, sun_direction);
		raw = max(raw, o);
		shade += o * sun_weight * day_strength * facing;
	}
	if (moon_weight > 0.001) {
		float facing = mix(back_face_strength, 1.0, smoothstep(-0.05, 0.35, dot(N, moon_direction)));
		float o = cloud_occlusion(P, moon_direction);
		raw = max(raw, o);
		shade += o * moon_weight * night_strength * facing;
	}
	if (debug_mask) {
		ALBEDO = (sun_weight + moon_weight) <= 0.001 ? vec3(1.0, 1.0, 0.25) : mix(vec3(1.0), vec3(1.0, 0.1, 1.0), raw);
	} else {

	float dist = length(view.xyz);
	shade *= 1.0 - smoothstep(max_distance * 0.7, max_distance, dist);
	shade = clamp(shade, 0.0, 0.95);

	// shade = cuanto baja el brillo (0..1); shadow_tint solo le da el tono (frio y suave).
	vec3 tint_dir = (vec3(1.0) - shadow_tint.rgb) / max(1.0 - dot(shadow_tint.rgb, vec3(1.0 / 3.0)), 0.05);
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	tint_dir = mix(vec3(1.0), tint_dir, 0.4);	// sobre el color final, el mismo tono se ve mucho mas azul
#endif
	ALBEDO = clamp(vec3(1.0) - shade * tint_dir, vec3(0.0), vec3(1.0));
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	ALBEDO = multiply_light(ALBEDO);
#endif
	}
}
