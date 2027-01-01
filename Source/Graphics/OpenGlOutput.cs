using Godot;

namespace Belium.Graphics;

/// <summary>
/// Lo que cambia el color en el motor de Compatibilidad (OpenGL). Vulkan suma toda la luz y al final la pasa por el tonemap y a
/// la pantalla; OpenGL escribe ya el color final, y cada luz con sombra se suma encima en otra pasada. Así, a igual luz, sale
/// más claro de lo debido. Esta clase hace las mismas cuentas que el motor para corregirlo.
/// </summary>
public static class OpenGlOutput
{
	/// <summary>Uniform global con la exposición y el blanco de ACES del mapa: Shaders/compatibility_output.gdshaderinc.</summary>
	private static readonly StringName GlobalCurve = "global_opengl_output";

	private const float Bias = 1.8f;
	private const float A = 0.0245786f, B = 0.000090537f, C = 0.983729f, D = 0.432951f, E = 0.238081f;

	public static bool IsActive { get; } = RenderingServer.GetCurrentRenderingMethod() == GraphicsOptions.Compatibility;

	/// <summary>Le da a los shaders el tonemap del mapa que entra y reparte el trabajo de su cielo.</summary>
	public static void Follow(WorldEnvironment map)
	{
		if (map.Environment == null)
			return;
		RenderingServer.GlobalShaderParameterSet(GlobalCurve, Curve(map));
		// El cielo de Sky3D se mueve con el tiempo, y en Automático el motor lo redibuja entero seis veces en cada fotograma para la luz
		// ambiental. Por partes, el resultado es el mismo y se renueva varias veces por segundo.
		if (map.Environment.Sky is { } sky)
			sky.ProcessMode = Sky.ProcessModeEnum.Incremental;
	}

	/// <summary>x = exposición; y = blanco de ACES, o 0 si la luz se suma sin pasar por él.</summary>
	public static Vector2 Curve(WorldEnvironment map)
	{
		// Con el mundo 3D a menos resolución (Bajo), OpenGL deja el tonemap para el final, al ampliar la imagen.
		if (GraphicsQuality.Current.Scale3D != 1f)
			return new Vector2(1f, 0f);
		Godot.Environment environment = map.Environment;
		return new Vector2(environment.TonemapExposure * (map.CameraAttributes?.ExposureMultiplier ?? 1f),
			environment.TonemapMode == Godot.Environment.ToneMapper.Aces ? environment.TonemapWhite : 0f);
	}

	/// <summary>
	/// Por cuánto hay que multiplicar una luz con sombra para que, sumada sobre <paramref name="ambient"/>, se vea como en Vulkan.
	/// </summary>
	public static float AdditiveScale(float ambient, float light, Vector2 curve)
	{
		if (light < 0.00001f)
			return 1f;
		float wanted = ToScreen(ambient + light, curve) - ToScreen(ambient, curve);
		return Mathf.Clamp(FromScreen(wanted, curve) / light, 0.1f, 1.25f);
	}

	private static float ToScreen(float light, Vector2 curve)
	{
		light *= curve.X;
		if (curve.Y > 0f)
			light = Aces(light * Bias) / Aces(curve.Y * Bias);
		light = Mathf.Clamp(light, 0f, 1f);
		return light <= 0.0031308f ? light * 12.92f : 1.055f * Mathf.Pow(light, 1f / 2.4f) - 0.055f;
	}

	private static float FromScreen(float shown, Vector2 curve)
	{
		float light = shown <= 0.04045f ? shown / 12.92f : Mathf.Pow((shown + 0.055f) / 1.055f, 2.4f);
		if (curve.Y > 0f)
		{
			float y = light * Aces(curve.Y * Bias);
			float a = 1f - C * y, b = A - D * y, c = -(B + E * y);
			light = (-b + Mathf.Sqrt(Mathf.Max(b * b - 4f * a * c, 0f))) / (2f * a) / Bias;
		}
		return light / Mathf.Max(curve.X, 0.0001f);
	}

	private static float Aces(float x) => (x * (x + A) - B) / (x * (C * x + D) + E);
}
