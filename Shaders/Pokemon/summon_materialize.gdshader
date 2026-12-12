// Pokémon saliendo de la Poké Ball (PokemonSummonEffect3D): se pone como material_overlay en todas las mallas
// del modelo mientras aparece. Con `energy` = 1 el Pokémon es una silueta de luz blanca con borde rojizo; al bajar a
// 0 vuelven sus colores y el borde se apaga el último. Funciona con mallas con esqueleto (va sobre su geometría).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled, fog_disabled;

uniform float energy : hint_range(0.0, 1.0) = 1.0;
uniform vec4 core_color : source_color = vec4(1.0, 0.95, 0.94, 1.0);
uniform vec4 rim_color : source_color = vec4(1.0, 0.22, 0.2, 1.0);
uniform float rim_power : hint_range(0.5, 8.0) = 1.6;
// >1 hace que el borde brille (resplandor si el entorno tiene glow).
uniform float rim_glow : hint_range(1.0, 4.0) = 1.5;

void fragment() {
	float facing = clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
	float fres = pow(1.0 - facing, rim_power);
	vec3 col = mix(core_color.rgb, rim_color.rgb, clamp(fres * 1.15, 0.0, 1.0));
	ALBEDO = col * mix(1.0, rim_glow, fres);
	float body = energy * energy * (3.0 - 2.0 * energy);	// smoothstep: la silueta se va suave
	float rim = fres * smoothstep(0.0, 0.55, energy);	// el borde dura un poco más
	ALPHA = clamp(body + rim * (1.0 - body), 0.0, 1.0);
}
