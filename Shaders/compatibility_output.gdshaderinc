// Solo para OpenGL (Compatibilidad). En Vulkan un pase de pantalla completa multiplica la imagen antes del tonemap; en OpenGL
// la pantalla ya guarda el color final y todo lo que se dibuja encima pasa por el tonemap, también un factor de mezcla: un 1.0
// (dejar como está) salía 0.9 y oscurecía la imagen entera. Estas funciones dan el ALBEDO que, tras el tonemap, acaba siendo
// el factor pedido.
global uniform vec2 global_opengl_output;	// x = exposición; y = blanco del tonemap ACES, 0 si no usa ACES (Source/Graphics/OpenGlOutput.cs)

const float LIGHT_TO_DISPLAY = 0.42;	// cuánto baja lo que se ve cuando baja la luz (sRGB y ACES, a brillo medio)
const float ACES_BIAS = 1.8;
const float ACES_A = 0.0245786;
const float ACES_B = 0.000090537;
const float ACES_C = 0.983729;
const float ACES_D = 0.432951;
const float ACES_E = 0.238081;

float aces_curve(float x) {
	return (x * (x + ACES_A) - ACES_B) / (x * (ACES_C * x + ACES_D) + ACES_E);
}

vec3 from_display(vec3 shown) {
	vec3 linear = mix(shown / 12.92, pow((shown + 0.055) / 1.055, vec3(2.4)), step(0.04045, shown));
	if (global_opengl_output.y > 0.0) {
		vec3 y = linear * aces_curve(global_opengl_output.y * ACES_BIAS);
		vec3 a = vec3(1.0) - ACES_C * y;
		vec3 b = vec3(ACES_A) - ACES_D * y;
		vec3 c = -(vec3(ACES_B) + ACES_E * y);
		linear = (-b + sqrt(max(b * b - 4.0 * a * c, vec3(0.0)))) / (2.0 * a) / ACES_BIAS;
	}
	return linear / max(global_opengl_output.x, 0.0001);
}

// Factor que se ve igual que multiplicar por `light` la luz de la escena en Vulkan.
vec3 multiply_light(vec3 light) {
	return from_display(pow(light, vec3(LIGHT_TO_DISPLAY)));
}
