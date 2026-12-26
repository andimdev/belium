// Sprite de personaje iluminado (Cynthia y futuros NPC en sprite).
//
// Problema que resuelve: un AnimatedSprite3D con billboard en Y es un plano
// vertical cuya normal es horizontal. Una luz que cae casi en vertical (los
// faroles de Hojaverde) da N·L ~ 0, así que el personaje queda negro justo
// debajo del farol aunque el suelo esté iluminado.
//
// Aquí la geometría sigue siendo un billboard en Y (igual que
// BILLBOARD_FIXED_Y + keep_scale de StandardMaterial3D), pero la normal de
// iluminación mira a la cámara (como un billboard completo) y se inclina un
// poco hacia arriba con `top_light_response`. Así recibe luz de arriba y de
// frente. La luz que llega por detrás sigue entrando por BACKLIGHT.
//
// shadows_disabled: el sprite NO recibe sombras. Un plano billboard se
// autosombrea (en el pase de sombras mira a la luz, no a la cámara, y su
// propia silueta le deja triángulos oscuros encima). Sí sigue proyectando
// su sombra en el suelo con todas las luces.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_disabled, shadows_disabled;

uniform sampler2D sprite_texture : source_color, filter_nearest, repeat_disable;
uniform float alpha_scissor : hint_range(0.0, 1.0) = 0.5;
// 0 = normal hacia la cámara. 1 = normal totalmente hacia arriba.
uniform float top_light_response : hint_range(0.0, 1.0) = 0.1;
// Luz que atraviesa el sprite cuando la fuente está detrás (antes: backlight 0.35).
uniform vec3 backlight_color : source_color = vec3(0.35);
// Parte de la luz del Pokémon seguidor que recibe el sprite. La normal mira a la cámara, así que con el Pokémon detrás el
// pelo se aclaraba más que el suelo y parecía que la luz salía del personaje. Las demás luces no cambian.
uniform float pokemon_light_gain : hint_range(0.0, 1.0) = 0.3;
// Cuánto se frena esa luz cuanto más fuerte llega, para que un área grande o un strength alto tampoco lo hagan brillar.
uniform float pokemon_light_softness : hint_range(0.0, 2.0) = 0.5;
// Marca de esa luz: 2 × LightSpecular de PokemonLight3D.cs (SpriteMark = 0.23). Ninguna otra luz debe usar ese valor.
const float POKEMON_LIGHT_MARK = 0.46;

void vertex() {
	// Billboard en eje Y. Se protege el caso degenerado (vista o luz justo
	// desde arriba), donde cross() da un vector nulo.
	vec3 side = cross(vec3(0.0, 1.0, 0.0), INV_VIEW_MATRIX[2].xyz);
	if (dot(side, side) < 1e-8) {
		side = INV_VIEW_MATRIX[0].xyz;
	}
	side = normalize(side);
	vec3 depth_axis = normalize(cross(side, vec3(0.0, 1.0, 0.0)));
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(side, 0.0),
		vec4(0.0, 1.0, 0.0, 0.0),
		vec4(depth_axis, 0.0),
		MODEL_MATRIX[3]);
	MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(
		vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0),
		vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0),
		vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0),
		vec4(0.0, 0.0, 0.0, 1.0));
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
}

void fragment() {
	vec4 tex = texture(sprite_texture, UV);
	ALBEDO = tex.rgb * COLOR.rgb;
	ALPHA = tex.a * COLOR.a;
	ALPHA_SCISSOR_THRESHOLD = alpha_scissor;

	// En espacio de vista la cámara mira hacia -Z: (0,0,1) apunta a la cámara.
	vec3 up_view = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	NORMAL = normalize(mix(vec3(0.0, 0.0, 1.0), up_view, top_light_response));
	BACKLIGHT = backlight_color;
}

float schlick(float u) {
	float m = 1.0 - u;
	float m2 = m * m;
	return m2 * m2 * m;
}

// La misma cuenta que hace Godot con diffuse_burley y BACKLIGHT, más pokemon_light_gain para la luz del Pokémon.
void light() {
	float n_l = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	float n_v = max(dot(NORMAL, VIEW), 1e-4);
	float l_h = clamp(dot(LIGHT, normalize(VIEW + LIGHT)), 0.0, 1.0);
	float f = 2.0 * l_h * l_h * ROUGHNESS - 0.5;
	float burley = (1.0 / PI) * (1.0 + f * schlick(n_v)) * (1.0 + f * schlick(n_l)) * n_l;
	vec3 lit = LIGHT_COLOR * ATTENUATION * (vec3(burley) + (vec3(1.0 / PI) - burley) * BACKLIGHT);
	bool from_pokemon = !LIGHT_IS_DIRECTIONAL && abs(SPECULAR_AMOUNT - POKEMON_LIGHT_MARK) < 0.001;
	if (from_pokemon) {
		lit *= pokemon_light_gain / (1.0 + pokemon_light_softness * max(lit.r, max(lit.g, lit.b)));
	}
	DIFFUSE_LIGHT += lit;
}
