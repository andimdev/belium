// Balanceo de los árboles con el viento global: el árbol entero se mece y las ramas suben y bajan. Se explica en
// tree_wind.gdshader.

global uniform vec2 global_wind_direction;
global uniform float global_wind_strength;
global uniform float global_wind_time;
global uniform float global_wind_gust;
global uniform float global_wind_turbulence;

uniform bool use_global_wind = true;
uniform float wind_strength = 0.042;
uniform float wind_speed = 1.2;
uniform float wind_min_height = 0.6;
uniform vec2 wind_direction = vec2(0.7071, 0.7071);
// Cuánto se inclinan los árboles con las ráfagas (relativo al balanceo).
uniform float gust_bend = 0.8;
// Escala espacial de las ráfagas: más alto = frentes de ráfaga más estrechos.
uniform float gust_scale = 0.12;

// Desplazamiento de un vértice del árbol (coordenadas del modelo) cuyo tronco está en `tree_origin` (mundo).
vec3 tree_sway(vec3 vertex, vec3 tree_origin) {
	float phase = tree_origin.x * 0.37 + tree_origin.z * 0.53;
	float height = max(vertex.y - wind_min_height, 0.0);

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
		// Nombre propio a propósito: Godot confunde una variable local con un uniform del mismo nombre («amount» en la nieve).
		float sway_reach = wind_strength * height;
		vertex.xz += dir * sway_reach * (wave * global_wind_strength + bend);
		vertex.xz += side * sway_reach * flutter * global_wind_turbulence * 0.5;
		// Ramas: cada lado del árbol sube y baja a su ritmo, más cuanto más lejos del tronco. Depende del sitio y no del
		// vértice, para que la nieve de encima se mueva igual.
		float around = dot(vertex.xz, vec2(1.9, 1.3)) + vertex.y * 1.1;
		float branches = sin(t * 2.6 + around + phase * 1.3) * 0.65 + sin(t * 4.3 - around * 1.7 + phase * 2.9) * 0.35;
		vertex.y += branches * wind_strength * 0.55 * length(vertex.xz) * smoothstep(0.0, 0.5, height)
			* (global_wind_strength + global_wind_gust * front);
	} else {
		float wave = sin(TIME * wind_speed + phase) * 0.7
			+ sin(TIME * wind_speed * 2.3 + phase * 1.7) * 0.3;
		vertex.xz += wind_direction * (wave * wind_strength * height);
	}
	return vertex;
}
