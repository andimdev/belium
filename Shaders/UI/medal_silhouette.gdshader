shader_type canvas_item;
// Medalla que aún no se tiene: su silueta oscura con el contorno claro. Lo usa SaveMedalPanel (Source/UI/Save).

uniform vec4 fill_color : source_color = vec4(0.145, 0.145, 0.165, 1.0);
uniform vec4 line_color : source_color = vec4(0.46, 0.46, 0.5, 1.0);
uniform float line_width : hint_range(0.0, 0.1) = 0.03;	// parte del ancho de la imagen

void fragment() {
	// La parte de dentro es lo que sigue siendo opaco al alejarse line_width en cualquier dirección.
	float inside = texture(TEXTURE, UV).a;
	for (int i = 0; i < 16; i++) {
		float angle = float(i) * TAU / 16.0;
		vec2 at = UV + vec2(cos(angle), sin(angle)) * line_width;
		// Una medalla que llega al borde de su imagen también lleva contorno ahí.
		float in_image = step(0.0, min(at.x, at.y)) * step(max(at.x, at.y), 1.0);
		inside = min(inside, texture(TEXTURE, at).a * in_image);
	}
	COLOR = vec4(mix(line_color.rgb, fill_color.rgb, inside), COLOR.a);
}
