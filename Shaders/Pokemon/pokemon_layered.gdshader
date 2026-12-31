// Shader genérico de Pokémon importados con el grupo de Blender "ScViShaderbyChicoEevee" (cuerpo)
// o "ScViEyeShaderbyChicoEevee" (ojos). Recrea lo que hace el grupo:
//
//   capa_i  = clamp(2 * lym_i)            (Hue/Sat/Value con Value = 2 en Blender; el Mix clampa el factor)
//   color   = albedo * base_tint
//   color   = mix(color, objetivo_i, capa_i)   para i = R, G, B, A de la máscara *_lym.png
//   color   = mix(color, mask_color, msk)      (brillo del ojo, *_msk.png)
//   color   = color * ao                       (*_ao.png, solo si el .blend la trae; p. ej. pm0001)
//
// objetivo_i = albedo * layerN_color en el cuerpo (multiply_layers = true)
//            = layerN_color tal cual en los ojos (multiply_layers = false)
//
// Los modelos de Leyendas Z-A (grupo "PokemonShaderbyChicoEevee", las megas) usan el mismo orden de capas y añaden dos
// mapas: la oclusión solo oscurece la sombra (occlusion_texture → AO, no toca el color) y *_spe_msk.png da el brillo.
//
// Los colores de capa son parámetros del material: cada material (.tres) guarda los suyos, y la variante
// shiny se aplica desde C# (PokemonPalette) duplicando el material con otros colores.
// Sin máscara lym (textura negra por defecto) el material es solo albedo + normal + rugosidad.
//
// Coordenadas UV (grupo "mirrorTexture" de los modelos antiguos, p. ej. pm0321): la textura guarda media
// criatura y se refleja en U. Se calcula en el espacio UV de Blender (v hacia arriba):
//   uv = UV * uv_scale;  si uv_pingpong_u: u = pingpong(u, 1);  uv += uv_offset;  si uv_mirror_wrap: espejo.
// Con los valores por defecto (escala 1, sin pingpong, offset 0) no cambia nada.
//
// Color fiel al PNG (Docs/pokemon_3d.md): la luz modela el cuerpo, pero no le quita su color.
//   1. El color de la textura se acerca al del PNG de HOME en OKLab: hasta 3 tonos por especie con su giro, croma y claridad
//      (Resources/Pokemon/3D/color_fit.json, `fit_1`…`fit_3`) y, en el resto, `color_saturation`. Los grises no se tocan.
//   2. La luz ambiente del cielo es muy fuerte y azul de día. `scene_ambient` (la mide AmbientLightProbe.cs y la pone
//      PokemonColorFit.cs) permite limitarla aquí, solo en los Pokémon. En (0, 0, 0) no se corrige nada.
//   3. Sol, faroles y llamas suman hasta un tope suave: el lado iluminado no se quema ni se va a crema.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

group_uniforms textures;
uniform sampler2D albedo_texture : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
/// Máscara de capas *_lym.png (R, G, B, A = capas 1 a 4). Datos, no color.
uniform sampler2D layer_mask : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
/// *_rgn.png (canal R). Se multiplica por `roughness`.
uniform sampler2D roughness_texture : hint_default_white, filter_linear_mipmap, repeat_enable;
/// *_mtl.png (canal R). Se multiplica por `metallic`.
uniform sampler2D metallic_texture : hint_default_white, filter_linear_mipmap, repeat_enable;
/// *_msk.png de los ojos (canal R): mezcla hacia `mask_color`.
uniform sampler2D highlight_mask : hint_default_black, filter_linear_mipmap, repeat_enable;
/// *_ao.png: oclusión que el .blend multiplica al color (sRGB, como en Blender). Blanco = sin efecto.
uniform sampler2D ao_texture : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
/// *_ao.png de los modelos de Z-A: solo atenúa la luz ambiente. Usa siempre la UV remapeada, como el albedo.
uniform sampler2D occlusion_texture : hint_default_white, filter_linear_mipmap, repeat_enable;
/// *_spe_msk.png (canal R), UV remapeada. Se multiplica por `specular`.
uniform sampler2D specular_texture : hint_default_white, filter_linear_mipmap, repeat_enable;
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

/// La textura no se repite: cerca de su borde, los mipmaps no mezclan el color del borde contrario (línea blanca en la cintura de pm0148).
/// Solo para mallas con toda la UV entre 0 y 1. Se pone en import_hints.json, «uv_inside».
uniform bool uv_inside = false;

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
/// Color hacia el que vira la parte de abajo y el borde (la esfera de la cola de pm0149_51: cian arriba, morada abajo). Alfa = cuánto; 0 = sin efecto.
/// Se pone en import_hints.json, «rim_color».
uniform vec4 rim_color : source_color = vec4(0.0);

group_uniforms surface;
uniform float roughness : hint_range(0.0, 1.0) = 1.0;
/// 0.5 = brillo normal de un material no metálico.
uniform float specular : hint_range(0.0, 1.0) = 0.5;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float normal_strength : hint_range(0.0, 2.0) = 1.0;
uniform float emission_strength : hint_range(0.0, 16.0) = 0.0;

group_uniforms color_fidelity;
/// Croma de los colores vivos respecto a la textura, donde la especie no tiene ajuste propio. 1 = la textura tal cual.
uniform float color_saturation : hint_range(0.0, 3.0) = 1.3;
/// Croma OKLab por debajo del cual un color cuenta como blanco, gris o negro y no se satura.
uniform float neutral_chroma : hint_range(0.0, 0.2) = 0.02;
/// Luz ambiente máxima (luminancia). Las sombras de día quedan cerca de este valor.
uniform float ambient_limit : hint_range(0.05, 4.0) = 1.1;
/// Luz total máxima, ambiente más directa. Más alto = lado iluminado más claro y más lavado.
uniform float light_limit : hint_range(0.1, 8.0) = 1.6;
/// Cuánto tiñe el color de sol, luna, faroles y llamas. 0 = luz blanca, 1 = todo su color.
uniform float light_tint : hint_range(0.0, 1.0) = 0.35;
/// Lo mismo para la luz del cielo.
uniform float ambient_tint : hint_range(0.0, 1.0) = 0.1;
/// Cuánto toma el brillo el color del cuerpo. 0 = brillo blanco.
uniform float specular_tint : hint_range(0.0, 1.0) = 0.5;
/// Reflejo del cielo en pieles no metálicas: es un velo claro y azul. Los metales reflejan siempre.
uniform float sky_reflection : hint_range(0.0, 1.0) = 0.15;
/// xyz = luz ambiente de la escena (lineal); w = croma extra según su tonemap. Los pone PokemonColorFit.cs; no tocar a mano.
instance uniform vec4 scene_ambient = vec4(0.0, 0.0, 0.0, 1.0);
/// Ajuste de un tono al PNG: (tono de la textura, giro, croma, claridad), ángulos OKLab en radianes. Croma 0 = sin usar.
/// Los pone PokemonColorFit.cs desde color_fit.json.
instance uniform vec4 fit_1 = vec4(0.0);
instance uniform vec4 fit_2 = vec4(0.0);
instance uniform vec4 fit_3 = vec4(0.0);
/// Cuadro del ojo en su atlas (abierto, medio, cerrado), en UV de Blender. Lo mueven las animaciones: import_hints.json, "eye_frames".
instance uniform vec2 eye_frame = vec2(0.0);

const vec3 LUMA = vec3(0.2126, 0.7152, 0.0722);
varying flat vec3 ambient_gain;	// corrección del ambiente, por canal
varying flat float ambient_level;	// luminancia del ambiente ya corregido
varying flat float ambient_shine;	// corrección del reflejo del cielo
varying vec3 body_color;
varying float body_specular;

/// x hasta la mitad de `top`; desde ahí se acerca a `top` sin pasarlo.
float soft_limit(float x, float top) {
	float knee = top * 0.5;
	float over = max(x - knee, 0.0);
	return min(x, knee) + over * knee / (over + knee);
}

float soft_limit_inverse(float y, float top) {
	float knee = top * 0.5;
	float over = clamp(y - knee, 0.0, knee * 0.999);
	return min(y, knee) + over * knee / (knee - over);
}

/// Peso de un ajuste según lo cerca que está el tono (campana de unos 20 grados). xyz = giro, croma y claridad.
vec4 fit_weight(vec4 fit, float hue) {
	float away = abs(mod(hue - fit.x + PI, TAU) - PI) / 0.35;
	return vec4(fit.yzw, 1.0) * (fit.z > 0.0 ? exp(-away * away) : 0.0);
}

/// Acerca el color de la textura al del PNG en OKLab, sin salir de la gama sRGB.
vec3 fit_color(vec3 c) {
	vec3 lms = vec3(
		dot(c, vec3(0.4122214708, 0.5363325363, 0.0514459929)),
		dot(c, vec3(0.2119034982, 0.6806995451, 0.1073969566)),
		dot(c, vec3(0.0883024619, 0.2817188376, 0.6299787005)));
	lms = pow(max(lms, vec3(0.0)), vec3(1.0 / 3.0));
	float l = dot(lms, vec3(0.2104542553, 0.7936177850, -0.0040720468));
	vec2 ab = vec2(
		dot(lms, vec3(1.9779984951, -2.4285922050, 0.4505937099)),
		dot(lms, vec3(0.0259040371, 0.7827717662, -0.8086757660)));
	float hue = atan(ab.y, ab.x);
	vec4 fit = vec4(0.0, color_saturation, 1.0, 1.0) * 0.08 + fit_weight(fit_1, hue) + fit_weight(fit_2, hue) + fit_weight(fit_3, hue);
	fit = mix(vec4(0.0, 1.0, 1.0, 1.0), fit / fit.w, smoothstep(neutral_chroma, neutral_chroma + 0.03, length(ab)));
	ab = mat2(vec2(cos(fit.x), sin(fit.x)), vec2(-sin(fit.x), cos(fit.x))) * ab * fit.y;
	ab *= mix(1.0, scene_ambient.w, smoothstep(neutral_chroma, neutral_chroma + 0.03, length(ab)));
	l *= fit.z;
	lms = vec3(
		l + 0.3963377774 * ab.x + 0.2158037573 * ab.y,
		l - 0.1055613458 * ab.x - 0.0638541728 * ab.y,
		l - 0.0894841775 * ab.x - 1.2914855480 * ab.y);
	lms *= lms * lms;
	vec3 vivid = vec3(
		dot(lms, vec3(4.0767416621, -3.3077115913, 0.2309699292)),
		dot(lms, vec3(-1.2684380046, 2.6097574011, -0.3413193965)),
		dot(lms, vec3(-0.0041960863, -0.7034186147, 1.7076147010)));
	float y = max(dot(vivid, LUMA), 0.0);
	float low = min(vivid.r, min(vivid.g, vivid.b));
	if (low < 0.0) {
		vivid = y + (vivid - y) * (y / max(y - low, 1e-5));
	}
	return min(vivid, vec3(1.0));
}

vec3 soften_tint(vec3 light, float tint) {
	return mix(vec3(dot(light, LUMA)), light, tint);
}

void vertex() {
	float level = dot(scene_ambient.xyz, LUMA);
	ambient_gain = vec3(1.0);
	ambient_level = 0.0;
	ambient_shine = 1.0;
	if (level > 0.0001) {
		ambient_level = soft_limit(level, ambient_limit);
		ambient_shine = ambient_level / level;
		ambient_gain = soften_tint(scene_ambient.xyz, ambient_tint) * ambient_shine / max(scene_ambient.xyz, vec3(0.0001));
	}
}

vec2 remap_uv(vec2 uv) {
	vec2 b = vec2(uv.x, 1.0 - uv.y) * uv_scale;
	if (uv_pingpong_u) {
		b.x = abs(fract((b.x - 1.0) * 0.5) * 2.0 - 1.0);
		// A medio texel del borde: el filtrado repite la textura y en el pliegue mezclaba el borde opuesto (una línea clara
		// en medio de la boca de pm0009_51). De lejos, un píxel entero: el mipmap mezcla hasta ahí (lomo de pm0445_52).
		float edge = clamp(max(0.5 / float(textureSize(albedo_texture, 0).x), fwidth(uv.x * uv_scale.x)), 0.0, 0.05);
		b.x = clamp(b.x, edge, 1.0 - edge);
	}
	b += uv_offset + (multiply_layers ? vec2(0.0) : eye_frame);	// solo los ojos: en pm0402 el cuerpo va en la misma malla
	if (uv_mirror_wrap) {
		b = abs(b - 2.0 * round(b * 0.5));
	}
	return vec2(b.x, 1.0 - b.y);
}

/// Derivadas de la UV sin estirarlas más del doble a lo largo que a lo ancho. En una
/// cara casi de canto, el mipmap mezclaba media textura y salían píxeles rosas o amarillos (cadera y cola de pm0445_52).
void limit_stretch(vec2 size, inout vec2 dx, inout vec2 dy) {
	vec2 a = dx * size;
	vec2 b = dy * size;
	float xx = a.x * a.x + b.x * b.x;
	float yy = a.y * a.y + b.y * b.y;
	float xy = a.x * a.y + b.x * b.y;
	float spread = sqrt((xx - yy) * (xx - yy) + 4.0 * xy * xy);
	float major = sqrt(0.5 * (xx + yy + spread));
	float minor = abs(a.x * b.y - a.y * b.x) / max(major, 1e-6);
	float reach = max(2.0 * minor, 1.0);
	if (major <= reach) {
		return;
	}
	float angle = 0.5 * atan(2.0 * xy, xx - yy);
	vec2 axis = vec2(cos(angle), sin(angle));
	float cut = 1.0 - reach / major;
	dx = (a - axis * dot(a, axis) * cut) / size;
	dy = (b - axis * dot(b, axis) * cut) / size;
}

void fragment() {
	vec2 uv = remap_uv(UV);
	vec2 dx = dFdx(uv);
	vec2 dy = dFdy(uv);
	limit_stretch(vec2(textureSize(layer_mask, 0)), dx, dy);
	if (uv_inside) {
		vec2 margin = min(abs(dx) + abs(dy), vec2(0.25));
		uv = clamp(uv, margin, 1.0 - margin);
	}
	vec2 suv = uv_remap_surface_maps ? uv : UV;
	vec3 base = textureGrad(albedo_texture, uv, dx, dy).rgb * base_tint.rgb;
	vec4 layers = clamp(textureGrad(layer_mask, uv, dx, dy) * layer_mask_gain, 0.0, 1.0);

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

	if (rim_color.a > 0.0) {
		float turn = -NORMAL.y * 0.75 + (1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0)) * 0.45;
		color = mix(color, rim_color.rgb, rim_color.a * smoothstep(0.1, 0.85, turn));
	}

	body_color = fit_color(color) * texture(ao_texture, suv).rgb;
	body_specular = specular * texture(specular_texture, uv).r;
	ALBEDO = body_color * ambient_gain;	// light() deshace ambient_gain: solo corrige el ambiente
	ROUGHNESS = min(roughness * texture(roughness_texture, suv).r, 1.0);	// roughness > 1: más mate que su mapa (pm0402)
	METALLIC = metallic * texture(metallic_texture, suv).r;
	SPECULAR = body_specular * sqrt(ambient_shine * sky_reflection);	// el brillo de las luces va en light()
	AO = texture(occlusion_texture, uv).r;
	NORMAL_MAP = texture(normal_texture, suv).rgb;
	NORMAL_MAP_DEPTH = normal_strength;
	EMISSION = texture(emission_texture, suv).rgb * emission_strength;
}

float schlick(float u) {
	float m = 1.0 - u;
	float m2 = m * m;
	return m2 * m2 * m;
}

// La misma cuenta que Godot (diffuse_burley y specular_schlick_ggx) con la luz total limitada y el brillo teñido.
void light() {
	float n_l = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	float n_v = max(dot(NORMAL, VIEW), 1e-4);
	vec3 h = normalize(VIEW + LIGHT);
	float n_h = clamp(dot(NORMAL, h), 0.0, 1.0);
	float l_h = clamp(dot(LIGHT, h), 0.0, 1.0);
	vec3 incoming = soften_tint(LIGHT_COLOR, light_tint) * ATTENUATION;

	float f = 2.0 * l_h * l_h * ROUGHNESS - 0.5;
	vec3 diffuse = incoming * (n_l / PI) * (1.0 + f * schlick(n_v)) * (1.0 + f * schlick(n_l));
	// DIFFUSE_LIGHT ya lleva las luces anteriores limitadas: se deshace el límite, se suma esta y se vuelve a limitar.
	float top = max(light_limit - ambient_level, 0.1);
	vec3 total = DIFFUSE_LIGHT * ambient_gain;
	float limited = dot(total, LUMA);
	total *= soft_limit_inverse(limited, top) / max(limited, 1e-5);
	total += diffuse;
	float level = dot(total, LUMA);
	DIFFUSE_LIGHT = total * (soft_limit(level, top) / max(level, 1e-5)) / ambient_gain;

	float a = ROUGHNESS * ROUGHNESS;
	float d = (n_h * a * a - n_h) * n_h + 1.0;
	float ndf = a * a / (PI * d * d);
	float vis = 0.5 / max(mix(2.0 * n_l * n_v, n_l + n_v, a), 1e-4);
	vec3 f0 = mix(vec3(0.16 * body_specular * body_specular), body_color, METALLIC);
	vec3 fresnel = f0 + (clamp(dot(f0, vec3(16.5)), METALLIC, 1.0) - f0) * schlick(l_h);
	vec3 own = body_color / max(max(body_color.r, max(body_color.g, body_color.b)), 1e-3);
	fresnel *= mix(vec3(1.0), own, specular_tint * (1.0 - METALLIC));
	SPECULAR_LIGHT += incoming * SPECULAR_AMOUNT * n_l * min(ndf * vis, 1e3) * fresnel;
}
