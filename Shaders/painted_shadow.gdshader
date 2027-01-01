shader_type spatial;
// Sombra suave pintada en el suelo: la de los faroles en OpenGL (Source/Graphics/PaintedLampShadows3D.cs). UV.y = 0 es el lado del farol.
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

instance uniform float strength = 0.0;
instance uniform float tail = 0.0;	// 0 = mancha redonda; 1 = tira que nace entera junto al farol y se apaga al alejarse

void fragment() {
	vec2 centered = UV * 2.0 - 1.0;
	float round_shape = 1.0 - smoothstep(0.25, 1.0, length(centered));
	float side = 1.0 - smoothstep(0.35, 1.0, abs(centered.x));
	float strip = side * smoothstep(0.0, 0.04, UV.y) * (1.0 - smoothstep(0.25, 1.0, UV.y));
	ALBEDO = vec3(0.01);	// con 0 el tonemap de OpenGL da un valor no válido y la sombra sale negra del todo
	ALPHA = strength * mix(round_shape, strip, tail);
}
