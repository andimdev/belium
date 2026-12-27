// Tarjeta de tiempo fuera del menú: la aplana y luego la atenúa entera (menos color, menos luz y algo transparente), sin que
// se transparenten unas piezas sobre otras. Va en un CanvasGroup. La mueve Scripts/time_card.gd.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;
uniform float saturation : hint_range(0.0, 1.0) = 1.0;
uniform float brightness : hint_range(0.0, 1.0) = 1.0;
uniform float opacity : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	vec4 card = textureLod(screen_texture, SCREEN_UV, 0.0);
	if (card.a > 0.0001) {
		card.rgb /= card.a;
	}
	float gray = dot(card.rgb, vec3(0.299, 0.587, 0.114));
	COLOR = vec4(mix(vec3(gray), card.rgb, saturation) * brightness, card.a * opacity);
}
