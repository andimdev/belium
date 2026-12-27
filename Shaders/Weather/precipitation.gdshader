// Lluvia, nieve, granizo y arena. Cada instancia es una partícula sin memoria: su sitio sale de su número y de
// `travel`, lo que ha recorrido el clima. Están ancladas al mundo dentro de una caja que sigue a la vista: la que sale
// por un lado entra por el otro. Lo lleva Source/Weather/Presentation/PrecipitationField.cs.
shader_type spatial;
render_mode unshaded, skip_vertex_transform, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

const int STREAK = 0;
const int FLAKE = 1;
const int BALL = 2;
const int GRAIN = 3;
const float SCREEN_MARGIN = 1.0; // metros que se dibujan fuera de la pantalla
const float FARTHEST = 40.0;     // más allá no se ven

uniform vec3 box_center;
uniform vec3 box_size = vec3(40.0, 18.0, 40.0);
uniform vec3 travel;
uniform vec3 fall_direction = vec3(0.0, -1.0, 0.0);
uniform float streak_length = 0.5; // en metros; en la arena, cuántas veces más largo que ancho es cada grano
uniform float width = 0.016;
uniform float sway = 0.0;
uniform float clock = 0.0;
uniform int shape = 0;
uniform vec4 tint = vec4(1.0); // lineal: ya lleva la luz de la hora

varying flat float v_alpha;
varying flat float v_shade; // cada grano de arena tiene su tono

vec3 hash31(float n) {
	vec3 p = fract(vec3(n) * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yzx + 33.33);
	return fract((p.xxy + p.yzz) * p.zyx);
}

void vertex() {
	float id = float(INSTANCE_ID);
	vec3 h = hash31(id + 1.0);
	vec3 h2 = hash31(id + 7919.0);
	float speed = (7.0 + floor(h2.x * 3.0)) / 8.0;
	vec3 corner = box_center - box_size * 0.5;
	vec3 place = corner + mod(h * box_size + travel * speed - corner, box_size);
	place.x += sin(clock * (0.8 + h2.y) + h2.z * TAU) * sway;
	place.z += cos(clock * (0.7 + h2.z) + h2.y * TAU) * sway;
	v_shade = 1.0;
	if (shape == GRAIN) {
		// Remolinos: los granos cercanos entre sí suben y bajan juntos.
		place.y += sin(clock * 1.9 + place.x * 0.55 + place.z * 0.35 + h.x) * sway * 0.7;
		v_shade = mix(0.62, 1.25, h2.x);
	}

	vec3 seen = (VIEW_MATRIX * vec4(place, 1.0)).xyz;
	float depth = -seen.z;
	vec2 half_screen = depth / vec2(PROJECTION_MATRIX[0][0], abs(PROJECTION_MATRIX[1][1])) + SCREEN_MARGIN;
	if (depth < 0.3 || depth > FARTHEST || any(greaterThan(abs(seen.xy), half_screen))) {
		VERTEX = vec3(0.0, 0.0, 1.0);
		v_alpha = 0.0;
	} else {
		// Nunca más fina que un píxel: se hace más transparente en su lugar y no parpadea.
		float pixel = 2.0 * depth / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
		float size = width * mix(0.65, 1.35, h2.y);
		if (shape == GRAIN) {
			size = width * mix(0.7, 1.7, h2.y * h2.y * h2.y); // casi todos finos y unos pocos gruesos
			pixel *= 1.7; // redondo: con menos no llega a cubrir ninguno
		}
		float shown = max(size, pixel);
		v_alpha = size / shown * smoothstep(1.5, 5.0, depth) * smoothstep(FARTHEST, FARTHEST - 10.0, depth);
		if (shape == STREAK || shape == GRAIN) {
			vec3 along = normalize((VIEW_MATRIX * vec4(fall_direction, 0.0)).xyz);
			vec3 side = cross(along, normalize(seen));
			side = dot(side, side) > 0.0001 ? normalize(side) : vec3(1.0, 0.0, 0.0);
			float reach = shape == GRAIN ? shown * streak_length : streak_length * mix(0.7, 1.3, h2.z);
			VERTEX = seen + side * VERTEX.x * shown + along * VERTEX.y * reach;
		} else {
			VERTEX = seen + vec3(VERTEX.xy * shown, 0.0);
		}
	}
	NORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float mask;
	if (shape == STREAK) {
		mask = (1.0 - p.x * p.x) * smoothstep(1.0, 0.2, abs(p.y));
	} else if (shape == BALL || shape == GRAIN) {
		mask = smoothstep(1.0, 0.75, length(p));
	} else {
		mask = smoothstep(1.0, 0.25, length(p));
	}
	ALBEDO = tint.rgb * v_shade * (shape == BALL ? 0.85 + 0.15 * -p.y : 1.0);
	ALPHA = tint.a * v_alpha * mask;
}
