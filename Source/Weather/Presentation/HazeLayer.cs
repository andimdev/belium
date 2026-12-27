using Belium.Weather.State;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Bruma de pantalla (Shaders/Weather/haze.gdshader): la niebla, y la menor visibilidad con lluvia fuerte, nieve, ventisca y
/// arena. La distancia se mide desde el jugador, no desde la cámara, así que él siempre se ve nítido.
/// </summary>
public sealed class HazeLayer
{
	private const string ShaderPath = "res://Shaders/Weather/haze.gdshader";
	/// <summary>Después de las sombras de nubes (90) y antes de la niebla de Sky3D (100) y las gotas (110).</summary>
	private const int RenderPriority = 95;
	private const float SkyDrift = 0.35f;
	/// <summary>Metros por segundo del polvo de arena por cada unidad de viento: casi como sus granos.</summary>
	private const float GrainDrift = 2.4f;

	private static readonly StringName PFocus = "focus";
	private static readonly StringName PStart = "start_distance";
	private static readonly StringName PFull = "full_distance";
	private static readonly StringName PDensity = "density";
	private static readonly StringName PVeil = "veil";
	private static readonly StringName PColor = "haze_color";
	private static readonly StringName PDrift = "drift";
	private static readonly StringName PGrain = "grain";
	private static readonly StringName PGrainDrift = "grain_drift";
	private static readonly Color SandColor = new(1.05f, 0.74f, 0.42f);

	/// <summary>Dónde empieza y se completa, cuánto tapa a lo lejos y cuánto vela lo cercano.</summary>
	private readonly record struct Haze(float Start, float Full, float Density, float Veil);

	private static readonly Haze[] FogLevels = { new(9f, 30f, 0.6f, 0.09f), new(8f, 22f, 0.82f, 0.15f), new(5.5f, 15f, 0.96f, 0.22f) };
	private static readonly Haze RainHaze = new(12f, 55f, 0.42f, 0.03f);
	private static readonly Haze SnowHaze = new(12f, 48f, 0.5f, 0.02f);
	private static readonly Haze BlizzardHaze = new(5f, 20f, 0.92f, 0.16f);
	private static readonly Haze SandHaze = new(4f, 21f, 0.9f, 0.32f);

	private ShaderMaterial _material;
	private MeshInstance3D _node;
	private Vector2 _drift;
	private Vector2 _grainDrift;

	public void AddTo(Node parent)
	{
		_material = WeatherMeshes.Material(ShaderPath, RenderPriority);
		_node = WeatherMeshes.FullScreen("Haze", _material);
		_node.Visible = false;
		parent.AddChild(_node);
	}

	public void Update(in WeatherSample sample, in WeatherView view, float delta)
	{
		var wind = new Vector2(view.Wind.X, view.Wind.Z);
		_drift += wind * (SkyDrift * delta);
		_grainDrift = sample.Sand > 0.001f ? _grainDrift + wind * (GrainDrift * delta) : Vector2.Zero;
		float start = 0f, full = 0f, weight = 0f, density = 0f, veil = 0f;
		Add(FogLevels[Mathf.Clamp(sample.FogLevel, 1, 3) - 1], sample.Fog);
		Add(RainHaze, sample.Rain * sample.Rain);
		// De nevada a ventisca: solo una ventisca pasa de 0,75.
		float blizzard = Mathf.SmoothStep(0.62f, 1f, sample.Snow);
		Add(SnowHaze, sample.Snow * (1f - blizzard));
		Add(BlizzardHaze, blizzard);
		Add(SandHaze, sample.Sand);
		_node.Visible = density > 0.01f;
		if (!_node.Visible)
			return;
		_material.SetShaderParameter(PFocus, view.Focus);
		_material.SetShaderParameter(PStart, start / weight);
		_material.SetShaderParameter(PFull, full / weight);
		_material.SetShaderParameter(PDensity, density);
		_material.SetShaderParameter(PVeil, veil);
		_material.SetShaderParameter(PDrift, _drift);
		_material.SetShaderParameter(PGrain, sample.Sand);
		_material.SetShaderParameter(PGrainDrift, _grainDrift);
		Color light = view.HazeLight;
		// De noche la arena en el aire recoge la luz del pueblo: más clara que la niebla, y se nota.
		light = light.Lerp(new Color(Mathf.Max(light.R, 0.45f), Mathf.Max(light.G, 0.45f), Mathf.Max(light.B, 0.48f)), sample.Sand);
		_material.SetShaderParameter(PColor, light * Colors.White.Lerp(SandColor, sample.Sand));

		void Add(Haze haze, float amount)
		{
			float w = haze.Density * amount;
			start += haze.Start * w;
			full += haze.Full * w;
			weight += w;
			density = Mathf.Max(density, w);
			veil = Mathf.Max(veil, haze.Veil * amount);
		}
	}
}
