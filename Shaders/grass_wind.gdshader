shader_type spatial;
render_mode cull_disabled;

// Hierba alta (4 variantes de tall_grass instanciadas con Terrain3D) movida por
// el viento global del autoload «Viento» y por los pasos de los personajes
// (nodo GrassInteraction3D del mapa) y del Pokémon que lo sigue. Reproduce el material anterior
// (doble cara, color de vértice como albedo, roughness 0.8).
//
// Los desplazamientos se calculan en el mundo y se pasan al espacio local, así
// que funcionan aunque Terrain3D gire o escale cada mata.

global uniform vec2 global_wind_direction;
global uniform float global_wind_strength;
global uniform float global_wind_time;
global uniform float global_wind_gust;
global uniform float global_wind_turbulence;

// Interacción (los escribe GrassInteraction3D cada fotograma).
// actor: xyz = pies del personaje, w = radio de empuje (0 = sin personaje).
global uniform vec4 global_grass_actor;
// Segundo actor: el Pokémon que sigue al jugador (mismo formato; w = 0 si no hay).
global uniform vec4 global_grass_actor_2;
// Reloj compartido con los pasos (segundos).
global uniform float global_grass_clock;
// Últimos pasos: xyz = punto pisado, w = reloj del momento del paso.
global uniform vec4 global_grass_step_0;
global uniform vec4 global_grass_step_1;
global uniform vec4 global_grass_step_2;
global uniform vec4 global_grass_step_3;
global uniform vec4 global_grass_step_4;
global uniform vec4 global_grass_step_5;
global uniform vec4 global_grass_step_6;
global uniform vec4 global_grass_step_7;
global uniform vec4 global_grass_step_8;
global uniform vec4 global_grass_step_9;
global uniform vec4 global_grass_step_10;
global uniform vec4 global_grass_step_11;

uniform float roughness : hint_range(0.0, 1.0) = 0.8;
// Multiplica el color de vértice (1 = color horneado tal cual).
uniform float albedo_boost : hint_range(0.5, 3.0) = 1.0;
// Para mallas con normales hacia arriba (hierba decorativa): Godot invierte la
// normal en las caras traseras y las deja a oscuras. Activado, ambas caras
// usan la misma normal y reciben la misma luz.
uniform bool same_normal_both_sides = false;
// Altura local de la punta de la hierba: a esa altura el balanceo es completo.
uniform float sway_height = 1.0;
// Metros que se mueve la punta con brisa moderada.
uniform float flexibility = 0.08;
// Ritmo propio de la hierba (más nerviosa que los árboles).
uniform float sway_speed = 2.2;
// Inclinación con las ráfagas (relativa a la flexibilidad).
uniform float gust_bend = 1.2;
// Ancho de los frentes de ráfaga que peinan el campo.
uniform float gust_scale = 0.35;

group_uniforms pisadas;
// Metros que se aparta la punta de la hierba bajo el personaje.
uniform float push_strength : hint_range(0.0, 1.0) = 0.32;
// Cuánto se aplasta la hierba pisada (0 = nada, 1 = mucho).
uniform float flatten : hint_range(0.0, 1.0) = 0.55;
// Radio de cada pisada (m).
uniform float step_radius : hint_range(0.1, 2.0) = 0.7;
// Segundos que tarda la hierba pisada en volver a su sitio.
uniform float step_recover_time : hint_range(0.2, 4.0) = 1.0;
// Rebote al recuperarse (oscilaciones por segundo × 2π).
uniform float step_wobble : hint_range(0.0, 30.0) = 11.0;
// Más allá de esta distancia al personaje no se calcula nada.
uniform float interaction_range = 6.0;
group_uniforms;

vec2 step_push(vec4 step, vec3 world_pos, float clock) {
	float age = clock - step.w;
	if (age < 0.0 || age > step_recover_time) {
		return vec2(0.0);
	}
	vec2 d = world_pos.xz - step.xz;
	float dist = length(d);
	float k = 1.0 - smoothstep(step_radius * 0.25, step_radius, dist);
	if (k <= 0.0 || abs(world_pos.y - step.y) > 1.5) {
		return vec2(0.0);
	}
	float t = age / step_recover_time;
	// Golpe inicial rápido, después vuelve rebotando y se apaga.
	float attack = smoothstep(0.0, 0.06, age);
	float envelope = attack * (1.0 - t) * (1.0 - t);
	float wobble = cos(age * step_wobble);
	return (d / max(dist, 0.001)) * k * envelope * wobble;
}

// Empuje continuo bajo un actor (la hierba se abre mientras está encima).
vec2 actor_push(vec4 actor, vec3 world_pos) {
	if (actor.w <= 0.0) {
		return vec2(0.0);
	}
	vec2 d = world_pos.xz - actor.xz;
	float dist = length(d);
	float k = 1.0 - smoothstep(actor.w * 0.3, actor.w, dist);
	k *= step(abs(world_pos.y - actor.y), 1.5);
	return (d / max(dist, 0.001)) * k;
}

bool actor_near(vec4 actor, vec3 world_pos) {
	vec2 d = world_pos.xz - actor.xz;
	return actor.w > 0.0 && dot(d, d) < interaction_range * interaction_range;
}

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float phase = origin.x * 0.73 + origin.z * 0.41;
	float h = clamp(VERTEX.y / max(sway_height, 0.001), 0.0, 1.5);
	h *= h;

	vec2 dir = global_wind_direction;
	dir = dot(dir, dir) > 0.000001 ? normalize(dir) : vec2(1.0, 0.0);
	vec2 side = vec2(-dir.y, dir.x);
	float t = global_wind_time * sway_speed;
	float wave = sin(t + phase) * 0.65 + sin(t * 2.1 + phase * 1.9) * 0.35;
	float front = 0.5 + 0.5 * sin(dot(origin.xz, dir) * gust_scale - global_wind_time * 2.3);
	float bend = global_wind_gust * front * gust_bend;
	float flutter = sin(t * 5.3 + phase * 2.7) * 0.6 + sin(t * 9.1 + phase * 1.3) * 0.4;

	vec2 offset = dir * (wave * global_wind_strength * 0.6 + bend + global_wind_strength * 0.25);
	offset += side * flutter * global_wind_turbulence * 0.5;
	vec3 world_offset = vec3(offset.x, 0.0, offset.y) * flexibility * h;
	// Al inclinarse, la punta baja un poco para no estirarse.
	world_offset.y = -length(world_offset.xz) * 0.35;

	// ---- Pisadas ----
	vec3 world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (actor_near(global_grass_actor, world_pos) || actor_near(global_grass_actor_2, world_pos)) {
		// UV.y: 0 en la raíz de cada hoja, 1 en la punta.
		float bend_w = UV.y * UV.y;
		// Hierba bajo los pies: se abre alrededor del personaje (y del Pokémon) mientras está encima.
		vec2 push = actor_push(global_grass_actor, world_pos) + actor_push(global_grass_actor_2, world_pos);
		// Últimas pisadas: golpe hacia fuera y vuelta con rebote.
		float clock = global_grass_clock;
		push += step_push(global_grass_step_0, world_pos, clock);
		push += step_push(global_grass_step_1, world_pos, clock);
		push += step_push(global_grass_step_2, world_pos, clock);
		push += step_push(global_grass_step_3, world_pos, clock);
		push += step_push(global_grass_step_4, world_pos, clock);
		push += step_push(global_grass_step_5, world_pos, clock);
		push += step_push(global_grass_step_6, world_pos, clock);
		push += step_push(global_grass_step_7, world_pos, clock);
		push += step_push(global_grass_step_8, world_pos, clock);
		push += step_push(global_grass_step_9, world_pos, clock);
		push += step_push(global_grass_step_10, world_pos, clock);
		push += step_push(global_grass_step_11, world_pos, clock);
		float amount = min(length(push), 1.25);
		push = amount > 0.0001 ? normalize(push) * amount : vec2(0.0);
		// Desfase por hoja para que no se muevan todas igual.
		float leaf_var = 0.75 + 0.5 * UV2.x;
		vec2 tip_push = push * push_strength * leaf_var * bend_w;
		world_offset.xz += tip_push;
		// Aplastar: la punta baja al apartarse y un poco más por el peso.
		world_offset.y -= (length(tip_push) * 0.6 + amount * flatten * 0.18) * bend_w;
	}

	VERTEX += inverse(mat3(MODEL_MATRIX)) * world_offset;
}

void fragment() {
	if (same_normal_both_sides && !FRONT_FACING) {
		NORMAL = -NORMAL;
	}
	ALBEDO = COLOR.rgb * albedo_boost;
	ROUGHNESS = roughness;
}
