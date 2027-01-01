// Lista que se desplaza (Source/UI/Options/OptionsList.cs): lo que sale por arriba y por abajo se desvanece en vez de verse
// cortado. Lo lleva el nodo que contiene las piezas, y ellas lo usan con use_parent_material. No va en un CanvasGroup: en
// Compatibilidad su búfer solo tiene 2 bits de transparencia y las sombras suaves salen como bandas.
shader_type canvas_item;

// En fracción del alto de la pantalla.
uniform float top = 0.0;
uniform float bottom = 1.0;
uniform float top_fade = 0.0;
uniform float bottom_fade = 0.0;

void fragment() {
	COLOR.a *= smoothstep(top - 0.0001, top + top_fade, SCREEN_UV.y) * (1.0 - smoothstep(bottom - bottom_fade, bottom + 0.0001, SCREEN_UV.y));
}
