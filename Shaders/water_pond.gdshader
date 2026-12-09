// Agua del estanque de Hojaverde (v5, rehecha desde cero el 2026-12-06). Todo el codigo esta en
// Shaders/Water/water_core.gdshaderinc; aqui solo se fija el caracter: agua quieta, casi un espejo, muy clara.
// Con viento fuerte se arruga y aparece algo de oleaje y una linea fina de espuma; en calma no se mueve casi nada.
// La inercia del oleaje la pone WaterSurface3D (C#) en el nodo LeaftownPondWater.

#define W_CLARITY 1.25
#define W_DEPTH_SCALE 1.8
#define W_SCATTER 0.9
#define W_REFRACTION 0.02
#define W_ROUGHNESS 0.02
#define W_CAUSTICS 0.22
#define W_CAUSTICS_SCALE 0.7

#define W_WAVE_HEIGHT 0.012
#define W_WAVE_LENGTH 1.4
#define W_CHOPPINESS 0.3
#define W_CHAOS 0.6
#define W_CHAOS_WIND 0.3
#define W_CALM_ENERGY 0.03
#define W_WIND_GAIN 0.14
#define W_WIND_CURVE 2.0
#define W_ENERGY_MAX 1.2

#define W_RIPPLE_SCALE 0.45
#define W_RIPPLE_STRENGTH 0.06
#define W_RIPPLE_SPEED 0.12
#define W_RIPPLE_CALM 0.05
#define W_RIPPLE_GAIN 0.5
#define W_GUST_PATCHES 0.75

#define W_GLINT_DENSITY 0.18
#define W_GLINT_CELL 0.05

#define W_FOAM_AMOUNT 0.4
#define W_FOAM_CALM 0.3
#define W_SHORE_FOAM_DEPTH 0.08
#define W_SURGE_REACH 0.2
#define W_SURGE_SPEED 0.12
#define W_FOAM_SCALE 0.14
#define W_WHITECAPS 0.0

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
