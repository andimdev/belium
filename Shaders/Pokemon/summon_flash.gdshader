// Destello blanco de la aparición del Pokémon (PokemonSummonEffect3D) y chispas que suelta.
// Quad que mira siempre a la cámara: núcleo blanco, halo suave con un toque rojo de la Poké Ball y destellos en
// estrella (4 rayos largos + 4 cortos en diagonal) que giran despacio.
// Las chispas usan el mismo shader con `rays = 0` y su opacidad en COLOR.a (CpuParticles3D).
// Oclusión blanda: lo que esté claramente delante (el jugador, una casa) lo tapa, pero el suelo que cruza el quad no
// lo corta (se compara con la profundidad de la escena con un margen de `occlusion_bias` metros).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
uniform float occlusion_bias : hint_range(0.0, 4.0) = 0.9;

uniform float intensity : hint_range(0.0, 4.0) = 1.0;
// Cuánto pesan los rayos en estrella (0 = solo un punto de luz).
uniform float rays : hint_range(0.0, 2.0) = 1.0;
uniform float rays_rotation = 0.0;
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 halo_color : source_color = vec4(1.0, 0.78, 0.76, 1.0);

void vertex() {
	// Billboard conservando la escala del nodo (o de la partícula).
	float s = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float core = exp(-r * r * 22.0);
	float halo = exp(-r * r * 5.0) * 0.32;
	float ang = atan(p.y, p.x) + rays_rotation;
	float long_rays = pow(abs(cos(ang * 2.0)), 80.0) * exp(-r * 2.4);
	float short_rays = pow(abs(cos(ang * 2.0 + 0.7854)), 140.0) * exp(-r * 4.5) * 0.55;
	float star = (long_rays + short_rays) * rays;
	float edge = 1.0 - smoothstep(0.82, 1.0, r);
	// Distancia a la escena en este píxel frente a la del destello (espacio de vista).
	float scene_depth = texture(depth_texture, SCREEN_UV).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY	// OpenGL: la profundidad va de -1 a 1
	scene_depth = scene_depth * 2.0 - 1.0;
#endif
	vec4 scene_view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	float scene_dist = -scene_view.z / scene_view.w;
	float visible = clamp((scene_dist - (-VERTEX.z - occlusion_bias)) / 0.35, 0.0, 1.0);
	float v = (core + halo + star) * edge * intensity * COLOR.a * visible;
	ALBEDO = mix(halo_color.rgb, core_color.rgb, clamp(core * 1.5 + star, 0.0, 1.0));
	ALPHA = clamp(v, 0.0, 1.0);
}
