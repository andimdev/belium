// Bruma medida desde el jugador: lo cercano se ve nítido y lo lejano se pierde en el color del aire. Pase de pantalla
// completa como cloud_shadows.gdshader: lee la profundidad de cada píxel. Bancos de niebla en dos capas que se mueven con
// el viento. Lo lleva Source/Weather/Presentation/HazeLayer.cs.
shader_type spatial;
render_mode blend_mix, unshaded, cull_disabled, depth_draw_never, depth_test_disabled, fog_disabled, shadows_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;

uniform vec3 focus;
uniform float start_distance = 10.0;
uniform float full_distance = 25.0;
uniform float density = 0.0; // cuánto tapa a partir de full_distance
uniform float veil = 0.0;    // cuánto vela también lo cercano
uniform vec2 drift;          // metros que ha movido el viento los bancos
uniform float grain = 0.0;   // arena: polvo fino que barre el aire en ráfagas
uniform vec2 grain_drift;    // metros que ha recorrido ese polvo
uniform vec3 haze_color = vec3(0.8);

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

float hash21(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float value_noise(vec2 p) {
	vec2 cell = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(cell), hash21(cell + vec2(1.0, 0.0)), f.x),
		mix(hash21(cell + vec2(0.0, 1.0)), hash21(cell + vec2(1.0, 1.0)), f.x), f.y);
}

// Polvo de una capa horizontal del aire, donde la cruza la mirada: grano fino (0-1) y ráfagas anchas.
float dust_layer(vec3 eye, vec3 seen, float height, vec2 moved, out float gusts) {
	vec3 ray = seen - eye;
	float slope = min(ray.y, -0.02 * length(ray));
	vec2 air = eye.xz + ray.xz * ((height - eye.y) / slope) - moved;
	gusts = smoothstep(0.35, 0.8, value_noise(air * 0.45) * 0.65 + value_noise(air * 1.3 + 31.0) * 0.35);
	float fine = value_noise(air * 11.0) * 0.5 + value_noise(air * 23.0 + 57.0) * 0.5;
	// Lejos el grano es menor que un píxel y chispearía.
	return mix(fine, 0.5, smoothstep(14.0, 32.0, distance(air + moved, focus.xz)));
}

void fragment() {
	float depth = textureLod(depth_tex, SCREEN_UV, 0.0).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	depth = depth * 2.0 - 1.0;
#else
	depth = max(depth, 0.00001);
#endif
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	vec3 world = (INV_VIEW_MATRIX * vec4(view.xyz / view.w, 1.0)).xyz;
	float far = distance(world, focus);
	vec2 ground = world.xz;
	float banks = value_noise((ground - drift) * 0.11) * 0.6 + value_noise((ground - drift * 1.7) * 0.27 + 17.0) * 0.4;
	// Los bancos adelantan o retrasan la bruma hasta un 20 %, y al fondo desaparecen.
	float thick = smoothstep(start_distance, full_distance, far * (0.8 + 0.4 * banks));
	ALBEDO = haze_color;
	float cover = density * thick + veil * (0.4 + 1.2 * banks) * (1.0 - thick);
	if (grain > 0.001) {
		// Dos capas de aire por encima del suelo, no pegadas a las cosas: el polvo pasa por delante de paredes y tejados.
		float gusts;
		float low = dust_layer(CAMERA_POSITION_WORLD, world, focus.y + 0.8, grain_drift, gusts);
		float gusts_high;
		float high = dust_layer(CAMERA_POSITION_WORLD, world, focus.y + 3.5, grain_drift * 1.3 + 40.0, gusts_high);
		float dust = (low + high) * 0.5;
		cover += grain * (0.16 * (gusts + gusts_high) * 0.5 + 0.5 * (dust - 0.5));
		ALBEDO *= mix(1.0, 0.8 + 0.4 * dust, grain);
	}
	ALPHA = clamp(cover, 0.0, 1.0);
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	ALPHA = pow(ALPHA, 0.6);	// se mezcla con el color final, no con la luz: sin esto la bruma apenas aclara el suelo
#endif
}
