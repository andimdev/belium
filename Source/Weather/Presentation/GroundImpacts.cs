using System;
using Belium.Graphics;
using Belium.Weather.State;
using Belium.World.Environment;
using Godot;

namespace Belium.Weather.Presentation;

/// <summary>
/// Gotas que salpican y granizo que rebota en el suelo cerca del jugador. C# solo elige dónde y cuándo; el shader
/// (Shaders/Weather/ground_impact.gdshader) hace la animación con la hora de nacimiento de cada una.
/// </summary>
public sealed class GroundImpacts
{
	private const string ShaderPath = "res://Shaders/Weather/ground_impact.gdshader";
	private const int RenderPriority = 109;
	private const float Radius = 14f;
	private const float AheadOfFocus = 5f;
	private const float ClockWrap = 600f;
	private const int MostPerFrame = 24;

	private static readonly StringName PClock = "clock";
	private static readonly StringName PTint = "tint";
	private static readonly StringName PLife = "life";
	private static readonly StringName PBounce = "bounce";

	private sealed class Pool
	{
		public string Name;
		public int Slots;
		public float PerSecond;
		public float Life;
		public bool Bounce;
		public Vector2 Size;
		public float Opacity;
		public ShaderMaterial Material;
		public MultiMeshInstance3D Node;
		public int Next;
		public float Owed;
		public float LastSpawn = -10f;
	}

	private readonly Pool _splashes = new() { Name = "Splashes", Slots = 160, PerSecond = 420f, Life = 0.35f, Size = new(0.2f, 0.42f), Opacity = 0.7f };
	private readonly Pool _bounces = new() { Name = "HailBounces", Slots = 64, PerSecond = 80f, Life = 0.6f, Bounce = true, Size = new(0.05f, 0.08f), Opacity = 0.95f };
	private readonly ITerrainHeightProvider _ground;
	private readonly Random _random = new();
	private float _clock = 10f;

	/// <param name="ground">null = se usa la altura del jugador.</param>
	public GroundImpacts(ITerrainHeightProvider ground) => _ground = ground;

	public void AddTo(Node parent)
	{
		foreach (Pool pool in new[] { _splashes, _bounces })
		{
			pool.Material = WeatherMeshes.Material(ShaderPath, RenderPriority);
			pool.Material.SetShaderParameter(PLife, pool.Life);
			pool.Material.SetShaderParameter(PBounce, pool.Bounce);
			pool.Node = WeatherMeshes.Instances(pool.Name, pool.Slots, customData: true, pool.Material);
			pool.Node.Visible = false;
			for (int i = 0; i < pool.Slots; i++)
				pool.Node.Multimesh.SetInstanceCustomData(i, new Color(-10f, 0f, 0f));
			pool.Node.Multimesh.VisibleInstanceCount = -1;
			parent.AddChild(pool.Node);
		}
	}

	public void Update(in WeatherSample sample, in WeatherView view, float delta)
	{
		_clock += delta;
		if (_clock > ClockWrap)
			Restart();
		Update(_splashes, sample.Rain, view, delta);
		Update(_bounces, sample.Hail, view, delta);
	}

	private void Update(Pool pool, float intensity, in WeatherView view, float delta)
	{
		pool.Owed = Math.Min(pool.Owed + pool.PerSecond * GraphicsQuality.Current.Precipitation * intensity * intensity * delta, MostPerFrame);
		for (; pool.Owed >= 1f; pool.Owed -= 1f)
			Spawn(pool, view);
		pool.Node.Visible = _clock - pool.LastSpawn < pool.Life;
		if (!pool.Node.Visible)
			return;
		Color color = view.ParticleLight;
		color.A = pool.Opacity;
		pool.Material.SetShaderParameter(PClock, _clock);
		pool.Material.SetShaderParameter(PTint, color);
	}

	private void Spawn(Pool pool, in WeatherView view)
	{
		float angle = _random.NextSingle() * Mathf.Tau;
		float distance = Radius * Mathf.Sqrt(_random.NextSingle());
		Vector3 place = view.Focus + view.Forward * AheadOfFocus + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
		if (_ground != null && _ground.TryGetHeight(place, out float height))
			place.Y = height;
		MultiMesh multimesh = pool.Node.Multimesh;
		multimesh.SetInstanceTransform(pool.Next, new Transform3D(Basis.Identity, place));
		multimesh.SetInstanceCustomData(pool.Next, new Color(
			_clock, _random.NextSingle(), Mathf.Lerp(pool.Size.X, pool.Size.Y, _random.NextSingle())));
		pool.Next = (pool.Next + 1) % pool.Slots;
		pool.LastSpawn = _clock;
	}

	/// <summary>El reloj vuelve a empezar antes de perder precisión en el shader.</summary>
	private void Restart()
	{
		_clock = 10f;
		foreach (Pool pool in new[] { _splashes, _bounces })
		{
			pool.LastSpawn = -10f;
			for (int i = 0; i < pool.Slots; i++)
				pool.Node.Multimesh.SetInstanceCustomData(i, new Color(-10f, 0f, 0f));
		}
	}
}
