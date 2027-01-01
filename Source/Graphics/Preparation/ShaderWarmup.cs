using System;
using System.Collections.Generic;
using Belium.Pokemon;
using Godot;

namespace Belium.Graphics.Preparation;

/// <summary>
/// Dibuja en una vista escondida una muestra de cada material del mapa con las combinaciones de luces que cambian el shader en OpenGL:
/// con y sin focos, con y sin luces redondas, y con la sombra del sol o la luna o sin ella (media hora al amanecer y otra al
/// anochecer). Sin esto, la luz del destello de la Poké Ball obligaba a preparar de golpe los shaders de todo lo que alumbraba.
/// </summary>
public sealed class ShaderWarmup : IDisposable
{
	private const int LightCombinations = 8;
	// Muestras por fotograma: pocas si el controlador está compilando, para que la barra avance y Windows no dé el juego por colgado;
	// muchas si ya lo tiene en el disco.
	private const int FewestSamples = 4, MostSamples = 64;
	private const ulong FastFrame = 120, SlowFrame = 400;	// ms
	private const float ViewSize = 18f;
	private const float CameraHeight = 20f;
	private const float SampleHeight = 8f;
	private const float Everywhere = 400f;	// alcance de las luces de prueba (m)
	private const float AlmostDark = 0.0001f;
	/// <summary>Capa 19, libre en el proyecto (Terrain3D usa la 1, la 20 y la 32): deja ver las muestras sin volver a dibujar el mapa.</summary>
	private const uint SamplesLayer = 1u << 18, AllLayers = uint.MaxValue;

	/// <summary>Materiales que solo existen mientras se usan: no están en ningún nodo del mapa.</summary>
	private static readonly (string Path, bool Repeated)[] ShadersOnDemand =
	{
		("res://Shaders/Pokemon/summon_beam.gdshader", false),
		("res://Shaders/Pokemon/summon_materialize.gdshader", false),
		("res://Shaders/Pokemon/pokemon_layered.gdshader", false),
		("res://Shaders/Pokemon/pokemon_fire.gdshader", false),
		("res://Shaders/Pokemon/pokemon_fire_smoke.gdshader", true),
		("res://Shaders/Pokemon/pokemon_fire_ember.gdshader", true),
		("res://Shaders/painted_shadow.gdshader", false),
	};
	/// <summary>Un shader sin usar se borra de la memoria; con esto siguen listos hasta cerrar el juego.</summary>
	private static readonly List<Shader> Kept = new();

	private readonly SubViewport _view;
	private readonly Camera3D _camera;
	private readonly OmniLight3D _omni;
	private readonly SpotLight3D _spot;
	private readonly DirectionalLight3D _sun;
	private readonly List<Light3D> _hiddenLights = new();
	private readonly List<GeometryInstance3D> _samples;
	private int _combination, _next, _batch = FewestSamples;
	private ulong _lastStep;

	public float Progress => (_combination + Mathf.Max(_next, 0) / (float)Mathf.Max(_samples.Count, 1)) / LightCombinations;

	public ShaderWarmup(Node owner, Vector3 place, PokemonView3D pokemon)
	{
		Viewport screen = owner.GetTree().Root;
		// Los mismos ajustes que la ventana: también cuentan para el shader (suavizado, resolución 3D).
		_view = new SubViewport
		{
			Size = new Vector2I(160, 90),
			Msaa3D = screen.Msaa3D,
			Scaling3DMode = screen.Scaling3DMode,
			Scaling3DScale = screen.Scaling3DScale,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
		};
		owner.AddChild(_view);
		_camera = new Camera3D
		{
			Projection = Camera3D.ProjectionType.Orthogonal,
			Size = ViewSize,
			Far = CameraHeight * 2f,
			Position = place + Vector3.Up * CameraHeight,
			RotationDegrees = new Vector3(-90f, 0f, 0f),
			Current = true,
		};
		_view.AddChild(_camera);
		_omni = new OmniLight3D { OmniRange = Everywhere, LightEnergy = AlmostDark, Position = place + Vector3.Up * CameraHeight };
		_spot = new SpotLight3D
		{
			SpotRange = Everywhere,
			SpotAngle = 80f,
			LightEnergy = AlmostDark,
			Position = place + Vector3.Up * CameraHeight,
			RotationDegrees = new Vector3(-90f, 0f, 0f),
		};
		// Como en el mapa, siempre hay dos astros y solo uno hace sombra.
		_sun = new DirectionalLight3D
		{
			LightEnergy = AlmostDark,
			DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
			DirectionalShadowMaxDistance = CameraHeight * 2f,
			RotationDegrees = new Vector3(-60f, 0f, 0f),
		};

		var collector = new MaterialSamples();
		if (pokemon != null)
		{
			pokemon.GlobalPosition = place + Vector3.Up * SampleHeight;
			pokemon.Visible = true;
		}
		foreach ((string path, bool repeated) in ShadersOnDemand)
			if (GD.Load<Shader>(path) is { } shader)
				collector.Add(shader, repeated);
		collector.Collect(owner.GetTree().Root, _hiddenLights);
		_samples = collector.Samples;
		Kept.Clear();
		Kept.AddRange(collector.Shaders);
		foreach (Light3D light in _hiddenLights)
			light.Visible = false;
		// Después de recoger las del mapa, para no esconder también estas.
		foreach (Light3D light in new Light3D[] { _omni, _spot, _sun, new DirectionalLight3D { LightEnergy = AlmostDark } })
		{
			light.Layers |= SamplesLayer;	// la cámara tampoco ve las luces de una capa que no mira
			_view.AddChild(light);
		}
		for (int i = 0; i < _samples.Count; i++)
		{
			_samples[i].Position = place + new Vector3((i % 16 - 7.5f) * 0.9f, SampleHeight, (i / 16 % 9 - 4f) * 0.9f);
			_samples[i].Layers |= SamplesLayer;
			_samples[i].Visible = false;
			_view.AddChild(_samples[i]);
		}
		_next = -1;	// la primera tanda de cada combinación es el mapa: el terreno, la hierba y los personajes
	}

	/// <summary>Deja lista la siguiente tanda para el próximo fotograma. False cuando ya no queda ninguna.</summary>
	public bool Step()
	{
		if (_next >= _samples.Count)
		{
			_combination++;
			_next = -1;
		}
		if (_combination >= LightCombinations)
			return false;
		ulong now = Time.GetTicksMsec(), took = now - _lastStep;
		_lastStep = now;
		_batch = Mathf.Clamp(took < FastFrame ? _batch * 2 : took > SlowFrame ? _batch / 2 : _batch, FewestSamples, MostSamples);
		_spot.Visible = (_combination & 1) != 0;
		_omni.Visible = (_combination & 2) != 0;
		_sun.ShadowEnabled = (_combination & 4) == 0;
		_camera.CullMask = _sun.ShadowCasterMask = _next < 0 ? AllLayers : SamplesLayer;
		int first = _next, end = _next < 0 ? 0 : Mathf.Min(_next + _batch, _samples.Count);
		for (int i = 0; i < _samples.Count; i++)
			_samples[i].Visible = i >= first && i < end;
		_next = end;
		return true;
	}

	public void Dispose()
	{
		foreach (Light3D light in _hiddenLights)
			if (GodotObject.IsInstanceValid(light))
				light.Visible = true;
		_view.QueueFree();
	}
}
