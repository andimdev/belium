shader_type spatial;
render_mode cull_disabled;

// Todos los árboles: los de MultiMesh (TreeMultiMesh3D) y los sueltos (tree_1_no_shadow.tscn).
// Sustituye a la animación con huesos del GLB. Cada árbol se desfasa según su
// posición en el mundo, así que no se mueven todos a la vez.
//
// Con use_global_wind (por defecto) el viento lo manda el autoload «Viento»
// (Scripts/World/wind_manager.gd) mediante uniforms globales:
//   wind_strength = flexibilidad del árbol (se multiplica por la fuerza global)
//   wind_speed    = ritmo propio del árbol (se multiplica por el tiempo del viento)
//   wind_direction se ignora (manda la dirección global).
// Las ráfagas recorren el bosque en el sentido del viento e inclinan los árboles.

#include "res://Shaders/Includes/tree_sway.gdshaderinc"

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_albedo_tex = true;
uniform vec4 albedo_color : source_color = vec4(1.0);
uniform float roughness : hint_range(0.0, 1.0) = 1.0;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
// Solo la capa «Snow»: 0 = escondida dentro de las ramas, 1 = entera. La lleva TreeSnow.cs.
uniform float snow_growth : hint_range(0.0, 1.0) = 1.0;

void vertex() {
	VERTEX -= NORMAL * (1.0 - snow_growth) * 0.2;
	VERTEX = tree_sway(VERTEX, MODEL_MATRIX[3].xyz);
}

void fragment() {
	vec4 color = albedo_color;
	if (use_albedo_tex) {
		color *= texture(albedo_tex, UV);
	}
	ALBEDO = color.rgb;
	ROUGHNESS = roughness;
	METALLIC = metallic;
}

#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
// En OpenGL el sol se suma sobre el color final (Source/Graphics/OpenGlOutput.cs) y en algo tan claro como las copas quemaría
// el verde: cuanto más fuerte llega, más se frena. La luna y los faroles quedan igual.
void light() {
	float strength = LIGHT_IS_DIRECTIONAL ? max(LIGHT_COLOR.r, max(LIGHT_COLOR.g, LIGHT_COLOR.b)) : 0.0;
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * clamp(dot(NORMAL, LIGHT), 0.0, 1.0) / PI / (1.0 + 0.9 * strength);
}
#endif
