shader_type canvas_item;
// Fondo del modelo 3D en el panel derecho del submenú de cajas: degradado del color del tipo, cuadros en diagonal
// muy suaves y un suelo claro bajo el Pokémon. Lo usa BoxModelPanel (Source/UI/Boxes).

uniform vec2 rect_size = vec2(280.0, 360.0);
uniform vec4 color_top : source_color = vec4(0.10, 0.20, 0.45, 1.0);
uniform vec4 color_bottom : source_color = vec4(0.20, 0.50, 0.95, 1.0);
uniform float cell_px = 14.0;
uniform float check_strength = 0.035;
// Altura del suelo (0 = arriba, 1 = abajo).
uniform float floor_y = 0.86;
// Esquinas redondeadas, en píxeles.
uniform float corner_radius = 12.0;

void fragment() {
	vec2 px = UV * rect_size;
	vec3 col = mix(color_top.rgb, color_bottom.rgb, smoothstep(0.0, 1.0, UV.y));
	float check = mod(floor(px.x / cell_px) + floor(px.y / cell_px), 2.0);
	col += (check - 0.5) * 2.0 * check_strength;
	// Suelo: elipse de luz con el borde difuminado.
	vec2 p = (px - vec2(rect_size.x * 0.5, rect_size.y * floor_y)) / (vec2(0.46, 0.13) * rect_size.x);
	col += (1.0 - smoothstep(0.35, 1.0, length(p))) * 0.16;
	vec2 q = abs(px - rect_size * 0.5) - rect_size * 0.5 + corner_radius;
	float edge = length(max(q, vec2(0.0))) - corner_radius;
	COLOR = vec4(col, COLOR.a * (1.0 - smoothstep(-0.5, 0.5, edge)));
}
