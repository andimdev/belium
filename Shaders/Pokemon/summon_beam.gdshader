// Rayo de la Poké Ball (aparición del Pokémon seguidor, PokemonSummonEffect3D).
// Cinta fina que siempre mira a la cámara; la geometría (quebrada e irregular) la genera el C# cada pocos
// fotogramas. UV.x = 0 en la espalda del jugador y 1 en la punta; UV.y cruza la cinta (0..1).
// COLOR.a lleva la opacidad de cada punto (afinado en los extremos y parpadeo).
// Mezcla normal (no aditiva, para que sobre la hierba siga siendo rojo) y muy tenue a propósito: lo importante es
// el destello.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec4 beam_color : source_color = vec4(1.0, 0.14, 0.12, 1.0);
// Centro de la cinta, algo más claro (rosado).
uniform vec4 core_color : source_color = vec4(1.0, 0.62, 0.58, 1.0);
uniform float intensity : hint_range(0.0, 2.0) = 0.85;
// Velocidad del pulso que recorre el rayo hacia el Pokémon.
uniform float pulse_speed : hint_range(0.0, 20.0) = 7.0;

void fragment() {
	float across = abs(UV.y * 2.0 - 1.0);
	// Borde suave: casi todo el ancho es halo, solo el centro es brillante.
	float halo = 1.0 - smoothstep(0.0, 1.0, across);
	float core = exp(-across * across * 14.0);
	// Pulso de energía que viaja de la espalda a la punta.
	float pulse = 0.75 + 0.25 * sin((UV.x * 9.0 - TIME * pulse_speed));
	float a = (halo * 0.55 + core * 0.8) * pulse * COLOR.a * intensity;
	ALBEDO = mix(beam_color.rgb, core_color.rgb, core * 0.6);
	ALPHA = clamp(a, 0.0, 1.0);
}
