// Nucleo comun del agua de Belium (v5). Lo incluyen Shaders/water_pond.gdshader y Shaders/water_lake_verity.gdshader.
// Cada shader define sus valores por defecto con #define W_* antes del #include, asi el estanque y el lago comparten
// el mismo codigo y solo cambian el caracter del agua. Los valores viven en el shader (no en el .tres) a proposito:
// el editor ya descarto parametros de un .tres alguna vez.
//
// Que hace:
//  - Agua cristalina: lee la profundidad real de la escena (DEPTH_TEXTURE) y la absorbe por canal (Beer-Lambert).
//    En lo bajo se ve el fondo casi limpio; en lo hondo domina el azul profundo. Refraccion con proteccion anti-fantasma
//    y causticas sobre el fondo.
//  - Oleaje no lineal: 8 ondas de Gerstner con dispersion de aguas profundas (w = sqrt(g k)): cada longitud viaja a su
//    propia velocidad, asi que nunca se repite igual. `chaos` abre el abanico de direcciones, deforma las crestas
//    (domain warp) y agrupa las olas en trenes de distinta altura.
//  - Viento: el oleaje (swell) sigue al viento con inercia (WaterSurface3D en C# publica `sea_wind`); las arrugas
//    finas reaccionan al instante a las rafagas, con parches que viajan sobre el agua.
//  - Destellos: facetas diminutas que parpadean y reflejan el sol (o cualquier luz) en light().
//  - Espuma de orilla: nace donde el agua toca el borde (profundidad ~0), late con las olas, avanza en bandas hacia
//    la orilla y se rompe en encaje (Worley). Con viento fuerte aparecen crestas blancas.
//  - Reflejo de personajes en sprite (Cynthia al borde del estanque; mas adelante, surf): el rayo de la camara rebota
//    en la normal del oleaje y se cruza con el plano billboard del sprite. Asi el reflejo esta al reves, nace en los
//    pies y se ondula con las mismas olas y arrugas. Solo en el agua con `actor_reflection` (instance uniform que
//    pone WaterSurface3D.ReflectsActors) y solo si hay un personaje publicado (WaterReflectionCaster3D).
//
// Ruido: hash de Dave Hoskins (MIT) y ruido de gradiente con derivadas de Inigo Quilez (MIT).

#ifndef W_SHALLOW_COLOR
#define W_SHALLOW_COLOR vec3(0.12, 0.62, 0.62)
#endif
#ifndef W_DEEP_COLOR
#define W_DEEP_COLOR vec3(0.05, 0.22, 0.42)
#endif
#ifndef W_ABSORPTION
#define W_ABSORPTION vec3(2.6, 0.55, 0.22)
#endif
#ifndef W_CLARITY
#define W_CLARITY 1.0
#endif
#ifndef W_DEPTH_SCALE
#define W_DEPTH_SCALE 1.6
#endif
#ifndef W_SCATTER
#define W_SCATTER 1.0
#endif
#ifndef W_REFRACTION
#define W_REFRACTION 0.035
#endif
#ifndef W_ROUGHNESS
#define W_ROUGHNESS 0.035
#endif
#ifndef W_SUN_SPECULAR
#define W_SUN_SPECULAR 1.0
#endif
#ifndef W_EDGE_SOFTNESS
#define W_EDGE_SOFTNESS 0.12
#endif
#ifndef W_CAUSTICS
#define W_CAUSTICS 0.35
#endif
#ifndef W_CAUSTICS_SCALE
#define W_CAUSTICS_SCALE 0.9
#endif

#ifndef W_WAVE_HEIGHT
#define W_WAVE_HEIGHT 0.10
#endif
#ifndef W_WAVE_LENGTH
#define W_WAVE_LENGTH 5.0
#endif
#ifndef W_WAVE_SPEED
#define W_WAVE_SPEED 1.0
#endif
#ifndef W_CHOPPINESS
#define W_CHOPPINESS 0.6
#endif
#ifndef W_CHAOS
#define W_CHAOS 0.7
#endif
#ifndef W_CHAOS_WIND
#define W_CHAOS_WIND 0.3
#endif
#ifndef W_CALM_ENERGY
#define W_CALM_ENERGY 0.15
#endif
#ifndef W_WIND_GAIN
#define W_WIND_GAIN 0.35
#endif
#ifndef W_WIND_CURVE
#define W_WIND_CURVE 1.6
#endif
#ifndef W_ENERGY_MAX
#define W_ENERGY_MAX 2.0
#endif

#ifndef W_RIPPLE_SCALE
#define W_RIPPLE_SCALE 0.7
#endif
#ifndef W_RIPPLE_STRENGTH
#define W_RIPPLE_STRENGTH 0.10
#endif
#ifndef W_RIPPLE_SPEED
#define W_RIPPLE_SPEED 0.25
#endif
#ifndef W_RIPPLE_CALM
#define W_RIPPLE_CALM 0.15
#endif
#ifndef W_RIPPLE_GAIN
#define W_RIPPLE_GAIN 0.6
#endif
#ifndef W_GUST_PATCHES
#define W_GUST_PATCHES 0.6
#endif

#ifndef W_GLINT_DENSITY
#define W_GLINT_DENSITY 0.35
#endif
#ifndef W_GLINT_CELL
#define W_GLINT_CELL 0.07
#endif
#ifndef W_GLINT_SPREAD
#define W_GLINT_SPREAD 0.55
#endif
#ifndef W_GLINT_INTENSITY
#define W_GLINT_INTENSITY 10.0
#endif
#ifndef W_GLINT_RATE
#define W_GLINT_RATE 1.6
#endif

#ifndef W_FOAM_AMOUNT
#define W_FOAM_AMOUNT 1.0
#endif
#ifndef W_FOAM_CALM
#define W_FOAM_CALM 0.55
#endif
#ifndef W_FOAM_COLOR
#define W_FOAM_COLOR vec3(0.93, 0.96, 0.97)
#endif
#ifndef W_SHORE_FOAM_DEPTH
#define W_SHORE_FOAM_DEPTH 0.22
#endif
#ifndef W_SURGE_REACH
#define W_SURGE_REACH 0.9
#endif
#ifndef W_SURGE_SPACING
#define W_SURGE_SPACING 0.45
#endif
#ifndef W_SURGE_SPEED
#define W_SURGE_SPEED 0.22
#endif
#ifndef W_FOAM_SCALE
#define W_FOAM_SCALE 0.22
#endif
#ifndef W_WHITECAPS
#define W_WHITECAPS 0.8
#endif

#ifndef W_ACTOR_REFLECTION_STRENGTH
#define W_ACTOR_REFLECTION_STRENGTH 0.7
#endif
#ifndef W_ACTOR_REFLECTION_WOBBLE
#define W_ACTOR_REFLECTION_WOBBLE 2.0
#endif
#ifndef W_ACTOR_REFLECTION_RIPPLES
#define W_ACTOR_REFLECTION_RIPPLES 0.25
#endif
#ifndef W_ACTOR_REFLECTION_FADE
#define W_ACTOR_REFLECTION_FADE 0.55
#endif
#ifndef W_ACTOR_REFLECTION_TINT
#define W_ACTOR_REFLECTION_TINT 0.2
#endif

// ---------------------------------------------------------------- entradas globales (autoload Viento)
global uniform vec2 global_wind_direction;
global uniform float global_wind_strength;
global uniform float global_wind_gust;
global uniform float global_wind_turbulence;

// Las escribe Source/World/Water/WaterSurface3D.cs en cada malla de agua. Con sea_wind < 0 (editor, o sin el nodo)
// el shader lee el viento global directamente, sin inercia.
instance uniform float sea_wind = -1.0;
instance uniform vec2 sea_direction = vec2(0.0, 0.0);
// Reloj del oleaje: WaterSurface3D lo avanza mas lento con viento suave y mas rapido con tormenta, sin saltos de fase.
// < 0 = TIME * wave_speed.
instance uniform float sea_clock = -1.0;

// Reflejo de personajes. Los globales los escribe Source/World/Water/WaterReflectionCaster3D.cs (uno por personaje
// que se refleja; hoy, el jugador):
//  base   = (x, y, z) del centro inferior del sprite (pies) en el mundo; w = intensidad 0..1 (0 = nadie cerca del agua)
//  quad   = (ancho, alto) del sprite en metros, desvio lateral del centro (m) y flip_h (0/1)
//  region = rectangulo UV del cuadro actual dentro de la hoja (u0, v0, u1, v1)
global uniform vec4 global_reflect_actor_base;
global uniform vec4 global_reflect_actor_quad;
global uniform vec4 global_reflect_actor_region;
global uniform sampler2D global_reflect_actor_texture : source_color, filter_nearest, repeat_disable;
// Segunda ranura: modelos 3D (hoy, el Pokémon seguidor). La escribe Source/World/Water/WaterReflectionModel3D.cs:
// una cámara en el reflejo de la cámara del juego (bajo el agua) fotografía el modelo a una textura, y aquí se usa
// como una tarjeta vertical en el modelo, igual que el sprite. base = centro inferior de la tarjeta (w = intensidad),
// quad = (ancho, alto, 0, 0).
global uniform vec4 global_reflect_actor2_base;
global uniform vec4 global_reflect_actor2_quad;
global uniform sampler2D global_reflect_actor2_texture : source_color, filter_linear, repeat_disable;
// 0 = esta agua no refleja personajes. WaterSurface3D lo pone a 1 con ReflectsActors (hoy solo el estanque).
instance uniform float actor_reflection = 0.0;

#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
#include "res://Shaders/compatibility_output.gdshaderinc"
#endif
uniform sampler2D w_screen : hint_screen_texture, filter_linear_mipmap, repeat_disable;
uniform sampler2D w_depth : hint_depth_texture, filter_nearest, repeat_disable;

// ---------------------------------------------------------------- parametros
group_uniforms color_y_claridad;
uniform vec3 shallow_color : source_color = W_SHALLOW_COLOR;   // color que dispersa el agua poco profunda (turquesa)
uniform vec3 deep_color : source_color = W_DEEP_COLOR;         // color de lo hondo (azul profundo)
uniform vec3 absorption = W_ABSORPTION;          // absorcion por metro (r, g, b): el rojo se apaga primero
uniform float clarity : hint_range(0.1, 6.0) = W_CLARITY;      // mas = agua mas cristalina (divide la absorcion)
uniform float depth_scale = W_DEPTH_SCALE;       // metros hasta que el color pasa de turquesa a azul profundo
uniform float scatter : hint_range(0.0, 2.0) = W_SCATTER;      // cuanto color propio aporta el agua turbia/honda
uniform float refraction : hint_range(0.0, 0.2) = W_REFRACTION;  // distorsion del fondo
uniform float caustics : hint_range(0.0, 2.0) = W_CAUSTICS;    // luz ondulada sobre el fondo poco profundo
uniform float caustics_scale = W_CAUSTICS_SCALE; // metros por celda de las causticas
uniform float edge_softness = W_EDGE_SOFTNESS;   // metros de profundidad en que el borde se funde con el suelo

group_uniforms superficie;
uniform float roughness : hint_range(0.0, 1.0) = W_ROUGHNESS;
uniform float sun_specular : hint_range(0.0, 4.0) = W_SUN_SPECULAR;

group_uniforms oleaje;
uniform float wave_height = W_WAVE_HEIGHT;       // altura (m) de la ola mayor con energia 1
uniform float wave_length = W_WAVE_LENGTH;       // longitud (m) de la ola dominante
uniform float wave_speed = W_WAVE_SPEED;         // 1 = velocidad fisica de aguas profundas
uniform float choppiness : hint_range(0.0, 1.5) = W_CHOPPINESS;  // crestas afiladas y valles anchos
uniform float chaos : hint_range(0.0, 3.0) = W_CHAOS;            // 0 = olas ordenadas, 1 = lago irregular, 2-3 = mar cruzado y caotico
uniform float chaos_wind : hint_range(0.0, 1.0) = W_CHAOS_WIND;  // caos extra con la turbulencia del viento
uniform float calm_energy = W_CALM_ENERGY;       // energia sin viento
uniform float wind_gain = W_WIND_GAIN;           // energia que suma el viento
uniform float wind_curve = W_WIND_CURVE;         // >1: el oleaje crece mas rapido que el viento (no lineal)
uniform float energy_max = W_ENERGY_MAX;

group_uniforms arrugas;
uniform float ripple_scale = W_RIPPLE_SCALE;     // metros de las arrugas mas grandes
uniform float ripple_strength = W_RIPPLE_STRENGTH;
uniform float ripple_speed = W_RIPPLE_SPEED;
uniform float ripple_calm = W_RIPPLE_CALM;       // arrugas sin viento
uniform float ripple_gain = W_RIPPLE_GAIN;       // arrugas que suma el viento (al instante, con las rafagas)
uniform float gust_patches : hint_range(0.0, 1.0) = W_GUST_PATCHES;  // parches de rafaga que viajan sobre el agua

group_uniforms destellos;
uniform float glint_density : hint_range(0.0, 1.0) = W_GLINT_DENSITY;
uniform float glint_cell = W_GLINT_CELL;         // metros por faceta
uniform float glint_spread : hint_range(0.0, 1.0) = W_GLINT_SPREAD;  // inclinacion de las facetas (mas = destellos en mas zonas)
uniform float glint_intensity = W_GLINT_INTENSITY;
uniform float glint_rate = W_GLINT_RATE;         // parpadeos por segundo

group_uniforms espuma;
uniform float foam_amount : hint_range(0.0, 2.0) = W_FOAM_AMOUNT;  // 0 = sin espuma
uniform float foam_calm : hint_range(0.0, 1.0) = W_FOAM_CALM;      // espuma que queda sin viento (0..1)
uniform vec3 foam_color : source_color = W_FOAM_COLOR;
uniform float shore_foam_depth = W_SHORE_FOAM_DEPTH;  // metros de agua en que aparece la espuma de contacto
uniform float surge_reach = W_SURGE_REACH;       // hasta que profundidad llegan las bandas que rompen en la orilla
uniform float surge_spacing = W_SURGE_SPACING;   // metros de profundidad entre bandas
uniform float surge_speed = W_SURGE_SPEED;       // bandas por segundo
uniform float foam_scale = W_FOAM_SCALE;         // metros por burbuja del encaje
uniform float whitecaps : hint_range(0.0, 2.0) = W_WHITECAPS;  // crestas blancas con viento fuerte

group_uniforms reflejo_personajes;
uniform float actor_reflection_strength : hint_range(0.0, 1.0) = W_ACTOR_REFLECTION_STRENGTH;  // opacidad del reflejo
uniform float actor_reflection_wobble : hint_range(0.0, 10.0) = W_ACTOR_REFLECTION_WOBBLE;     // cuanto lo ondulan olas y arrugas
uniform float actor_reflection_ripples : hint_range(0.0, 1.0) = W_ACTOR_REFLECTION_RIPPLES;  // cuanto pesan las arrugas finas (mas = se rompe)
uniform float actor_reflection_fade : hint_range(0.0, 1.0) = W_ACTOR_REFLECTION_FADE;          // se desvanece de los pies a la cabeza
uniform float actor_reflection_tint : hint_range(0.0, 1.0) = W_ACTOR_REFLECTION_TINT;          // cuanto lo tine el color del agua
group_uniforms;

// Varyings: los declara cada shader (w_rest, w_glint) y se pasan como parametros, porque Godot no deja escribirlos
// desde funciones propias.

// ---------------------------------------------------------------- ruido
vec2 w_hash22(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.xx + p3.yz) * p3.zy);
}

float w_hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

// ruido de gradiente: (valor, d/dx, d/dy), valor aprox. -0.7..0.7
vec3 w_noised(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	vec2 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
	vec2 ga = w_hash22(i) * 2.0 - 1.0;
	vec2 gb = w_hash22(i + vec2(1.0, 0.0)) * 2.0 - 1.0;
	vec2 gc = w_hash22(i + vec2(0.0, 1.0)) * 2.0 - 1.0;
	vec2 gd = w_hash22(i + vec2(1.0, 1.0)) * 2.0 - 1.0;
	float va = dot(ga, f);
	float vb = dot(gb, f - vec2(1.0, 0.0));
	float vc = dot(gc, f - vec2(0.0, 1.0));
	float vd = dot(gd, f - vec2(1.0, 1.0));
	float k = va - vb - vc + vd;
	float v = va + u.x * (vb - va) + u.y * (vc - va) + u.x * u.y * k;
	vec2 d = ga + u.x * (gb - ga) + u.y * (gc - ga) + u.x * u.y * (ga - gb - gc + gd) + du * (u.yx * k + vec2(vb, vc) - va);
	return vec3(v, d);
}

float w_noise(vec2 p) {
	return w_noised(p).x;
}

// Worley: (F1, F2) con puntos que se mueven
vec2 w_worley(vec2 p, float t) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	float f1 = 8.0;
	float f2 = 8.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 g = vec2(float(x), float(y));
			vec2 h = w_hash22(i + g);
			vec2 o = 0.5 + 0.42 * sin(t + 6.2831853 * h);
			float d = length(g + o - f);
			if (d < f1) {
				f2 = f1;
				f1 = d;
			} else if (d < f2) {
				f2 = d;
			}
		}
	}
	return vec2(f1, f2);
}

// ---------------------------------------------------------------- estado del mar
vec2 w_wind_dir() {
	vec2 d = dot(sea_direction, sea_direction) > 0.0001 ? sea_direction : global_wind_direction;
	return dot(d, d) > 0.0001 ? normalize(d) : vec2(0.7071, 0.7071);
}

// energia del oleaje (lenta). sea_wind llega ya suavizado desde C#.
float w_swell_energy() {
	float wind = sea_wind >= 0.0 ? sea_wind : global_wind_strength * (1.0 + 0.35 * global_wind_gust);
	return clamp(calm_energy + wind_gain * pow(max(wind, 0.0), wind_curve), 0.0, energy_max);
}

// energia de las arrugas (instantanea: responde a cada rafaga)
float w_ripple_energy() {
	return ripple_calm + ripple_gain * global_wind_strength * (1.0 + global_wind_gust);
}

float w_chaos() {
	return clamp(chaos + chaos_wind * global_wind_turbulence, 0.0, 3.0);
}

// ---------------------------------------------------------------- oleaje (Gerstner, 8 ondas)
const int W_WAVES = 8;
const float W_LEN[8] = float[8](1.0, 0.77, 0.61, 0.5, 0.39, 0.31, 0.24, 0.18);
const float W_ANG[8] = float[8](0.0, 0.62, -0.48, 1.15, -0.95, 0.27, -1.4, 1.62);
const float W_PHASE[8] = float[8](0.0, 1.7, 4.1, 2.6, 5.3, 0.9, 3.7, 6.0);

// Amplitud de cada onda en este punto: la altura sube con la energia y los trenes de olas (envolvente lenta)
// suben y bajan solos. Se calcula por vertice (varia lento) y llega interpolado al fragment.
// Devuelve las 8 amplitudes en dos vec4 (ondas 0..3 y 4..7).
void w_wave_amps(vec2 p, float energy, float chaos_v, float t, out vec4 a0, out vec4 a1) {
	a0 = vec4(0.0);
	a1 = vec4(0.0);
	for (int i = 0; i < W_WAVES; i++) {
		float lambda = wave_length * W_LEN[i];
		float env = 1.0 + min(chaos_v, 1.5) * 1.1 * w_noise(p / (lambda * 3.5) + vec2(float(i) * 7.31, t * 0.045 + float(i) * 1.7));
		float a = wave_height * energy * W_LEN[i] * max(env, 0.0);
		if (i < 4) {
			a0[i] = a;
		} else {
			a1[i - 4] = a;
		}
	}
}

// Deformacion de las crestas (domain warp): las lineas de ola se curvan y se cortan.
vec2 w_warp(vec2 p, float chaos_v, float t) {
	float s = wave_length * 2.8;
	vec2 w = vec2(w_noise(p / s + vec2(t * 0.019, 3.1)), w_noise(p / s + vec2(17.7, -t * 0.016)));
	return p + min(chaos_v, 2.0) * wave_length * 0.45 * w;
}

// Desplazamiento (m) del punto q (x, z del mundo, ya deformado). Si want_normal, tambien la normal analitica.
vec3 w_gerstner(vec2 q, vec2 dir, float chaos_v, float t, vec4 a0, vec4 a1, bool want_normal, out vec3 normal) {
	float base = atan(dir.y, dir.x);
	float spread = 0.22 + 1.03 * chaos_v;   // con caos > 1 el abanico sigue abriendose (mar cruzado)
	vec3 disp = vec3(0.0);
	vec3 tx = vec3(1.0, 0.0, 0.0);
	vec3 tz = vec3(0.0, 0.0, 1.0);
	float tw = sea_clock >= 0.0 ? sea_clock * wave_speed : t * wave_speed;
	for (int i = 0; i < W_WAVES; i++) {
		float a = i < 4 ? a0[i] : a1[i - 4];
		float ang = base + W_ANG[i] * spread;
		vec2 d = vec2(cos(ang), sin(ang));
		float k = 6.2831853 / (wave_length * W_LEN[i]);
		float w = sqrt(9.81 * k);   // dispersion: cada longitud a su velocidad
		float th = k * dot(d, q) - w * tw + W_PHASE[i];
		float steep = min(choppiness, 0.85 / (k * a * float(W_WAVES) + 0.0001));
		float c = cos(th);
		float sn = sin(th);
		disp.x += steep * a * d.x * c;
		disp.z += steep * a * d.y * c;
		disp.y += a * sn;
		if (want_normal) {
			float ka = k * a;
			tx += vec3(-steep * ka * d.x * d.x * sn, ka * d.x * c, -steep * ka * d.x * d.y * sn);
			tz += vec3(-steep * ka * d.x * d.y * sn, ka * d.y * c, -steep * ka * d.y * d.y * sn);
		}
	}
	normal = want_normal ? normalize(cross(tz, tx)) : vec3(0.0, 1.0, 0.0);
	return disp;
}

// ---------------------------------------------------------------- arrugas finas (solo normal)
vec2 w_ripple_slope(vec2 p, vec2 dir, float chaos_v, float t, float pix) {
	vec2 perp = vec2(-dir.y, dir.x);
	vec2 q = p + min(chaos_v, 1.5) * ripple_scale * 0.9 * vec2(w_noise(p * 0.21 + vec2(t * 0.05, 0.0)), w_noise(p * 0.21 + vec2(9.2, -t * 0.04)));
	vec2 slope = vec2(0.0);
	float lam = ripple_scale;
	float amp = 1.0;
	for (int i = 0; i < 3; i++) {
		float fi = float(i);
		float f = 1.0 / lam;
		float fade = 1.0 - smoothstep(0.15, 0.45, pix * f);   // apaga las octavas mas finas que un pixel
		float ca = cos(fi * 2.4);
		float sa = sin(fi * 2.4);
		mat2 rot = mat2(vec2(ca, sa), vec2(-sa, ca));
		vec2 drift = (dir * (1.0 - 0.3 * fi) + perp * (0.35 * fi - 0.2)) * ripple_speed * (1.0 + 0.6 * fi);
		vec3 n = w_noised(rot * (q - drift * t) * f + vec2(fi * 13.7));
		slope += amp * fade * (transpose(rot) * n.yz) * f * lam;
		lam *= 0.47;
		amp *= 0.62;
	}
	return slope;
}

// ---------------------------------------------------------------- vertex
// Desplaza el vertice y devuelve lo que el fragment reutiliza (varian lento, asi se calculan por vertice):
// posicion de reposo, amplitudes de las 8 ondas y el desvio del domain warp.
void w_vertex_displace(inout vec3 vertex, mat4 model, out vec3 rest, out vec4 a0, out vec4 a1, out vec2 warp_off) {
	vec3 wp = (model * vec4(vertex, 1.0)).xyz;
	float t = TIME;
	float chaos_v = w_chaos();
	w_wave_amps(wp.xz, w_swell_energy(), chaos_v, t, a0, a1);
	vec2 q = w_warp(wp.xz, chaos_v, t);
	vec3 unused_n;
	vec3 d = w_gerstner(q, w_wind_dir(), chaos_v, t, a0, a1, false, unused_n);
	vertex += inverse(mat3(model)) * d;
	rest = wp;
	warp_off = q - wp.xz;
}

// ---------------------------------------------------------------- reflejo de personajes
// Rayo camara -> superficie, rebotado en la normal del agua (n, mundo), cruzado con el plano del sprite. El plano es
// el mismo billboard en Y que dibuja Shaders/character_sprite_lit.gdshader (mira a la camara, vertical).
// n_swell es la normal del oleaje (Gerstner) y slope la pendiente de las arrugas finas: el reflejo sigue sobre todo a
// las mini olas y solo un poco a las arrugas, que lo harian anicos.
// Devuelve el color del sprite en ese punto y su opacidad (0 si el rayo no da en el personaje).
// Punto del plano de la tarjeta (s, h en 0..1) que ve el rayo reflejado, y su distancia t. z < 0 = no da.
vec3 w_actor_card_hit(vec3 surf_w, vec3 r, mat4 inv_view, vec3 base, vec4 q) {
	vec3 side = cross(vec3(0.0, 1.0, 0.0), inv_view[2].xyz);
	if (dot(side, side) < 1e-8) {
		side = inv_view[0].xyz;
	}
	side = normalize(side);
	vec3 face = cross(side, vec3(0.0, 1.0, 0.0));
	float denom = dot(r, face);
	if (abs(denom) < 1e-4 || q.x <= 0.0 || q.y <= 0.0) {
		return vec3(0.0, 0.0, -1.0);
	}
	float t = dot(base - surf_w, face) / denom;
	if (t <= 0.0) {
		return vec3(0.0, 0.0, -1.0);
	}
	vec3 hit = surf_w + r * t;
	float s = dot(hit - base, side) / q.x - q.z / q.x + 0.5;
	float h = (hit.y - base.y) / q.y;
	if (s < 0.0 || s > 1.0 || h < 0.0 || h > 1.0) {
		return vec3(0.0, 0.0, -1.0);
	}
	return vec3(s, h, t);
}

vec4 w_actor_reflection(vec3 surf_w, vec3 n_swell, vec2 slope, mat4 inv_view) {
	vec3 cam = inv_view[3].xyz;
	// las olas del estanque son muy suaves: se exagera su pendiente solo para el reflejo
	vec2 tilt = (n_swell.xz / max(n_swell.y, 0.2) - slope * actor_reflection_ripples) * actor_reflection_wobble;
	vec3 nr = normalize(vec3(tilt.x, 1.0, tilt.y));
	vec3 r = reflect(normalize(surf_w - cam), nr);
	if (r.y <= 0.0) {
		return vec4(0.0);
	}
	// Personaje en sprite (ranura 1) y modelo 3D (ranura 2): si los dos dan, tapa el más cercano al agua.
	vec4 best = vec4(0.0);
	float best_t = 1e9;
	if (global_reflect_actor_base.w > 0.001) {
		vec4 q = global_reflect_actor_quad;
		vec3 hit = w_actor_card_hit(surf_w, r, inv_view, global_reflect_actor_base.xyz, q);
		if (hit.z > 0.0) {
			float s = q.w > 0.5 ? 1.0 - hit.x : hit.x;
			vec4 reg = global_reflect_actor_region;
			vec4 c = textureLod(global_reflect_actor_texture, vec2(mix(reg.x, reg.z, s), mix(reg.w, reg.y, hit.y)), 0.0);
			float a = step(0.5, c.a) * (1.0 - hit.y * actor_reflection_fade) * global_reflect_actor_base.w;
			if (a > 0.001) {
				best = vec4(c.rgb, a);
				best_t = hit.z;
			}
		}
	}
	if (global_reflect_actor2_base.w > 0.001) {
		vec3 hit = w_actor_card_hit(surf_w, r, inv_view, global_reflect_actor2_base.xyz, global_reflect_actor2_quad);
		if (hit.z > 0.0 && hit.z < best_t) {
			vec4 c = textureLod(global_reflect_actor2_texture, vec2(hit.x, 1.0 - hit.y), 0.0);
			float a = smoothstep(0.35, 0.65, c.a) * (1.0 - hit.y * actor_reflection_fade) * global_reflect_actor2_base.w;
			if (a > 0.001) {
				best = vec4(c.rgb, a);
			}
		}
	}
	return best;
}

// ---------------------------------------------------------------- fragment
vec3 w_view_from_depth(vec2 uv, float raw, mat4 inv_proj) {
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	raw = raw * 2.0 - 1.0;	// OpenGL: la profundidad va de -1 a 1
#endif
	vec4 v = inv_proj * vec4(uv * 2.0 - 1.0, raw, 1.0);
	return v.xyz / v.w;
}

// Causticas: red de lineas de luz (bordes de Worley) deformada por las mismas arrugas de la superficie.
float w_caustics(vec2 p, vec2 slope, float t) {
	vec2 a = w_worley(p / caustics_scale + slope * 1.5, t * 0.9);
	float la = 1.0 - smoothstep(0.0, 0.3, a.y - a.x);
	return la * la * 1.1 + 0.15 * la;
}

void w_fragment(
	vec3 rest, vec4 a0, vec4 a1, vec2 warp_off, vec2 screen_uv, vec3 vertex, vec3 view, mat4 view_m, mat4 inv_view, mat4 inv_proj,
	out vec3 albedo, out vec3 emission, out vec3 normal_v, out float rough, out float spec, out vec4 glint
) {
	float t = TIME;
	vec2 p = rest.xz;
	vec2 dir = w_wind_dir();
	float chaos_v = w_chaos();
	float energy = w_swell_energy();
	float energy_n = clamp(energy / max(energy_max, 0.001), 0.0, 1.0);
	float pix = length(fwidth(p));

	// --- normal del oleaje (analitica, por pixel)
	vec3 n;
	vec3 d0 = w_gerstner(p + warp_off, dir, chaos_v, t, a0, a1, true, n);

	// --- arrugas: reaccionan al instante a las rafagas; los parches de rafaga viajan con el viento
	float ripple_e = w_ripple_energy();
	float patch = smoothstep(-0.35, 0.45, w_noise((p - dir * t * (1.2 + global_wind_strength)) / 11.0));
	ripple_e *= mix(1.0, 0.25 + 1.1 * patch, gust_patches);
	vec2 slope = w_ripple_slope(p, dir, chaos_v, t, pix) * ripple_strength * ripple_e;
	vec3 n_swell = n;
	n = normalize(n + vec3(-slope.x, 0.0, -slope.y));
	normal_v = normalize((view_m * vec4(n, 0.0)).xyz);

	// --- profundidad real bajo el agua
	float raw = textureLod(w_depth, screen_uv, 0.0).r;
	vec3 scene_v = w_view_from_depth(screen_uv, raw, inv_proj);
	float path = max(length(scene_v - vertex), 0.0);
	vec3 surf_w = (inv_view * vec4(vertex, 1.0)).xyz;
	float depth_v = max(surf_w.y - (inv_view * vec4(scene_v, 1.0)).y, 0.0);

	// --- refraccion (sin fantasmas: si la muestra desviada cae delante del agua, se usa la original)
	vec2 uv = screen_uv;
	vec2 offset = normal_v.xy * refraction * clamp(depth_v, 0.0, 1.5) / (1.0 + 0.04 * max(-vertex.z, 0.0));
	vec2 uv2 = clamp(screen_uv + offset, vec2(0.001), vec2(0.999));
	float raw2 = textureLod(w_depth, uv2, 0.0).r;
	vec3 scene_v2 = w_view_from_depth(uv2, raw2, inv_proj);
	if (scene_v2.z < vertex.z) {
		uv = uv2;
		scene_v = scene_v2;
		path = max(length(scene_v - vertex), 0.0);
		depth_v = max(surf_w.y - (inv_view * vec4(scene_v, 1.0)).y, 0.0);
	}
	vec3 bottom_w = (inv_view * vec4(scene_v, 1.0)).xyz;

	// --- absorcion: el fondo se ve tanto mas limpio cuanto menos agua atraviesa la luz
	vec3 trans = exp(-absorption / max(clarity, 0.01) * path);
	float blur = clamp(depth_v * 0.6, 0.0, 2.5);   // lo hondo se ve algo borroso
	vec3 refr = textureLod(w_screen, uv, blur).rgb;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	refr = from_display(refr);	// OpenGL: la pantalla ya guarda el color final
#endif
	float caust_w = caustics * exp(-depth_v * 0.9) * smoothstep(0.05, 0.6, depth_v);   // se enfocan con algo de agua encima
	if (caust_w > 0.02) {
		refr *= 1.0 + w_caustics(bottom_w.xz, slope / max(ripple_strength, 0.001), t) * caust_w;
	}
	vec3 scatter_col = mix(shallow_color, deep_color, 1.0 - exp(-depth_v / max(depth_scale, 0.01)));

#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	scatter_col *= 1.3;	// en OpenGL al agua le llega menos luz del cielo y del sol (Source/Graphics/OpenGlOutput.cs)
#endif

	// --- espuma
	float foam = 0.0;
	if (foam_amount > 0.0) {
		float metric = min(depth_v, path * 0.7);
		float nz = w_noise(p * 0.45 + vec2(t * 0.06, 0.0));
		float contact = 1.0 - smoothstep(0.0, shore_foam_depth * (0.6 + 0.9 * energy_n) * (0.8 + 0.4 * nz), metric);
		float s = fract(metric / max(surge_spacing, 0.01) + t * surge_speed * (0.55 + 0.9 * energy_n) + nz * 0.9);
		float band = smoothstep(0.0, 0.07, s) * (1.0 - smoothstep(0.07, 0.75, s));
		float reach = 1.0 - smoothstep(0.0, surge_reach * (0.5 + 0.8 * energy_n), metric);
		float shore = max(contact, band * reach);
		// crestas blancas: solo con viento fuerte, en vetas alargadas a favor del viento
		float caps = 0.0;
		if (whitecaps > 0.0 && energy_n > 0.3) {
			float crest = clamp(d0.y / max(wave_height * energy * 1.5, 0.0001), 0.0, 1.0);
			vec2 perp = vec2(-dir.y, dir.x);
			float streak = smoothstep(0.05, 0.5, w_noise(vec2(dot(p, dir) * 0.22, dot(p, perp) * 0.9) + vec2(0.0, t * 0.05)));
			caps = smoothstep(0.6, 1.0, crest) * smoothstep(0.3, 0.95, energy_n) * whitecaps * streak;
		}
		if (shore + caps > 0.01) {
			vec2 flow = p - dir * t * 0.12;
			vec2 w1 = w_worley(flow / foam_scale, t * 0.8);
			vec2 w2 = w_worley(flow / (foam_scale * 2.3) + vec2(3.3, 7.1), t * 0.5);
			float web = 1.0 - smoothstep(0.0, 0.2, w1.y - w1.x);
			float blobs = 1.0 - smoothstep(0.1, 0.7, w2.x);
			// burbujas agrupadas: el encaje solo aparece donde hay grumos, asi no se ve una red regular
			float pattern = clamp(0.8 * blobs + 0.45 * web * smoothstep(0.15, 0.7, blobs) + 0.15 * nz, 0.0, 1.0);
			float f_shore = clamp((shore * 1.35 - (1.0 - pattern)) / 0.35, 0.0, 1.0);
			float f_caps = clamp((caps * 1.15 - (1.0 - clamp(0.45 * web + 0.7 * blobs, 0.0, 1.0))) / 0.4, 0.0, 1.0) * 0.8;
			foam = max(f_shore, f_caps);
			foam *= foam_amount * mix(foam_calm, 1.0, energy_n) * smoothstep(0.0, 0.025, depth_v + 0.02);
			foam = clamp(foam, 0.0, 0.95);
		}
	}

	// --- composicion: transmision (emision, ya iluminada por la escena) + color propio (albedo, se ilumina)
	float ndv = clamp(dot(normal_v, view), 0.0, 1.0);
	float fresnel = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
	float edge = smoothstep(0.0, max(edge_softness, 0.001), depth_v);
	emission = refr * trans * (1.0 - fresnel * edge) * (1.0 - foam);
	albedo = scatter_col * (1.0 - trans) * scatter * (1.0 - foam) + foam_color * foam;
	rough = mix(roughness, 0.75, foam);
	spec = 0.25 * edge * (1.0 - foam);

	// --- reflejo de personajes: va en el albedo para que lo ilumine la misma luz que al resto (sol, luna, faroles)
	float actor_k = 0.0;
	if (actor_reflection > 0.001 && (global_reflect_actor_base.w > 0.001 || global_reflect_actor2_base.w > 0.001)) {
		vec4 ar = w_actor_reflection(surf_w, n_swell, slope, inv_view);
		actor_k = ar.a * actor_reflection * actor_reflection_strength
			* (1.0 - foam) * smoothstep(0.0, 0.06, depth_v);
		if (actor_k > 0.001) {
			vec3 col = mix(ar.rgb, ar.rgb * scatter_col * 2.2, actor_reflection_tint);
			albedo = mix(albedo, col, actor_k);
			emission *= 1.0 - actor_k;
			spec *= 1.0 - 0.6 * actor_k;
		}
	}

	// --- destellos: faceta pequena por celda, inclinada al azar, que vive unos instantes
	vec2 gc = p / max(glint_cell, 0.005);
	vec2 cell = floor(gc);
	vec2 h = w_hash22(cell);
	float h3 = w_hash12(cell + 71.3);
	float life = fract(t * glint_rate * (0.6 + 0.8 * h.x) + h3);
	float blink = pow(sin(life * 3.14159265), 6.0);
	float dot_m = 1.0 - smoothstep(0.18, 0.34, length(fract(gc) - (0.25 + 0.5 * h)));
	float density = glint_density * clamp(0.25 + ripple_e * 0.6 + energy_n * 0.8, 0.0, 1.0);
	float mask = step(h3, density) * blink * dot_m * edge * (1.0 - foam) * (1.0 - actor_k);
	mask *= 1.0 - smoothstep(0.5, 1.0, pix / max(glint_cell, 0.005));   // sin parpadeo de lejos
	vec3 tilt = vec3(h.x * 2.0 - 1.0, 0.0, h.y * 2.0 - 1.0) * glint_spread;
	vec3 ng = normalize(n + tilt);
	glint = vec4(normalize((view_m * vec4(ng, 0.0)).xyz), mask);
}

// ---------------------------------------------------------------- luz
void w_light(
	vec3 normal, vec3 light, vec3 view, vec3 light_color, float attenuation, float rough, vec4 glint,
	inout vec3 diffuse, inout vec3 specular
) {
	float ndl = clamp(dot(normal, light), 0.0, 1.0);
	diffuse += ndl * attenuation * light_color / 3.14159265;

	vec3 hv = normalize(view + light);
	float ndh = clamp(dot(normal, hv), 0.0, 1.0);
	float ndv = clamp(dot(normal, view), 0.001, 1.0);
	float vh = clamp(dot(view, hv), 0.0, 1.0);
	float a = max(rough * rough, 0.0015);
	float a2 = a * a;
	float dd = ndh * ndh * (a2 - 1.0) + 1.0;
	float dist = a2 / (3.14159265 * dd * dd);
	float fr = 0.02 + 0.98 * pow(1.0 - vh, 5.0);
	float k = a * 0.5;
	float geo = (ndl / (ndl * (1.0 - k) + k)) * (ndv / (ndv * (1.0 - k) + k));
	float brdf = dist * fr * geo / max(4.0 * ndl * ndv, 0.001);
	specular += brdf * ndl * attenuation * light_color * sun_specular;

	// destello: la faceta tiene que reflejar la luz justo hacia la camara
	if (glint.w > 0.001) {
		vec3 r = reflect(-light, glint.xyz);
		float g = pow(clamp(dot(r, view), 0.0, 1.0), 350.0);
		specular += g * glint.w * glint_intensity * attenuation * light_color;
	}
}
