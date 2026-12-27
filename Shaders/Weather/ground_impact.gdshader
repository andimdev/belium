// Salpicadura de una gota (anillo que se abre en el suelo) o rebote de un granizo (bolita con dos saltos).
// INSTANCE_CUSTOM: x = segundo en que nació, y = azar, z = tamaño en metros.
// Lo lleva Source/Weather/Presentation/GroundImpacts.cs.
shader_type spatial;
render_mode unshaded, skip_vertex_transform, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform float clock = 0.0;
uniform float life = 0.3;
uniform bool bounce = false;
uniform vec4 tint = vec4(1.0);

varying flat float v_age;

void vertex() {
	float age = (clock - INSTANCE_CUSTOM.x) / life;
	vec3 place = MODEL_MATRIX[3].xyz;
	v_age = age;
	if (age < 0.0 || age >= 1.0) {
		VERTEX = vec3(0.0, 0.0, 1.0);
	} else if (bounce) {
		// Primer salto en el 65 % de su vida y uno menor después.
		float hop = age < 0.65 ? age / 0.65 : (age - 0.65) / 0.35;
		float height = 4.0 * hop * (1.0 - hop) * (age < 0.65 ? 0.30 : 0.09) * (0.6 + 0.8 * INSTANCE_CUSTOM.y);
		float angle = INSTANCE_CUSTOM.y * 40.0;
		place += vec3(cos(angle), 0.0, sin(angle)) * age * 0.25;
		place.y += height + INSTANCE_CUSTOM.z * 0.5;
		VERTEX = (VIEW_MATRIX * vec4(place, 1.0)).xyz + vec3(VERTEX.xy * INSTANCE_CUSTOM.z, 0.0);
	} else {
		float grown = INSTANCE_CUSTOM.z * (0.25 + 0.75 * sqrt(age));
		place += vec3(VERTEX.x * grown, 0.035, VERTEX.y * grown);
		VERTEX = (VIEW_MATRIX * vec4(place, 1.0)).xyz;
	}
	NORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	float r = length(UV * 2.0 - 1.0);
	float mask;
	if (bounce) {
		mask = smoothstep(1.0, 0.7, r) * smoothstep(1.0, 0.8, v_age);
	} else {
		float ring = smoothstep(0.55, 0.8, r) * smoothstep(1.0, 0.85, r);
		float drop = smoothstep(0.35, 0.0, r) * smoothstep(0.5, 0.0, v_age);
		mask = max(ring, drop) * (1.0 - v_age);
	}
	ALBEDO = tint.rgb;
	ALPHA = tint.a * mask;
}
