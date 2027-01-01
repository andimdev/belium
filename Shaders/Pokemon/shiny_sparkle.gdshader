// Estrellas del brillo shiny (PokemonShinySparkle3D), al estilo de Pokémon Escarlata/Púrpura.
// Quad que mira siempre a la cámara: estrella de 4 puntas larga y fina (horizontal + vertical), 4 puntas cortas en
// diagonal, núcleo blanco y halo suave del color de la estrella. Cada estrella es un MeshInstance3D con el mismo
// material; su brillo, giro y color van en parámetros de instancia (SetInstanceShaderParameter).
// El polvo brillante (CpuParticles3D) usa el mismo shader con su opacidad en COLOR.a.
// Oclusión blanda como summon_flash: lo que esté claramente delante la tapa, el suelo que cruza el quad no la corta.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
uniform float occlusion_bias : hint_range(0.0, 4.0) = 0.9;
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
// Finura de las puntas (más alto = más finas).
uniform float sharpness : hint_range(4.0, 400.0) = 120.0;

instance uniform float intensity = 0.0;
instance uniform float rotation = 0.0;
// Largo de las puntas diagonales respecto de las principales (0 = solo 4 puntas).
instance uniform float diagonal = 0.45;
instance uniform vec4 tint : source_color = vec4(0.8, 0.92, 1.0, 1.0);

void vertex() {
	float s = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float c = cos(rotation);
	float s = sin(rotation);
	p = mat2(vec2(c, s), vec2(-s, c)) * p;
	float r = length(p);
	// Puntas principales: muy finas cerca del eje y se apagan hacia la punta.
	float ax = abs(p.x);
	float ay = abs(p.y);
	float main_h = exp(-ay * ay * sharpness * 4.0 / max(1.0 - ax, 0.02)) * (1.0 - smoothstep(0.0, 1.0, ax));
	float main_v = exp(-ax * ax * sharpness * 4.0 / max(1.0 - ay, 0.02)) * (1.0 - smoothstep(0.0, 1.0, ay));
	vec2 q = vec2(p.x + p.y, p.x - p.y) * 0.70710678;
	float qx = abs(q.x);
	float qy = abs(q.y);
	float dl = max(diagonal, 0.001);
	float diag = (exp(-qy * qy * sharpness * 9.0) * (1.0 - smoothstep(0.0, dl, qx))
		+ exp(-qx * qx * sharpness * 9.0) * (1.0 - smoothstep(0.0, dl, qy))) * step(0.001, diagonal);
	float star = max(main_h, main_v) + diag * 0.7;
	float core = exp(-r * r * 90.0);
	float halo = exp(-r * r * 14.0) * 0.35;
	float edge = 1.0 - smoothstep(0.9, 1.0, max(ax, ay));
	float scene_depth = texture(depth_texture, SCREEN_UV).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY	// OpenGL: la profundidad va de -1 a 1
	scene_depth = scene_depth * 2.0 - 1.0;
#endif
	vec4 scene_view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_depth, 1.0);
	float scene_dist = -scene_view.z / scene_view.w;
	float visible = clamp((scene_dist - (-VERTEX.z - occlusion_bias)) / 0.35, 0.0, 1.0);
	float v = (star + core + halo) * edge * intensity * COLOR.a * visible;
	// Centro y puntas blancos; el color de la estrella en el halo y hacia las puntas.
	float white = clamp(core * 1.6 + star * (1.0 - r) * 1.4, 0.0, 1.0);
	ALBEDO = mix(tint.rgb, core_color.rgb, white);
	ALPHA = clamp(v, 0.0, 1.0);
}
