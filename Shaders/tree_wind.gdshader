shader_type spatial;
render_mode cull_disabled;

// Balanceo para árboles dibujados con MultiMesh (TreeMultiMeshBuilder).
// Sustituye a la animación con huesos del GLB. Cada árbol se desfasa según su
// posición en el mundo, así que no se mueven todos a la vez.
//
// Con use_global_wind (por defecto) el viento lo manda el autoload «Viento»
// (Scripts/World/wind_manager.gd) mediante uniforms globales:
//   wind_strength = flexibilidad del árbol (se multiplica por la fuerza global)
//   wind_speed    = ritmo propio del árbol (se multiplica por el tiempo del viento)
//   wind_direction se ignora (manda la dirección global).
// Las ráfagas recorren el bosque en el sentido del viento e inclinan los árboles.

global uniform vec2 global_wind_direction;
global uniform float global_wind_strength;
global uniform float global_wind_time;
global uniform float global_wind_gust;
global uniform float global_wind_turbulence;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_albedo_tex = true;
uniform vec4 albedo_color : source_color = vec4(1.0);
uniform float roughness : hint_range(0.0, 1.0) = 1.0;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;

uniform bool use_global_wind = true;
uniform float wind_strength = 0.03;
uniform float wind_speed = 1.2;
uniform float wind_min_height = 0.6;
uniform vec2 wind_direction = vec2(0.7071, 0.7071);
// Cuánto se inclinan los árboles con las ráfagas (relativo al balanceo).
uniform float gust_bend = 0.8;
// Escala espacial de las ráfagas: más alto = frentes de ráfaga más estrechos.
uniform float gust_scale = 0.12;

void vertex() {
	vec3 tree_origin = MODEL_MATRIX[3].xyz;
	float phase = tree_origin.x * 0.37 + tree_origin.z * 0.53;
	float height = max(VERTEX.y - wind_min_height, 0.0);

	if (use_global_wind) {
		vec2 dir = global_wind_direction;
		dir = dot(dir, dir) > 0.000001 ? normalize(dir) : vec2(1.0, 0.0);
		vec2 side = vec2(-dir.y, dir.x);
		float t = global_wind_time * wind_speed;
		float wave = sin(t + phase) * 0.7 + sin(t * 2.3 + phase * 1.7) * 0.3;
		// Frente de ráfaga que avanza por el mapa en el sentido del viento.
		float front = 0.5 + 0.5 * sin(dot(tree_origin.xz, dir) * gust_scale - global_wind_time * 1.7);
		float bend = global_wind_gust * front * gust_bend;
		float flutter = sin(t * 4.7 + phase * 2.3) * 0.6 + sin(t * 7.9 + phase * 3.1) * 0.4;
		float amount = wind_strength * height;
		VERTEX.xz += dir * amount * (wave * global_wind_strength + bend);
		VERTEX.xz += side * amount * flutter * global_wind_turbulence * 0.5;
	} else {
		float wave = sin(TIME * wind_speed + phase) * 0.7
			+ sin(TIME * wind_speed * 2.3 + phase * 1.7) * 0.3;
		VERTEX.xz += wind_direction * (wave * wind_strength * height);
	}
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
