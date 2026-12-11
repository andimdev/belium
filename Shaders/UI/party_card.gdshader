shader_type canvas_item;
// Fondo interior de una tarjeta del submenú Pokémon: rectángulo redondeado con degradado del color del tipo,
// una franja diagonal clara y versión en gris para un Pokémon debilitado. Lo usa PokemonPartyCard (C#).

uniform vec2 rect_size = vec2(288.0, 92.0);
uniform float corner_radius = 12.0;
uniform vec4 color_left : source_color = vec4(0.07, 0.11, 0.22, 1.0);
uniform vec4 color_right : source_color = vec4(0.20, 0.50, 0.95, 1.0);
uniform float band_strength = 0.10;
uniform float fainted = 0.0;
uniform float dim = 0.0;

float rounded_box(vec2 p, vec2 half_size, float r) {
	vec2 q = abs(p) - half_size + vec2(r);
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

void fragment() {
	vec2 px = UV * rect_size;
	float d = rounded_box(px - rect_size * 0.5, rect_size * 0.5, corner_radius);
	float alpha = clamp(0.5 - d, 0.0, 1.0);

	float t = smoothstep(0.18, 0.92, UV.x);
	vec3 col = mix(color_left.rgb, color_right.rgb, t);
	// Franja diagonal clara (como el brillo de las tarjetas de referencia).
	float diag = px.x - px.y * 0.55;
	float band = smoothstep(rect_size.x * 0.50, rect_size.x * 0.52, diag) * (1.0 - smoothstep(rect_size.x * 0.70, rect_size.x * 0.72, diag));
	col += band * band_strength;
	// Viñeta suave abajo.
	col *= mix(1.0, 0.82, smoothstep(0.55, 1.0, UV.y));

	float grey = dot(col, vec3(0.299, 0.587, 0.114));
	col = mix(col, vec3(grey * 0.75 + 0.08), fainted);
	col *= 1.0 - dim * 0.35;
	COLOR = vec4(col, alpha * COLOR.a);
}
