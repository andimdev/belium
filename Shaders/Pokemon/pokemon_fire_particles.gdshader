// Movimiento del humo y de las pavesas del fuego de un Pokémon (nodos GPUParticles3D de PokemonFlame3D).
// Nacen en puntos de la llama que C# actualiza cada fotograma, en coordenadas del mundo: al correr dejan estela.
shader_type particles;

global uniform vec2 global_wind_direction;
global uniform float global_wind_strength;

/// Puntos de la llama (mundo) de los que sale.
uniform vec3 anchors[8];
uniform int anchor_count = 1;
/// Alto de la llama en el mundo (m): todo lo demás se mide con él.
uniform float flame_height = 0.2;
/// Radio donde nace, en alturas de llama.
uniform float spawn_radius = 0.1;
/// Velocidad de subida (alturas de llama por segundo, más una parte fija en m/s).
uniform float rise = 1.6;
uniform float rise_base = 0.12;
uniform float side_speed = 0.3;
/// Tamaño al nacer y al morir, en alturas de llama.
uniform float size_start = 0.4;
uniform float size_end = 1.5;
uniform float turbulence = 0.5;
uniform float wind = 0.12;

float rand(uint seed, float k) {
	uint h = seed ^ (uint(k) * 2654435769u);
	h = (h ^ (h >> 16u)) * 73244475u;
	h = (h ^ (h >> 16u)) * 73244475u;
	return float((h ^ (h >> 16u)) & 65535u) / 65536.0;
}

void start() {
	uint seed = RANDOM_SEED + NUMBER * 7919u;	// RANDOM_SEED es la misma para todas las de un ciclo
	float a = rand(seed, 1.0) * TAU;
	float r = sqrt(rand(seed, 2.0));
	vec3 around = vec3(cos(a) * r, rand(seed, 3.0) - 0.5, sin(a) * r);
	int index = min(int(rand(seed, 4.0) * float(anchor_count)), anchor_count - 1);
	TRANSFORM = mat4(1.0);
	TRANSFORM[3].xyz = anchors[index] + (around * spawn_radius + vec3(0.0, 0.2, 0.0)) * flame_height;	// la llama crece por encima de su malla
	VELOCITY = vec3(around.x * side_speed, rise * mix(0.75, 1.3, rand(seed, 5.0)), around.z * side_speed) * flame_height;
	VELOCITY.y += rise_base;
	CUSTOM = vec4(rand(seed, 6.0), 0.0, 0.0, 0.0);
	COLOR = vec4(1.0);
}

void process() {
	CUSTOM.y = min(CUSTOM.y + DELTA / LIFETIME, 1.0);
	float phase = CUSTOM.x * 40.0 + TIME * 5.0;
	vec3 push = vec3(sin(phase), 0.0, cos(phase * 0.83)) * turbulence * flame_height;
	push.xz += global_wind_direction * global_wind_strength * wind * CUSTOM.y;
	TRANSFORM[3].xyz += push * DELTA;
	float s = mix(size_start, size_end, sqrt(CUSTOM.y)) * mix(0.55, 1.35, CUSTOM.x) * flame_height;
	TRANSFORM[0].xyz = vec3(s, 0.0, 0.0);
	TRANSFORM[1].xyz = vec3(0.0, s, 0.0);
	TRANSFORM[2].xyz = vec3(0.0, 0.0, s);
}
