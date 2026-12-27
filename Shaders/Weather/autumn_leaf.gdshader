// Hoja seca que cae de un árbol, planea con el viento y reposa un momento en el suelo. MODEL_MATRIX lleva los datos de la
// instancia: posición en el suelo bajo la copa, desvío del viento al nacer y altura de la que cae.
// INSTANCE_CUSTOM: x = segundo en que nació, y = azar, z = tamaño (m), w = color.
// Lo lleva Source/Weather/Presentation/LeafFall.cs.
shader_type spatial;
render_mode skip_vertex_transform, cull_disabled, depth_draw_opaque, diffuse_lambert_wrap, specular_disabled;

const float FALL_SPEED = 0.75;
const float REST_SECONDS = 1.8;

uniform float clock = 0.0;
uniform vec2 drift;

varying flat vec3 v_color;

mat3 turn(vec3 axis, float angle) {
	float s = sin(angle);
	float c = cos(angle);
	float k = 1.0 - c;
	return mat3(
		vec3(axis.x * axis.x * k + c, axis.y * axis.x * k + axis.z * s, axis.z * axis.x * k - axis.y * s),
		vec3(axis.x * axis.y * k - axis.z * s, axis.y * axis.y * k + c, axis.z * axis.y * k + axis.x * s),
		vec3(axis.x * axis.z * k + axis.y * s, axis.y * axis.z * k - axis.x * s, axis.z * axis.z * k + c));
}

void vertex() {
	float age = clock - INSTANCE_CUSTOM.x;
	float luck = INSTANCE_CUSTOM.y;
	vec3 born = MODEL_MATRIX[0].xyz; // desvío al nacer (xz) y altura
	float fall_time = born.z / (FALL_SPEED * mix(0.8, 1.25, luck));
	float left = fall_time + REST_SECONDS - age;
	vec3 normal = vec3(0.0, 1.0, 0.0);
	if (age < 0.0 || left <= 0.0) {
		VERTEX = vec3(0.0, 0.0, 1.0);
	} else {
		float t = min(age, fall_time);
		float airborne = 1.0 - t / fall_time;
		vec2 blown = (drift - born.xy) * (t / max(age, 0.001));
		vec3 place = MODEL_MATRIX[3].xyz + vec3(blown.x, born.z * airborne + 0.04, blown.y);
		float swing = t * (1.6 + luck) + luck * 40.0;
		place.xz += vec2(sin(swing), cos(swing * 0.8)) * 0.28 * min(t, 1.0);
		float settle = smoothstep(0.0, 0.12, airborne);
		mat3 pose = turn(normalize(vec3(luck - 0.5, 0.25, 0.7 - luck)), (swing * 1.7) * settle);
		pose = turn(vec3(0.0, 1.0, 0.0), luck * TAU) * pose;
		float size = INSTANCE_CUSTOM.z * smoothstep(0.0, 0.4, age) * smoothstep(0.0, 0.7, left);
		vec3 corner = pose * vec3(VERTEX.x * size * 0.62, 0.0, VERTEX.y * size);
		normal = pose * normal;
		normal *= sign(normal.y + 0.0001);
		VERTEX = (VIEW_MATRIX * vec4(place + corner, 1.0)).xyz;
	}
	NORMAL = normalize((VIEW_MATRIX * vec4(normal, 0.0)).xyz);
	float tone = INSTANCE_CUSTOM.w;
	v_color = tone < 0.4 ? vec3(0.62, 0.20, 0.03) : tone < 0.75 ? vec3(0.72, 0.36, 0.04) : vec3(0.36, 0.13, 0.04);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	// Silueta de hoja: dos arcos que se juntan en las puntas, con el nervio central más oscuro.
	float half_width = (1.0 - p.y * p.y) * 0.95;
	if (abs(p.x) > half_width) {
		discard;
	}
	ALBEDO = v_color * (abs(p.x) < 0.1 ? 0.65 : 1.0);
	BACKLIGHT = v_color * 0.3;
}
