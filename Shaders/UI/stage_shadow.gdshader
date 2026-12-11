shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
// Sombra de contacto bajo el Pokémon del submenú (disco con borde difuminado).

uniform vec4 shadow_color : source_color = vec4(0.02, 0.03, 0.08, 0.55);

void fragment() {
	float r = length(UV - vec2(0.5)) * 2.0;
	float a = 1.0 - smoothstep(0.35, 1.0, r);
	ALBEDO = shadow_color.rgb;
	ALPHA = shadow_color.a * a;
}
