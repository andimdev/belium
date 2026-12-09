shader_type spatial;
// Luciernagas: cada instancia del MultiMesh es un quad que mira a la camara.
// INSTANCE_CUSTOM: r = brillo actual (0..1, ya incluye aparicion y fase de pulso),
//                  g = semilla aleatoria, b = escala de tamano, a = calidez del tono (0..1).
// Aditivo y sin iluminacion: el brillo no depende de la escena, siempre se ve en la oscuridad.
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec4 glow_color : source_color = vec4(0.74, 1.0, 0.20, 1.0);
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 0.62, 1.0);
uniform vec4 warm_color : source_color = vec4(0.92, 1.0, 0.16, 1.0);
// Energia final (con el tonemap ACES del mapa hace falta > 1 para que "queme" un poco).
uniform float energy : hint_range(0.0, 32.0) = 7.0;
uniform float core_size : hint_range(0.01, 0.5) = 0.11;
uniform float halo_strength : hint_range(0.0, 2.0) = 0.55;
// Atenua las que quedan muy cerca de la camara para que no tapen la pantalla.
uniform float near_fade : hint_range(0.0, 4.0) = 0.6;

varying float v_bright;
varying float v_warm;
varying float v_cam_dist;

void vertex() {
	v_bright = INSTANCE_CUSTOM.r;
	v_warm = INSTANCE_CUSTOM.a;
	float s = max(INSTANCE_CUSTOM.b, 0.05);
	// Billboard: conserva la posicion de la instancia y orienta el quad hacia la camara.
	vec4 center_view = MODELVIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0);
	// El halo crece un poco cuando brilla mas.
	float grow = s * (0.75 + 0.45 * v_bright);
	center_view.xy += VERTEX.xy * grow;
	v_cam_dist = -center_view.z;
	POSITION = PROJECTION_MATRIX * center_view;
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	// Nucleo pequeno y nitido + halo suave que decae como una luz real.
	float core = smoothstep(core_size * 2.0, core_size * 0.4, r);
	float halo = pow(max(1.0 - r, 0.0), 2.6) * halo_strength;
	vec3 tint = mix(glow_color.rgb, warm_color.rgb, v_warm);
	vec3 col = tint * halo + mix(tint, core_color.rgb, 0.65) * core;
	float near = smoothstep(0.15, 0.15 + near_fade, v_cam_dist);
	ALBEDO = col * v_bright * energy * near;
}
