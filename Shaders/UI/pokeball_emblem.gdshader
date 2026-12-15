shader_type canvas_item;

// Emblema de Poké Ball detrás del modelo del submenú Pokémon (Scenes/GUI/sub_menu_pokemon.tscn, nodo Emblem).
// Se dibuja de una sola vez como una forma unida (anillo exterior + franja + anillo interior): antes eran trazos
// translúcidos sueltos y donde se cruzaban se sumaba la opacidad (pliegues). Gira muy despacio.

uniform float rect_size = 400.0;	// lado del ColorRect en píxeles (lo pone PokemonPartyScreen.Layout)
uniform float line_px = 10.0;
uniform float spin_speed = 0.05;	// rad/s
uniform vec4 line_color : source_color = vec4(1.0, 1.0, 1.0, 0.16);
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 0.06);

void fragment() {
	vec2 p = (UV - 0.5) * rect_size;
	float half_line = line_px * 0.5;
	float outer = rect_size * 0.5 - half_line - 1.0;
	float inner = outer * 0.3;
	float angle = TIME * spin_speed;
	vec2 dir = vec2(cos(angle), sin(angle));
	float len = length(p);

	float d_outer = abs(len - outer);
	float d_inner = abs(len - inner);
	float along = abs(dot(p, dir));
	float across = abs(dot(p, vec2(-dir.y, dir.x)));
	float d_band = (along > inner && along < outer) ? across : 1e6;
	float d = min(min(d_outer, d_inner), d_band) - half_line;

	float aa = max(fwidth(d), 0.75);
	float line = 1.0 - smoothstep(-aa, aa, d);
	float core = 1.0 - smoothstep(-aa, aa, len - inner * 0.45);

	float alpha = max(line * line_color.a, core * core_color.a);
	vec3 rgb = mix(core_color.rgb, line_color.rgb, line);
	COLOR = vec4(rgb, alpha);
}
