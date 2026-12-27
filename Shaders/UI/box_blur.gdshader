shader_type canvas_item;
// Desenfoque del fondo de la búsqueda de cajas (Source/UI/Boxes/BoxSearchPanel.cs): muestras en espiral sobre los
// mipmaps de la pantalla y un velo oscuro para que destaque el panel.

uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear_mipmap;
// 0 = sin efecto, 1 = completo (se anima al abrir).
uniform float amount : hint_range(0.0, 1.0) = 1.0;
uniform float radius_px = 14.0;
uniform vec4 veil : source_color = vec4(0.03, 0.025, 0.06, 0.42);

void fragment() {
	vec3 sum = vec3(0.0);
	const int samples = 20;
	for (int i = 0; i < samples; i++) {
		float r = sqrt((float(i) + 0.5) / float(samples)) * radius_px * amount;
		float a = float(i) * 2.39996;
		sum += textureLod(screen, SCREEN_UV + vec2(cos(a), sin(a)) * r * SCREEN_PIXEL_SIZE, 2.5 * amount).rgb;
	}
	COLOR = vec4(mix(sum / float(samples), veil.rgb, veil.a * amount), 1.0);
}
