// Agua del Lago Veraz (v5, rehecha desde cero el 2026-12-06). Todo el codigo esta en
// Shaders/Water/water_core.gdshaderinc; aqui solo se fija el caracter: masa de agua grande en campo abierto, con oleaje
// irregular, espuma donde el agua golpea la orilla y crestas blancas cuando el viento sube.
// La espuma nace de la profundidad real (no de un contorno dibujado), asi sigue la forma del lago sola.
// La inercia del oleaje la pone WaterSurface3D (C#) en el nodo LakeVerityWater.

#define W_CLARITY 1.0
#define W_DEPTH_SCALE 1.5
#define W_SCATTER 1.0
#define W_REFRACTION 0.04
#define W_ROUGHNESS 0.04
#define W_CAUSTICS 0.4
#define W_CAUSTICS_SCALE 0.95

#define W_WAVE_HEIGHT 0.11
#define W_WAVE_LENGTH 5.5
#define W_CHOPPINESS 0.65
#define W_CHAOS 0.72
#define W_CHAOS_WIND 0.28
#define W_CALM_ENERGY 0.08
#define W_WIND_GAIN 0.38
#define W_WIND_CURVE 2.0
#define W_ENERGY_MAX 2.2

#define W_RIPPLE_SCALE 0.8
#define W_RIPPLE_STRENGTH 0.10
#define W_RIPPLE_SPEED 0.16
#define W_RIPPLE_CALM 0.1
#define W_RIPPLE_GAIN 0.45
#define W_GUST_PATCHES 0.6

#define W_GLINT_DENSITY 0.4
#define W_GLINT_CELL 0.07

#define W_FOAM_AMOUNT 1.7
#define W_FOAM_CALM 1.0
#define W_SHORE_FOAM_DEPTH 0.42
#define W_SURGE_REACH 2.1
#define W_SURGE_SPACING 0.38
#define W_SURGE_SPEED 0.15
#define W_FOAM_SCALE 0.22
#define W_WHITECAPS 1.1

shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

#include "res://Shaders/Water/water_core.gdshaderinc"

varying vec3 w_rest;
varying vec4 w_amp0;
varying vec4 w_amp1;
varying vec2 w_warp_off;
varying vec4 w_glint;

void vertex() {
	vec3 rest;
	vec4 amp0;
	vec4 amp1;
	vec2 warp_off;
	w_vertex_displace(VERTEX, MODEL_MATRIX, rest, amp0, amp1, warp_off);
	w_rest = rest;
	w_amp0 = amp0;
	w_amp1 = amp1;
	w_warp_off = warp_off;
}

void fragment() {
	vec3 albedo;
	vec3 emission;
	vec3 normal_v;
	float rough;
	float spec;
	vec4 glint;
	w_fragment(w_rest, w_amp0, w_amp1, w_warp_off, SCREEN_UV, VERTEX, VIEW, VIEW_MATRIX, INV_VIEW_MATRIX, INV_PROJECTION_MATRIX,
		albedo, emission, normal_v, rough, spec, glint);
	w_glint = glint;
	ALBEDO = albedo;
	EMISSION = emission;
	NORMAL = normal_v;
	ROUGHNESS = rough;
	SPECULAR = spec;
	METALLIC = 0.0;
}

void light() {
	w_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, ATTENUATION, ROUGHNESS, w_glint, DIFFUSE_LIGHT, SPECULAR_LIGHT);
}
