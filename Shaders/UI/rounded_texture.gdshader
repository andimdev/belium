shader_type canvas_item;
// Recorta una textura (p. ej. la tarjeta de tipo de Resources/Materials/types) con esquinas redondeadas y borde
// suavizado. Lo usa PartyTypeBadge (Source/UI/Pokemon/PartyWidgets.cs).

uniform vec2 rect_size = vec2(170.0, 37.0);
uniform float corner_radius = 14.0;

float rounded_box(vec2 p, vec2 half_size, float r) {
	vec2 q = abs(p) - half_size + vec2(r);
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

void fragment() {
	vec4 tex = texture(TEXTURE, UV) * COLOR;
	vec2 px = UV * rect_size;
	float d = rounded_box(px - rect_size * 0.5, rect_size * 0.5, corner_radius);
	tex.a *= clamp(0.5 - d, 0.0, 1.0);
	COLOR = tex;
}
