shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert, specular_disabled, shadows_disabled, world_vertex_coords;

// Líneas de viento: trazos blanquecinos, finos y ondulados que avanzan en el
// sentido del viento global. Las dibuja WindLines3D (Scripts/World/wind_lines_3d.gd)
// con una sola MultiMesh: cada instancia es una línea. Todo el movimiento se
// calcula aquí, en la GPU; el script solo actualiza los uniforms cada fotograma.
//
// Ciclo de cada línea: nace en un punto al azar del área que rodea al jugador,
// crece desde la cabeza, avanza ondulando y se recoge hacia la cabeza al morir.
// Al renacer cambia de sitio. Las líneas se quedan quietas en el mundo (no se
// mueven con la cámara) y se reciclan al salir del área (envoltura toroidal).

global uniform vec2 global_wind_direction;

uniform vec4 line_color : source_color = vec4(0.93, 0.97, 1.0, 1.0);
// Brillo propio para que se lean un poco también de noche.
uniform float emission_strength = 0.25;
// Número de líneas activas (admite decimales: la última aparece gradualmente).
uniform float line_amount = 16.0;
uniform float line_length = 5.0;
uniform float line_width = 0.055;
uniform float line_opacity = 0.22;
// Vidas de línea transcurridas, camino recorrido y avance de la onda. Los acumula el autoload Viento: si se
// calcularan aquí como tiempo ÷ duración o tiempo × velocidad, al cambiar el viento las líneas irían a toda prisa.
uniform float line_cycles = 0.0;
uniform vec2 line_offset = vec2(0.0);
uniform float wave_phase = 0.0;
uniform float line_time = 0.0;
uniform float wave_amplitude = 0.32;
uniform float wave_length = 4.5;
uniform float jitter = 0.06;
uniform vec3 area_center = vec3(0.0);
uniform vec2 area_size = vec2(40.0, 40.0);
// Altura de las líneas sobre area_center.y (mín., máx.).
uniform vec2 height_range = vec2(0.6, 3.2);
// Distancia a la cámara por debajo de la cual las líneas se desvanecen.
uniform float near_fade = 4.0;

varying float v_alpha;

float hash11(float p) {
	p = fract(p * 0.1031);
	p *= p + 33.33;
	p *= p + p;
	return fract(p);
}

vec3 hash31(float p) {
	vec3 p3 = fract(vec3(p) * vec3(0.1031, 0.1030, 0.0973));
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.xxy + p3.yzz) * p3.zyx);
}

// Punto de la línea a `s` metros por detrás de la cabeza.
vec3 line_point(vec3 head, vec2 dir, vec2 side, float s, float phase, float amp) {
	float a = dot(head.xz, dir) - s;
	float k = TAU / max(wave_length, 0.1);
	// Curva amplia y lenta: la línea se ve casi recta, apenas ondulada.
	float wave = sin(a * k - wave_phase + phase) * 0.88
		+ sin(a * k * 2.3 - wave_phase * 1.7 + phase * 1.9) * 0.12;
	// Quiebres suaves (tormenta): largos y lentos para que no serpenteen.
	float kink = sin(a * 1.3 + line_time * 3.0 + phase * 3.0) * 0.7
		+ sin(a * 2.9 - line_time * 5.0 + phase) * 0.3;
	float lateral = amp * wave + jitter * kink * 0.35;
	float vertical = amp * 0.2 * sin(a * k * 0.7 - wave_phase * 0.8 + phase * 2.1)
		+ jitter * kink * 0.12;
	vec2 xz = head.xz - dir * s + side * lateral;
	return vec3(xz.x, head.y + vertical, xz.y);
}

void vertex() {
	float id = float(INSTANCE_ID);
	float active = clamp(line_amount - id, 0.0, 1.0);

	vec3 r0 = hash31(id * 7.31 + 1.0);
	float cycle_time = line_cycles / mix(0.75, 1.3, r0.x) + r0.y;
	float cycle = floor(cycle_time);
	float age = cycle_time - cycle;
	vec3 r = hash31(id * 13.17 + cycle * 101.3 + 3.0);

	vec2 dir = global_wind_direction;
	dir = dot(dir, dir) > 0.000001 ? normalize(dir) : vec2(1.0, 0.0);
	vec2 side = vec2(-dir.y, dir.x);

	// Cabeza: punto al azar + avance del viento, envuelto en el área.
	vec2 safe_area = max(area_size, vec2(1.0));
	vec2 head_xz = r.xy * safe_area + line_offset * mix(0.8, 1.2, r0.z);
	vec2 rel = head_xz - area_center.xz;
	rel = mod(rel + safe_area * 0.5, safe_area) - safe_area * 0.5;
	head_xz = area_center.xz + rel;
	vec3 head = vec3(head_xz.x, area_center.y + mix(height_range.x, height_range.y, r.z), head_xz.y);

	float len = line_length * mix(0.7, 1.3, hash11(id * 5.3 + cycle * 17.0));
	float grow = smoothstep(0.0, 0.35, age);
	float shrink = smoothstep(0.6, 1.0, age);
	float span = len * grow * (1.0 - shrink) + 0.01;

	float u = clamp(UV.x, 0.0, 1.0); // 0 = cola, 1 = cabeza
	float s = (1.0 - u) * span;
	float phase = r.x * 40.0 + id;
	float amp = wave_amplitude * mix(0.6, 1.2, r.y);

	vec3 p = line_point(head, dir, side, s, phase, amp);
	vec3 p_behind = line_point(head, dir, side, s + 0.05, phase, amp);
	vec3 tangent = normalize(p - p_behind);
	vec3 to_camera = normalize(CAMERA_POSITION_WORLD - p);
	vec3 across = cross(tangent, to_camera);
	across = dot(across, across) > 0.000001 ? normalize(across) : vec3(side.x, 0.0, side.y);

	float profile = pow(max(sin(PI * u), 0.0), 0.6) * mix(0.55, 1.0, u);
	float width = line_width * profile * step(0.0001, active);
	VERTEX = p + across * (UV.y - 0.5) * width;
	NORMAL = vec3(0.0, 1.0, 0.0);

	float life_fade = smoothstep(0.0, 0.15, age) * (1.0 - smoothstep(0.8, 1.0, age));
	float tail_fade = smoothstep(0.0, 0.45, u);
	float head_fade = 1.0 - smoothstep(0.88, 1.0, u);
	float camera_fade = smoothstep(near_fade * 0.5, near_fade, distance(CAMERA_POSITION_WORLD, p));
	v_alpha = active * life_fade * tail_fade * head_fade * camera_fade;
}

void fragment() {
	float edge = smoothstep(0.0, 0.8, 1.0 - abs(UV.y * 2.0 - 1.0));
	ALBEDO = line_color.rgb;
	EMISSION = line_color.rgb * emission_strength;
	ALPHA = clamp(v_alpha * edge * line_opacity * line_color.a, 0.0, 1.0);
}
