// Shader genérico de Pokémon importados con el grupo de Blender "ScViShaderbyChicoEevee" (cuerpo)
// o "ScViEyeShaderbyChicoEevee" (ojos). Recrea lo que hace el grupo:
//
//   capa_i  = clamp(2 * lym_i)            (Hue/Sat/Value con Value = 2 en Blender; el Mix clampa el factor)
//   color   = albedo * base_tint
//   color   = mix(color, objetivo_i, capa_i)   para i = R, G, B, A de la máscara *_lym.png
//   color   = mix(color, mask_color, msk)      (brillo del ojo, *_msk.png)
//
// objetivo_i = albedo * layerN_color en el cuerpo (multiply_layers = true)
//            = layerN_color tal cual en los ojos (multiply_layers = false)
//
// Los colores de capa son parámetros del material: cada material (.tres) guarda los suyos, y la variante
// shiny se aplica desde C# (PokemonPalette) duplicando el material con otros colores.
// Sin máscara lym (textura negra por defecto) el material es solo albedo + normal + rugosidad.
//
// Coordenadas UV (grupo "mirrorTexture" de los modelos antiguos, p. ej. pm0321): la textura guarda media
// criatura y se refleja en U. Se calcula en el espacio UV de Blender (v hacia arriba):
//   uv = UV * uv_scale;  si uv_pingpong_u: u = pingpong(u, 1);  uv += uv_offset;  si uv_mirror_wrap: espejo.
// Con los valores por defecto (escala 1, sin pingpong, offset 0) no cambia nada.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

group_uniforms textures;
uniform sampler2D albedo_texture : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
/// Máscara de capas *_lym.png (R, G, B, A = capas 1 a 4). Datos, no color.
uniform sampler2D layer_mask : hint_default_black, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
/// *_rgn.png (canal R). Se multiplica por `roughness`.
uniform sampler2D roughness_texture : hint_default_white, filter_linear_mipmap, repeat_enable;
/// *_mtl.png (canal R). Se multiplica por `metallic`.
uniform sampler2D metallic_texture : hint_default_white, filter_linear_mipmap, repeat_enable;
/// *_msk.png de los ojos (canal R): mezcla hacia `mask_color`.
uniform sampler2D highlight_mask : hint_default_black, filter_linear_mipmap, repeat_enable;
uniform sampler2D emission_texture : source_color, hint_default_black, filter_linear_mipmap, repeat_enable;

group_uniforms uv;
uniform vec2 uv_scale = vec2(1.0);
/// Refleja U en triángulo 0→1→0 (Math Ping-Pong de Blender con escala 1).
uniform bool uv_pingpong_u = false;
/// Desplazamiento en el espacio UV de Blender (v hacia arriba), después del ping-pong.
uniform vec2 uv_offset = vec2(0.0);
/// Fuera de 0–1 repite en espejo (Extension = Mirror) en lugar de repetir.
uniform bool uv_mirror_wrap = false;
/// true: normal, rugosidad, metálico y emisión usan también la UV remapeada. false: solo albedo, capas y
/// brillo la usan y el resto lee la UV directa (cuerpos con «mirrorTexture» en albedo/lym, p. ej. pm0315).
uniform bool uv_remap_surface_maps = true;

group_uniforms layers;
/// true en el cuerpo (capa = albedo × color), false en los ojos (capa = color).
uniform bool multiply_layers = true;
/// Ganancia de la máscara (el grupo de Blender usa Value = 2).
uniform float layer_mask_gain : hint_range(0.0, 4.0) = 2.0;
uniform vec4 base_tint : source_color = vec4(1.0);
uniform vec4 layer1_color : source_color = vec4(1.0);
uniform vec4 layer2_color : source_color = vec4(1.0);
uniform vec4 layer3_color : source_color = vec4(1.0);
uniform vec4 layer4_color : source_color = vec4(1.0);
uniform vec4 mask_color : source_color = vec4(1.0);

group_uniforms surface;
uniform float roughness : hint_range(0.0, 1.0) = 1.0;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float normal_strength : hint_range(0.0, 2.0) = 1.0;
uniform float emission_strength : hint_range(0.0, 16.0) = 0.0;

vec2 remap_uv(vec2 uv) {
	vec2 b = vec2(uv.x, 1.0 - uv.y) * uv_scale;
	if (uv_pingpong_u) {
		b.x = abs(fract((b.x - 1.0) * 0.5) * 2.0 - 1.0);
	}
	b += uv_offset;
	if (uv_mirror_wrap) {
		b = abs(b - 2.0 * round(b * 0.5));
	}
	return vec2(b.x, 1.0 - b.y);
}

void fragment() {
	vec2 uv = remap_uv(UV);
	vec2 suv = uv_remap_surface_maps ? uv : UV;
	vec3 base = texture(albedo_texture, uv).rgb * base_tint.rgb;
	vec4 layers = clamp(texture(layer_mask, uv) * layer_mask_gain, 0.0, 1.0);

	vec3 t1 = layer1_color.rgb;
	vec3 t2 = layer2_color.rgb;
	vec3 t3 = layer3_color.rgb;
	vec3 t4 = layer4_color.rgb;
	if (multiply_layers) {
		t1 *= base;
		t2 *= base;
		t3 *= base;
		t4 *= base;
	}

	vec3 color = base;
	color = mix(color, t1, layers.r);
	color = mix(color, t2, layers.g);
	color = mix(color, t3, layers.b);
	color = mix(color, t4, layers.a);
	color = mix(color, mask_color.rgb, texture(highlight_mask, uv).r);

	ALBEDO = color;
	ROUGHNESS = roughness * texture(roughness_texture, suv).r;
	METALLIC = metallic * texture(metallic_texture, suv).r;
	NORMAL_MAP = texture(normal_texture, suv).rgb;
	NORMAL_MAP_DEPTH = normal_strength;
	EMISSION = texture(emission_texture, suv).rgb * emission_strength;
}
