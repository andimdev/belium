shader_type canvas_item;
// Pasa una textura a escala de grises (arte de un Pokémon debilitado en el submenú Pokémon).

uniform float amount : hint_range(0.0, 1.0) = 1.0;
uniform float brightness : hint_range(0.0, 2.0) = 0.85;

void fragment() {
	vec4 tex = texture(TEXTURE, UV) * COLOR;
	float grey = dot(tex.rgb, vec3(0.299, 0.587, 0.114)) * brightness;
	COLOR = vec4(mix(tex.rgb, vec3(grey), amount), tex.a);
}
